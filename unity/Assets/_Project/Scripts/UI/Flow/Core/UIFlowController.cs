using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Core;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;
using Noddsay.UI.Flow.Screens;
using Noddsay.UI.Flow.Services;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Noddsay.UI.Flow
{
    /// <summary>
    /// 샌드박스(Sandbox_UIFlow)에서 9개 화면 프리팹을 순서대로 보여주는 관리자. 제품 화면은 Frontend(NodleihiFlow)가 담당하고,
    /// 계정·콘텐츠·한 판 상태는 둘이 같은 <see cref="MatchService"/>를 써요. 이 씬은 API/UI 회귀 검증용으로 보존하며 빌드에는 넣지 않아요.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIFlowController : MonoBehaviour
    {
        [Header("화면 프리팹 인스턴스 (빌더가 채워요)")]
        public FlowScreen[] screens;
        public UIToast toast;

        [Header("시작")]
        public FlowScreenId startScreen = FlowScreenId.Splash;

        [Header("샌드박스")]
        [Tooltip("실제 계정과 콘텐츠 API를 사용합니다. 끄면 화면 미리보기만 가능합니다.")]
        public bool useServerAuth = false;
        public string apiUrl = "http://localhost:8080/api/v1";
        [Tooltip("화면용 모의 경기. 켜져 있으면 업적을 저장하지 않습니다.")]
        public bool simulateGameplay = true;
        public bool IsSimulation => service != null ? service.IsSimulation : (!useServerAuth || simulateGameplay);
        public LocalGameClient Content => service?.Content;
        public event Action<GameMap, string[]> GameStartRequested;
        public event Action GameStopped;
        private bool cameraConnected, signingOut;
        private int trackedPlayers;
        private float trackingAt = float.NegativeInfinity;
        public bool TrackingReady => cameraConnected && trackedPlayers == 4 && Time.unscaledTime - trackingAt < 2f;
        [Tooltip("[ / ] 키로 이전·다음 화면, F1~F9로 바로 이동")]
        public bool sandboxShortcuts = false;
        [Tooltip("끄면 06·07 화면의 카메라 칸이 웹캠을 켜지 않아요.")]
        public bool useWebcam = true;
        [Tooltip("켜면 06~08 화면 뒤에 실제 강 맵(Stage01_River)을 불러와 뗏목 2대로 레이스해요. 끄면 2D 그림으로 돌아가요.")]
        public bool useRiverMap = true;
        public RiverStage riverStage;
        [Range(0f, 0.5f)] public float fadeSeconds = 0.18f;

        private MatchService service;
        public MatchService Service => service;
        public MatchSession Match => service?.Match;
        public IAuthService Auth => service?.Auth;
        public FlowScreenId Current { get; private set; }
        /// <summary>실제 강 맵 스테이지. 끄여 있거나 없으면 null → 화면들은 2D 모드로 동작해요.</summary>
        public RiverStage Stage => useRiverMap && riverStage && riverStage.Stage ? riverStage : null;

        private FlowScreen current;
        private Coroutine fade;
        private Task<bool> restoreLogin;

        /// <summary>The splash and title share one session check, including when opened directly in the editor.</summary>
        public Task<bool> RestoreLoginAsync() => restoreLogin ?? (restoreLogin = RestoreLogin());

        private async Task<bool> RestoreLogin()
        {
            try { return await Auth.TryRestoreAsync(); }
            catch (System.Exception) { return false; }
        }

        private void Awake()
        {
            var auth = useServerAuth ? (IAuthService)new ServerAuthService(apiUrl) : new MockAuthService();
            service = new MatchService(auth, useServerAuth, simulateGameplay);
            WebcamView.SetCameraOn(useWebcam);
            foreach (var screen in screens)
            {
                if (!screen) continue;
                screen.Bind(this);
                screen.gameObject.SetActive(false);
            }
        }

        private void Start() { Go(startScreen); }

        public T Get<T>() where T : FlowScreen
        {
            foreach (var screen in screens) if (screen is T) return (T)screen;
            return null;
        }

        public FlowScreen Find(FlowScreenId id)
        {
            foreach (var screen in screens) if (screen && screen.Id == id) return screen;
            return null;
        }

        public void Go(FlowScreenId id)
        {
            if (useServerAuth && id >= FlowScreenId.CharacterSelect && !Auth.IsLoggedIn) id = FlowScreenId.Login;
            if(signingOut) return;
            var next = Find(id);
            if (!next) { Debug.LogWarning("[UIFlow] 화면 프리팹이 없어요: " + id); return; }
            if (current)
            {
                current.Exit();
                current.gameObject.SetActive(false);
            }
            current = next;
            Current = id;
            next.gameObject.SetActive(true);
            next.transform.SetAsLastSibling();
            if (toast) toast.transform.SetAsLastSibling();
            if (next.Group) next.Group.alpha = fadeSeconds > 0f ? 0f : 1f;
            next.Enter();
            if (fade != null) StopCoroutine(fade);
            fade = StartCoroutine(FadeIn(next.Group));
        }

        public async Task PrepareAsync(CancellationToken ct)
        {
            service.SimulateGameplay = simulateGameplay;
            await service.PrepareAsync(ct);
            ResetTracking();
        }
        // Camera/game integrations call these on Unity's main thread.
        public void SetTrackingStatus(bool connected,int assignedPlayers)
        { cameraConnected=connected; trackedPlayers=assignedPlayers; trackingAt=Time.unscaledTime; }
        private void ResetTracking() { cameraConnected=false; trackedPlayers=0; trackingAt=float.NegativeInfinity; }
        public bool BeginRound()
        {
            try
            {
                if(!IsSimulation && !TrackingReady) { Toast("카메라와 네 명의 인식 상태를 다시 확인해 주세요."); return false; }
                if(!IsSimulation && GameStartRequested == null) { Toast("게임 연결이 준비되지 않았어요."); return false; }
                service.BeginRound(TrackingReady);
                Go(FlowScreenId.Race);
                if(!IsSimulation) GameStartRequested.Invoke(Content.SelectedMap,Match.characterIds.ToArray());
                return true;
            }
            catch(Exception e)
            {
                service.CancelStart();
                StopGame(); ResetTracking(); Go(FlowScreenId.MotionCheck);
                Toast(ServerAuthService.Describe(e)); return false;
            }
        }
        public bool ReportItem(string itemId,bool counter=false)
        {
            if(IsSimulation || Current != FlowScreenId.Race) return false;
            try { return service.ReportItem(itemId,counter); }
            catch(Exception e) { Toast(ServerAuthService.Describe(e)); return false; }
        }
        public bool ReportGameFinished(bool completed,int winner,float[] finishTimes,float[] syncRates)
        {
            if(IsSimulation || Current != FlowScreenId.Race || winner<0) return false;
            try
            {
                if(!service.RecordFinish(completed,winner,finishTimes,syncRates)) return false;
                StopGame(); Go(FlowScreenId.Result); return true;
            }
            catch(Exception e) { Toast(ServerAuthService.Describe(e)); return false; }
        }
        internal bool EndRound(bool completed)
        {
            try
            {
                service.FinishRound(completed);
                StopGame(); Go(FlowScreenId.Result); return true;
            }
            catch(Exception e) { Toast(ServerAuthService.Describe(e)); return false; }
        }
        public bool ReportPhoto(byte[] png)
        {
            if(IsSimulation || Current != FlowScreenId.Race || png==null || png.Length<24 || png.Length>10*1024*1024 || Match.photos.Count!=0) return false;
            byte[] signature={137,80,78,71,13,10,26,10};
            for(int i=0;i<8;i++) if(png[i]!=signature[i]) return false;
            uint width=((uint)png[16]<<24)|((uint)png[17]<<16)|((uint)png[18]<<8)|png[19];
            uint height=((uint)png[20]<<24)|((uint)png[21]<<16)|((uint)png[22]<<8)|png[23];
            if(width==0 || height==0 || width>4096 || height>4096) return false;
            var texture=new Texture2D(2,2);
            if(!texture.LoadImage(png)) { Destroy(texture); return false; }
            Match.photos.Add(new RacePhoto { texture=texture,zoneName="플레이 사진",takenAt=DateTime.Now }); return true;
        }
        public void RetryRound()
        {
            try { service.RetryRound(); ResetTracking(); Go(FlowScreenId.MotionCheck); }
            catch(Exception e) { Toast(ServerAuthService.Describe(e)); }
        }
        public void ReturnToSelection()
        {
            try { service.ReturnToSelection(); ResetTracking(); Go(FlowScreenId.CharacterSelect); }
            catch(Exception e) { Toast(ServerAuthService.Describe(e)); }
        }
        public void ReturnToMapSelection()
        {
            if(Current != FlowScreenId.MotionCheck) return;
            try
            {
                service.CancelStart(); service.ReturnToSelection();
                StopGame(); ResetTracking(); Go(FlowScreenId.MapSelect);
            }
            catch(Exception e) { Toast(ServerAuthService.Describe(e)); }
        }
        private async void Logout()
        {
            if(signingOut) return;
            signingOut=true; StopGame(); current?.Exit();
            try { await service.LogoutAsync(); }
            catch(Exception) { Toast("이 기기에서 로그아웃했어요. 서버 연결을 확인해 주세요."); }
            finally
            {
                if(this) { ResetTracking(); signingOut=false; Go(FlowScreenId.Title); }
            }
        }
        private void OnGUI()
        {
            if(Auth==null) return;
            GUILayout.BeginArea(new Rect(12,8,460,88));
            if(IsSimulation) GUILayout.Label("화면 미리보기 · 이번 경기는 업적에 저장되지 않아요");
            if(Auth.IsLoggedIn)
            {
                GUILayout.BeginHorizontal(); GUILayout.Label(Auth.DisplayName);
                int pending=Content?.PendingCount ?? 0;
                GUI.enabled=!signingOut;
                if(GUILayout.Button(pending>0 ? "로그아웃 (미저장 "+pending+"판 삭제)" : "로그아웃",GUILayout.Width(210))) Logout();
                GUI.enabled=true; GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }
        private void OnDestroy() { if(current) current.Exit(); StopGame(); Match?.ClearPhotos(); }

        private void StopGame()
        {
            if(GameStopped == null) return;
            foreach(Action stop in GameStopped.GetInvocationList())
                try { stop(); } catch(Exception e) { Debug.LogException(e); }
        }

        public void Toast(string message) { if (toast) toast.Show(message); else Debug.Log("[UIFlow] " + message); }

        private IEnumerator FadeIn(CanvasGroup group)
        {
            if (!group) yield break;
            if (fadeSeconds <= 0f) { group.alpha = 1f; yield break; }
            for (float t = 0f; t < fadeSeconds; t += Time.unscaledDeltaTime)
            {
                group.alpha = t / fadeSeconds;
                yield return null;
            }
            group.alpha = 1f;
        }

        private void Update()
        {
            if(signingOut) return;
            if(service.SessionLost && Current >= FlowScreenId.CharacterSelect)
            {
                StopGame(); service.ResetAfterSessionLoss();
                ResetTracking(); Go(FlowScreenId.Login); Toast("로그인이 만료됐어요. 다시 로그인해 주세요.");
            }
            // No screen skipping in server mode: preparing/beginning/finishing must stay ordered.
            if (!sandboxShortcuts || useServerAuth) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            // 입력칸에 글자를 치는 중에는 단축키를 쓰지 않아요.
            var selected = UnityEngine.EventSystems.EventSystem.current ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
            if (selected && selected.GetComponent<TMPro.TMP_InputField>()) return;

            int now = (int)Current;
            if (kb.leftBracketKey.wasPressedThisFrame && now > 0) Go((FlowScreenId)(now - 1));
            if (kb.rightBracketKey.wasPressedThisFrame && now < (int)FlowScreenId.Result) Go((FlowScreenId)(now + 1));
            Key[] fKeys = { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8, Key.F9 };
            for (int i = 0; i < fKeys.Length; i++)
                if (kb[fKeys[i]].wasPressedThisFrame) Go((FlowScreenId)i);
        }
    }
}
