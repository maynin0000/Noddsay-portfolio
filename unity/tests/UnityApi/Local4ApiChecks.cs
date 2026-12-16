using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;

static class Local4ApiChecks
{
    static int count;
    static void Check(bool ok,string name) { if(!ok) throw new Exception(name); count++; }
    static void Rejected(Action action,string name) { try { action(); } catch(InvalidOperationException) {count++;return;} throw new Exception(name); }
    static HttpResponseMessage Json(object body) => new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonConvert.SerializeObject(body))};
    internal static async Task<int> Run()
    {
        var paths=new List<string>();var payloads=new List<string>();var eventIds=new List<string>();
        var characterIds=new[]{"one","two","three","four"};
        int submissions=0;
        using var api=new ApiClient("https://api.example/api/v1",new Handler(async (request,ct)=>
        {
            string path=request.RequestUri.AbsolutePath;
            lock(paths) paths.Add(path);
            if(path.EndsWith("/login")) return Json(new AuthSession { user=new User{userId="owner",displayName="표시 이름"},tokenType="Bearer",accessToken="a",refreshToken="r" });
            if(path.EndsWith("/logout")) return new HttpResponseMessage(HttpStatusCode.NoContent);
            if(path.EndsWith("/maps/river")) return Json(new GameMap{mapId="river",mapVersion="2.0.0",rulesVersion="2.0.0",sceneKey="River2",active=true,checkpoints=Array.Empty<Checkpoint>()});
            if(path.EndsWith("/maps")) return Json(new MapList{maps=new[]{new GameMap{mapId="river",mapVersion="1.0.0",rulesVersion="1.0.0",sceneKey="River",active=true}}});
            if(path.EndsWith("/characters")) return Json(new CharacterList{characters=characterIds.Select(id=>new GameCharacter{characterId=id,assetKey=id,active=true,unlocked=true}).Concat(new[]{new GameCharacter{characterId="locked",active=true,unlocked=false}}).ToArray()});
            if(path.EndsWith("/items")) return Json(new ItemList{items=new[]{new GameItem{itemId="WINGS",active=true,motionRules=Array.Empty<ItemMotionRule>()}}});
            if(path.EndsWith("/motions")) return Json(new MotionList{motions=Array.Empty<GameMotion>()});
            if(path.EndsWith("/achievements")) return Json(new AchievementList{achievements=Array.Empty<AchievementProgress>()});
            if(path.Contains("/progress-events/"))
            {
                Check(request.Method==HttpMethod.Put,"progress uses PUT");
                string payload=await request.Content.ReadAsStringAsync(); payloads.Add(payload);
                string id=path.Substring(path.LastIndexOf('/')+1);eventIds.Add(id);
                if(++submissions==1) throw new HttpRequestException("lost receipt");
                return Json(new ProgressReceipt{eventId=id,acceptedAt="2030-01-01T00:00:00Z",achievements=Array.Empty<AchievementProgress>(),unlockedCharacterIds=new[]{"locked"}});
            }
            throw new Exception("Unexpected local flow path: "+path);
        }));
        var auth=new AuthSessionManager(api);await auth.LoginAsync(new LoginRequest());
        var game=new LocalGameClient(auth);await game.LoadAsync();
        Check(game.Characters.characters.Length==5,"catalog snapshot loaded");
        Rejected(()=>game.Prepare("river",new[]{"one","two"}),"two players accepted");
        Rejected(()=>game.Prepare("river",new[]{"one","two","three","locked"}),"locked character accepted");
        Rejected(()=>game.Prepare("river",new[]{"one","two","three","one"}),"duplicate selection accepted");
        game.Prepare("river",characterIds);
        Rejected(()=>game.Begin(false,4),"missing camera accepted");
        Rejected(()=>game.Begin(true,3),"missing motion slot accepted");
        Guid first=game.Begin(true,4);
        game.RecordItem("WINGS");game.RecordItem("WINGS",true);game.Finish(true);
        try { await game.SavePendingAsync(); throw new Exception("expected lost receipt"); } catch(HttpRequestException) { count++; }
        Check(game.Phase==LocalPlayPhase.Result && game.PendingCount==1,"failed save retains result and summary");
        await game.SavePendingAsync();
        Check(payloads[0]==payloads[1] && eventIds[0]==eventIds[1],"retry retains exact event ID and body");
        Check(game.PendingCount==0 && game.Characters.characters.Single(c=>c.characterId=="locked").unlocked,"receipt applies unlock without duplicate queue");
        var sent=JObject.Parse(payloads[0]);
        Check((int)sent["itemUses"][0]["count"]==1 && (int)sent["itemCounters"][0]["count"]==1,"separate use/counter summary");
        Check(!payloads[0].Contains("photo") && !payloads[0].Contains("winner") && !payloads[0].Contains("userId"),"only aggregate progress goes to server");
        game.Retry();Check(game.SelectedSceneKey=="River" && game.Phase==LocalPlayPhase.CameraCheck,"retry retains map and returns camera check");
        Guid next=game.Begin(true,4);Check(next!=first,"new play gets new event ID");
        game.Finish(false);await game.SavePendingAsync();
        Check(JObject.Parse(payloads.Last())["itemUses"].Count()==0,"retry clears prior item counters");
        game.BackToSelection();Check(game.Phase==LocalPlayPhase.Selection,"back returns selection");
        var detail=await game.RefreshMapAsync("river");
        detail.mapVersion="tampered";
        game.Prepare("river",characterIds);
        Check(game.SelectedMap.mapVersion=="2.0.0" && game.SelectedSceneKey=="River2","fresh map detail selected with defensive copy");
        var selected=game.SelectedMap;selected.rulesVersion="tampered";
        Check(game.SelectedMap.rulesVersion=="2.0.0","game adapter cannot mutate selected rules");
        int beforeSimulation=submissions;
        game.Begin(true,4,true);game.RecordItem("MOCK_ONLY_ITEM");game.Finish(true);await game.SavePendingAsync();
        Check(game.Simulated && game.Phase==LocalPlayPhase.Result && game.PendingCount==0 && submissions==beforeSimulation,"simulation never submits achievement progress");
        game.Retry();game.Begin(true,4);game.CancelStart();
        Check(game.Phase==LocalPlayPhase.CameraCheck && game.EventId==Guid.Empty && game.PendingCount==0,"failed game startup can retry without awarding progress");
        game.Begin(true,4);game.Finish(true);await game.SavePendingAsync();
        Check(!game.Simulated && submissions==beforeSimulation+1 && (string)JObject.Parse(payloads.Last())["mapVersion"]=="2.0.0","real game after simulation uses refreshed map version");
        await auth.LogoutAsync();
        try { await game.SavePendingAsync();throw new Exception("wrong identity accepted"); } catch(ApiException e) when(e.StatusCode==401) { count++; }
        Check(game.Maps==null && game.PendingCount==0,"identity change clears private cache");
        Check(paths.All(p=>!p.Contains("/rooms") && !p.Contains("/races") && !p.Contains("/leaderboards")),"local flow never invokes retired APIs");
        return count;
    }
    sealed class Handler : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> run;
        public Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> run) {this.run=run;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>run(request,ct);
    }
}
