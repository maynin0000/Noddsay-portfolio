using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Noddsay.Networking.Dtos;
using Noddsay.Networking.Services;

namespace Noddsay.Networking
{
    public enum LocalPlayPhase { Selection, CameraCheck, Playing, Result }

    // Only catalogs and a once-per-play progress summary cross the API boundary.
    // Camera frames, motion samples, winner selection and photos never enter this class.
    public sealed class LocalGameClient
    {
        private readonly AuthSessionManager auth;
        private readonly CatalogApi catalog;
        private readonly MapApi maps;
        private readonly SemaphoreSlim network = new SemaphoreSlim(1, 1);
        private readonly object sync = new object();
        private long ownerVersion = -1;
        private string owner;
        private GameMap selectedMap;
        private string[] selectedCharacters = new string[4];
        private readonly Dictionary<string,int> uses = new Dictionary<string,int>(), counters = new Dictionary<string,int>();
        private readonly List<Pending> pending = new List<Pending>();
        private sealed class Pending { public Guid Id; public ProgressEvent Body; }
        public LocalPlayPhase Phase { get; private set; }
        public MapList Maps { get; private set; }
        public CharacterList Characters { get; private set; }
        public ItemList Items { get; private set; }
        public MotionList Motions { get; private set; }
        public AchievementList Achievements { get; private set; }
        public Guid EventId { get; private set; }
        public ProgressReceipt LastReceipt { get; private set; }
        public string LastRejectionCode { get; private set; }
        public int LastSaveRejectedCount { get; private set; }
        public bool Simulated { get; private set; }
        public GameMap SelectedMap { get { lock(sync) { RequireOwner(); return Clone(selectedMap); } } }
        public int PendingCount { get { lock(sync) return pending.Count; } }
        public string OwnerId => owner;
        public string SelectedSceneKey { get { lock(sync) { RequireOwner(); return selectedMap?.sceneKey; } } }
        public LocalGameClient(AuthSessionManager auth) { this.auth=auth; catalog=new CatalogApi(auth); maps=new MapApi(auth); }

        public async Task LoadAsync(CancellationToken ct = default)
        {
            await network.WaitAsync(ct);
            try
            {
                long version=auth.IdentityVersion; string user=auth.CurrentUser?.userId;
                if (user == null) throw Required();
                lock(sync)
                {
                    if (ownerVersion != version) Reset();
                    if (Phase != LocalPlayPhase.Selection) throw new InvalidOperationException("Return to selection before loading content.");
                    ownerVersion=version; owner=user;
                }
                var mapTask=maps.ListAsync(ct); var charTask=catalog.CharactersAsync(ct);
                var itemTask=catalog.ItemsAsync(ct); var motionTask=catalog.MotionsAsync(ct); var achievementTask=catalog.AchievementsAsync(ct);
                await Task.WhenAll(mapTask,charTask,itemTask,motionTask,achievementTask);
                ct.ThrowIfCancellationRequested();
                lock(sync)
                {
                    RequireOwner();
                    if (version != ownerVersion) throw Required();
                    Maps=mapTask.Result; Characters=charTask.Result; Items=itemTask.Result; Motions=motionTask.Result; Achievements=achievementTask.Result;
                    if (Maps?.maps == null || Characters?.characters == null || Items?.items == null || Motions?.motions == null || Achievements?.achievements == null)
                        throw new ApiException(200,new ApiError { code="INVALID_API_RESPONSE" });
                }
            }
            finally { network.Release(); }
        }

        public void Prepare(string mapId, IReadOnlyList<string> characters)
        {
            lock(sync)
            {
                RequireOwner();
                if (Phase != LocalPlayPhase.Selection || characters == null || characters.Count != 4 || characters.Distinct().Count() != 4)
                    throw new InvalidOperationException("Choose four distinct characters.");
                var map=Maps?.maps.FirstOrDefault(m => m.mapId == mapId && m.active);
                if (map == null) throw new InvalidOperationException("Choose an available map.");
                if (characters.Any(id => !Characters.characters.Any(c => c.characterId == id && c.active && c.unlocked)))
                    throw new InvalidOperationException("Choose unlocked characters.");
                selectedMap=Clone(map); selectedCharacters=characters.ToArray(); Phase=LocalPlayPhase.CameraCheck;
            }
        }

        public async Task<GameMap> RefreshMapAsync(string mapId, CancellationToken ct = default)
        {
            await network.WaitAsync(ct);
            try
            {
                long version;
                lock(sync) { RequireOwner(); version=ownerVersion; if (Phase != LocalPlayPhase.Selection) throw new InvalidOperationException("Return to selection first."); }
                var map=await maps.CurrentAsync(mapId,ct);
                ct.ThrowIfCancellationRequested();
                lock(sync)
                {
                    RequireOwner(); if (version != ownerVersion || Phase != LocalPlayPhase.Selection) throw Required();
                    if (map == null || map.mapId != mapId || !map.active || map.checkpoints == null)
                        throw new ApiException(200,new ApiError { code="INVALID_API_RESPONSE" });
                    int index=Array.FindIndex(Maps.maps,m=>m.mapId==mapId);
                    if(index<0) throw new InvalidOperationException("Reload the map list.");
                    Maps.maps[index]=map; return Clone(map);
                }
            }
            finally { network.Release(); }
        }

        public Guid Begin(bool cameraReady, int trackedPlayers, bool simulated = false)
        {
            lock(sync)
            {
                RequireOwner();
                if (Phase != LocalPlayPhase.CameraCheck || !cameraReady || trackedPlayers != 4)
                    throw new InvalidOperationException("Confirm camera and all four motion slots before starting.");
                if (pending.Count >= 20) throw new InvalidOperationException("Save pending progress before starting another game.");
                uses.Clear(); counters.Clear(); LastReceipt=null; LastRejectionCode=null; LastSaveRejectedCount=0; Simulated=simulated; EventId=Guid.NewGuid(); Phase=LocalPlayPhase.Playing;
                return EventId;
            }
        }

        public void RecordItem(string itemId, bool counter = false)
        {
            lock(sync)
            {
                RequireOwner();
                if (Phase != LocalPlayPhase.Playing) throw new InvalidOperationException("No active local game.");
                if (Simulated) return;
                if (!Items.items.Any(i => i.itemId == itemId && i.active)) throw new ArgumentException("Unknown item.");
                var values=counter ? counters : uses;
                int count=values.TryGetValue(itemId,out var n) ? n : 0;
                if (count >= 1000 || values.Values.Sum() >= 10000 || (!values.ContainsKey(itemId) && values.Count >= 100))
                    throw new InvalidOperationException("Progress summary limit exceeded.");
                values[itemId]=count+1;
            }
        }

        public void Finish(bool completed)
        {
            lock(sync)
            {
                RequireOwner();
                if (Phase != LocalPlayPhase.Playing) throw new InvalidOperationException("No active local game.");
                if (!Simulated) pending.Add(new Pending { Id=EventId, Body=new ProgressEvent { mapId=selectedMap.mapId,mapVersion=selectedMap.mapVersion,
                    rulesVersion=selectedMap.rulesVersion,completed=completed,itemUses=Counts(uses),itemCounters=Counts(counters) } });
                Phase=LocalPlayPhase.Result;
            }
        }

        public async Task SavePendingAsync(CancellationToken ct = default)
        {
            await network.WaitAsync(ct);
            try
            {
                lock(sync) { RequireOwner(); LastSaveRejectedCount=0; }
                while(true)
                {
                    Pending value; long version;
                    lock(sync) { RequireOwner(); if (pending.Count == 0) return; value=pending[0]; version=ownerVersion; }
                    ProgressReceipt receipt;
                    try { receipt=await catalog.SubmitAsync(value.Id,value.Body,ct); }
                    catch(ApiException e) when(IsPermanentProgressFailure(e))
                    {
                        ct.ThrowIfCancellationRequested();
                        lock(sync)
                        {
                            RequireOwner(); if(version != ownerVersion) throw Required();
                            pending.Remove(value); LastSaveRejectedCount++;
                            if(value.Id == EventId) { LastRejectionCode=e.Error.code; LastReceipt=null; }
                        }
                        continue;
                    }
                    ct.ThrowIfCancellationRequested();
                    lock(sync)
                    {
                        RequireOwner(); if (version != ownerVersion) throw Required();
                        if (receipt == null || receipt.eventId != value.Id.ToString("D") || receipt.achievements == null || receipt.unlockedCharacterIds == null)
                            throw new ApiException(200,new ApiError { code="INVALID_API_RESPONSE" });
                        pending.Remove(value); Achievements=new AchievementList { achievements=receipt.achievements };
                        foreach (var c in Characters.characters) if (receipt.unlockedCharacterIds.Contains(c.characterId)) c.unlocked=true;
                        if (value.Id == EventId) LastReceipt=receipt;
                    }
                }
            }
            finally { network.Release(); }
        }

        // Only explicit progress-contract rejections are terminal. Cancellation,
        // authentication failures, unknown errors and transient failures keep their existing policy.
        private static bool IsPermanentProgressFailure(ApiException error)
        {
            string code=error.Error?.code;
            return (error.StatusCode == 409 && (code == "CONTENT_VERSION_MISMATCH" || code == "IDEMPOTENCY_CONFLICT"))
                || (error.StatusCode == 422 && (code == "MAP_NOT_AVAILABLE" || code == "ITEM_NOT_AVAILABLE" || code == "VALIDATION_FAILED"));
        }

        public void CancelStart()
        {
            lock(sync) { RequireOwner(); if (Phase != LocalPlayPhase.Playing) return; uses.Clear(); counters.Clear(); EventId=Guid.Empty; Phase=LocalPlayPhase.CameraCheck; }
        }

        public void Retry()
        {
            lock(sync) { RequireOwner(); if (Phase != LocalPlayPhase.Result) throw new InvalidOperationException("Finish the current game first."); Phase=LocalPlayPhase.CameraCheck; LastReceipt=null; LastRejectionCode=null; LastSaveRejectedCount=0; }
        }
        public void BackToSelection()
        {
            lock(sync) { RequireOwner(); if (Phase == LocalPlayPhase.Playing) throw new InvalidOperationException("Finish or abort the local game first."); Phase=LocalPlayPhase.Selection; selectedMap=null; LastReceipt=null; LastRejectionCode=null; LastSaveRejectedCount=0; }
        }
        public void Reset()
        {
            lock(sync) { owner=null; ownerVersion=-1; Phase=LocalPlayPhase.Selection; Maps=null; Characters=null; Items=null; Motions=null; Achievements=null;
                selectedMap=null; selectedCharacters=new string[4]; uses.Clear(); counters.Clear(); pending.Clear(); EventId=Guid.Empty; LastReceipt=null; LastRejectionCode=null; LastSaveRejectedCount=0; Simulated=false; }
        }
        private void RequireOwner()
        {
            if (owner == null || auth.IdentityVersion != ownerVersion || auth.CurrentUser?.userId != owner) { Reset(); throw Required(); }
        }
        private static ItemCount[] Counts(Dictionary<string,int> values) => values.OrderBy(v=>v.Key).Select(v=>new ItemCount { itemId=v.Key,count=v.Value }).ToArray();
        private static T Clone<T>(T value) => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value,ApiClient.JsonSettings),ApiClient.JsonSettings);
        private static ApiException Required() => new ApiException(401,new ApiError { code="AUTHENTICATION_REQUIRED" });
    }
}
