using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Core;
using Noddsay.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Noddsay.UI
{
    // Main-thread integration boundary for camera/motion, item logic and the result screen.
    // The optional built-in panel exposes the same flow without inventing tracking or a winner.
    public sealed class LocalGameApiBridge : MonoBehaviour
    {
        public static LocalGameApiBridge Instance { get; private set; }
        public event Action PlayStarted;
        public event Action ResultShown;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private bool visible, saving, cameraReady;
        private int trackedPlayers;
        private float trackingUpdatedAt = float.NegativeInfinity;
        private string status="", winner="", owner;
        private long identityVersion;
        private byte[] photo;
        private Texture2D preview;
        private GUIStyle label, heading, button;
        private Vector2 scroll;
        private LocalGameClient Client => AppSession.LocalGame;

        public static LocalGameApiBridge GetOrCreate()
        {
            if (Instance) return Instance;
            return new GameObject("LocalGameApiBridge").AddComponent<LocalGameApiBridge>();
        }
        private void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance=this; DontDestroyOnLoad(gameObject); SceneManager.sceneLoaded += SceneLoaded;
        }
        public void OpenMapSelection()
        {
            owner=AppSession.Auth.CurrentUser?.userId; identityVersion=AppSession.Auth.IdentityVersion;
            Client.BackToSelection(); ClearPhoto(); visible=true; status="";
        }
        public void SelectMap(string mapId)
        {
            Client.Prepare(mapId,MatchSetup.Characters); ResetTracking(); status="카메라와 네 명의 모션 연결을 확인하고 있어요.";
        }
        // Camera/AI module calls this regularly after assigning stable 1P~4P tracking slots.
        public void SetTrackingStatus(bool connected, int assignedPlayers)
        {
            cameraReady=connected; trackedPlayers=assignedPlayers; trackingUpdatedAt=Time.unscaledTime;
        }
        public void StartPlay()
        {
            string scene=Client.SelectedSceneKey;
            if (string.IsNullOrEmpty(scene) || !Application.CanStreamedLevelBeLoaded(scene))
                throw new InvalidOperationException("선택한 맵 씬이 빌드에 포함되어 있지 않아요.");
            Client.Begin(cameraReady && Time.unscaledTime-trackingUpdatedAt <= 2f,trackedPlayers);
            ClearPhoto(); visible=false; SceneManager.LoadScene(scene); PlayStarted?.Invoke();
        }
        public void ItemUsed(string itemId) => Client.RecordItem(itemId);
        public void ItemCountered(string itemId) => Client.RecordItem(itemId,true);

        // Accept one encoded camera photo per play. Never sends it to an API or writes it automatically.
        public bool CapturePhoto(byte[] png)
        {
            if (Client.Phase != LocalPlayPhase.Playing || photo != null) return false;
            if (png == null || png.Length < 8 || png.Length > 10*1024*1024
                || !png.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})) throw new ArgumentException("PNG photo up to 10 MiB required.");
            photo=(byte[])png.Clone(); return true;
        }
        // Game module computes the winner locally and calls this once on finish/abort.
        public async Task FinishAsync(bool completed, string winnerLabel)
        {
            Client.Finish(completed); winner=winnerLabel ?? "플레이 종료"; visible=true;
            if (photo != null) { preview=new Texture2D(2,2); if (!preview.LoadImage(photo)) { Destroy(preview); preview=null; } }
            ResultShown?.Invoke(); await SaveProgressAsync();
        }
        public async Task SaveProgressAsync()
        {
            if (saving) return;
            saving=true; status="업적을 저장하는 중…";
            try { await Client.SavePendingAsync(lifetime.Token); status="업적 저장 완료"; }
            catch (Exception e) { if (this) status=Describe(e)+" 같은 요청으로 다시 저장할 수 있어요."; }
            finally { saving=false; }
        }
        public string DownloadPhoto()
        {
            if (Client.Phase != LocalPlayPhase.Result || photo == null) throw new InvalidOperationException("결과 화면에 저장할 사진이 없어요.");
            string folder=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyPictures),"Noddsay");
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,"noddsay-"+Client.EventId.ToString("N")+".png");
            File.WriteAllBytes(path,photo); return path;
        }
        public void Retry()
        {
            Client.Retry(); ClearPhoto(); ResetTracking(); status="카메라와 네 명의 모션 연결을 다시 확인해 주세요.";
        }
        public void BackToCharacters()
        {
            Client.BackToSelection(); ClearPhoto(); ResetTracking(); visible=false;
            SceneManager.LoadScene("02_Character");
        }
        private void Update()
        {
            if (owner != null && (AppSession.Auth?.CurrentUser?.userId != owner || AppSession.Auth.IdentityVersion != identityVersion))
            { ClearPhoto(); Client?.Reset(); MatchSetup.Clear(); visible=false; owner=null; }
        }
        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Client?.Phase == LocalPlayPhase.Result) { ClearPhoto(); visible=false; Client.BackToSelection(); }
        }
        private void ResetTracking() { cameraReady=false; trackedPlayers=0; trackingUpdatedAt=float.NegativeInfinity; }
        private void ClearPhoto()
        {
            if (photo != null) Array.Clear(photo,0,photo.Length);
            photo=null; if (preview) Destroy(preview); preview=null;
        }
        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneLoaded; lifetime.Cancel(); lifetime.Dispose(); ClearPhoto(); if (Instance==this) Instance=null;
        }
        private static string Describe(Exception e) => e is ApiException api ? "저장 요청을 확인해 주세요 ("+api.Error?.code+")." : e is InvalidOperationException ? e.Message : "서버에 연결하지 못했어요.";
        private void Run(Action action) { try { action(); } catch(Exception e) { status=Describe(e); } }

        private void OnGUI()
        {
            if (!visible || Client == null) return;
            if (label == null)
            {
                label=new GUIStyle(GUI.skin.label){fontSize=22,wordWrap=true}; heading=new GUIStyle(label){fontSize=30,fontStyle=FontStyle.Bold};
                button=new GUIStyle(GUI.skin.button){fontSize=22,padding=new RectOffset(16,16,12,12)};
            }
            float width=Mathf.Min(840,Screen.width-40), height=Mathf.Min(780,Screen.height-40);
            GUILayout.BeginArea(new Rect((Screen.width-width)/2,(Screen.height-height)/2,width,height),GUI.skin.box);
            scroll=GUILayout.BeginScrollView(scroll);
            GUILayout.Label(Client.Phase == LocalPlayPhase.Selection ? "맵 선택" : Client.Phase == LocalPlayPhase.Result ? winner : "카메라·모션 연결 확인",heading);
            if (Client.Phase == LocalPlayPhase.Selection)
            {
                var available=Client.Maps?.maps.Where(m=>m.active).ToArray() ?? Array.Empty<Noddsay.Networking.Dtos.GameMap>();
                if (available.Length==0) GUILayout.Label("현재 선택할 수 있는 맵이 없어요. 잠시 후 다시 확인해 주세요.",label);
                foreach(var map in available) if (GUILayout.Button(map.name,button)) Run(()=>SelectMap(map.mapId));
            }
            else if (Client.Phase == LocalPlayPhase.CameraCheck)
            {
                bool fresh=Time.unscaledTime-trackingUpdatedAt<=2f;
                GUILayout.Label("카메라: "+(cameraReady && fresh ? "연결됨" : "확인 중")+" · 모션: "+(fresh?trackedPlayers:0)+" / 4명",label);
                GUI.enabled=cameraReady && fresh && trackedPlayers==4;
                if (GUILayout.Button("게임 시작",button)) Run(StartPlay);
                GUI.enabled=true;
            }
            else if (Client.Phase == LocalPlayPhase.Result)
            {
                if (preview) GUILayout.Label(preview,GUILayout.Height(260));
                GUI.enabled=photo != null;
                if (GUILayout.Button("사진 저장",button)) Run(()=>status="사진 저장: "+DownloadPhoto());
                GUI.enabled=true;
                if (GUILayout.Button("다시하기",button)) Run(Retry);
            }
            GUI.enabled=!saving;
            if (Client.PendingCount>0 && GUILayout.Button("업적 저장 다시 시도",button)) _=SaveProgressAsync();
            GUI.enabled=true;
            GUILayout.Label(status,label);
            if (Client.PendingCount>0) GUILayout.Label("저장 대기 "+Client.PendingCount+"건 · 앱을 닫거나 로그아웃하면 미저장 진행도가 사라져요.",label);
            if (GUILayout.Button("캐릭터 선택으로 돌아가기",button)) Run(BackToCharacters);
            GUILayout.EndScrollView(); GUILayout.EndArea();
        }
    }
}
