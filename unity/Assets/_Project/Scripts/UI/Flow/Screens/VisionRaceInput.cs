using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.UI.Flow.Screens
{
    /// <summary>
    /// 비전 입력 → 07 게임 플레이(2D 샌드박스 레이스). README의 안내대로 모션이 붙으면 RaceScreen.Stroke(player)를 불러요.
    /// 이 화면의 레이스 계산에는 후진이 없어서 BACKWARD는 적용하지 않아요(HUD에는 '입력 없음'으로 남아요).
    /// 입력 소스가 활성화돼 있는 동안은 RaceKeyboardInput(키보드·2팀 자동 젓기)을 멈춰 입력이 겹치지 않게 하고,
    /// 팀 카메라 칸(RaceTeamView.cam)에 모듈 영상을 팀 영역으로 잘라 보여줘요.
    /// </summary>
    public sealed class VisionRaceInput : MonoBehaviour
    {
        public RaceScreen race;
        public VisionInputRouter router;
        public VisionCameraFeed feed;
        [Min(0.1f), Tooltip("RowStateChanged FORWARD가 유지되는 동안 이 간격으로 Stroke(player)를 불러요.")]
        public float heldRowStrokeInterval = .8f;
        [Tooltip("입력 소스가 활성화되면 RaceKeyboardInput을 끄고(2팀 자동 젓기 포함), 끊기면 되돌려요.")]
        public bool suppressKeyboardWhileCameraConnected = true;
        [Tooltip("입력 소스가 활성화되면 샌드박스의 로컬 웹캠을 끄고 모듈 영상을 팀 칸에 보여줘요.")]
        public bool showModuleFeedInTeamCams = true;

        private RaceKeyboardInput keys;
        private bool suppressed, keysWereEnabled, webcamWasOn, webcamSuppressed;
        private bool wasRunning;
        private readonly HeldRowRepeater repeater = new HeldRowRepeater(.8f);
        private readonly Texture[] shownTexture = new Texture[VisionPlayerState.TeamCount];
        private readonly Rect[] shownUv = new Rect[VisionPlayerState.TeamCount];

        private void OnEnable()
        {
            if (router == null) router = GetComponent<VisionInputRouter>();
            if (feed == null && router != null) feed = router.GetComponent<VisionCameraFeed>();
            if (race == null || router == null)
            {
                Debug.LogWarning("[Vision] VisionRaceInput: RaceScreen 또는 VisionInputRouter가 없어요.", this);
                enabled = false;
                return;
            }
            keys = race.GetComponent<RaceKeyboardInput>();
            router.StrokeReceived += OnStroke;
            router.RowStateChanged += OnRowStateChanged;
        }

        private void OnDisable()
        {
            if (router != null)
            {
                router.StrokeReceived -= OnStroke;
                router.RowStateChanged -= OnRowStateChanged;
            }
            SetSuppressed(false);
            SetWebcamSuppressed(false);
            if (router != null) router.SetRound(RoundState.End);
            ClearTeamCams();
        }

        private void OnStroke(VisionPlayerState p, StrokeEvent e)
        {
            if (!CanApply) return;
            if (e.direction != StrokeDirection.Forward) return; // 2D 레이스에는 후진이 없어요.
            if (race.TryStroke(p.Player)) router.ReportApplied(p.Player, AppliedInput.Forward, false);
        }

        private void OnRowStateChanged(VisionPlayerState p, RowState state)
        {
            if (state != RowState.Forward)
            {
                router.ReportApplied(p.Player, AppliedInput.None, false);
                return;
            }
            repeater.Arm(p.Player);
        }

        private void Update()
        {
            if (router == null) return;
            SetSuppressed(suppressKeyboardWhileCameraConnected && router.HasSource);
            SetWebcamSuppressed(showModuleFeedInTeamCams && router.HasSource);
            bool running = race != null && race.Running;
            router.SetRound(running ? RoundState.Start : wasRunning ? RoundState.End : router.Round == RoundState.End ? RoundState.End : RoundState.Ready);
            wasRunning = running;
            if (CanApply)
            {
                repeater.Interval = heldRowStrokeInterval;
                // 2D 레이스에는 후진이 없어요(applyBackward=false).
                repeater.Tick(router.Players, router.IsPlayerSignalLive, Time.time, StrokeRace, ReportApplied, false);
            }
            UpdateTeamCams();
        }

        private bool StrokeRace(VisionPlayerState p, StrokeDirection direction)
        {
            if (!CanApply) return false;
            return race.TryStroke(p.Player);
        }

        private bool CanApply => race != null && race.Running && race.IsSimulation;

        private void ReportApplied(VisionPlayerState p, AppliedInput input, bool held) => router.ReportApplied(p.Player, input, held);

        private void SetSuppressed(bool on)
        {
            if (on == suppressed) return;
            suppressed = on;
            if (keys != null)
            {
                if (on) { keysWereEnabled = keys.enabled; keys.enabled = false; }
                else keys.enabled = keysWereEnabled;
            }
        }

        private void SetWebcamSuppressed(bool on)
        {
            if (on == webcamSuppressed) return;
            webcamSuppressed = on;
            if (on) { webcamWasOn = WebcamView.CameraOn; WebcamView.SetCameraOn(false); }
            else WebcamView.SetCameraOn(webcamWasOn);
        }

        private void UpdateTeamCams()
        {
            if (race == null || race.teams == null) return;
            bool show = showModuleFeedInTeamCams && feed != null && feed.Current != null;
            Texture texture = show ? feed.Current : null;
            for (int t = 0; t < race.teams.Length && t < VisionPlayerState.TeamCount; t++)
            {
                var cam = race.teams[t] != null ? race.teams[t].cam : null;
                if (cam == null) continue;
                Rect uv = texture != null ? VisionCameraFeed.ToUv(router.TeamRegionMirrorView(t), feed.IsMirrored) : default;
                if (shownTexture[t] == texture && shownUv[t] == uv) continue;
                shownTexture[t] = texture;
                shownUv[t] = uv;
                cam.SetExternalFeed(texture, uv);
            }
        }

        private void ClearTeamCams()
        {
            if (race == null || race.teams == null) return;
            for (int t = 0; t < race.teams.Length && t < VisionPlayerState.TeamCount; t++)
            {
                shownTexture[t] = null;
                var cam = race.teams[t] != null ? race.teams[t].cam : null;
                if (cam != null) cam.SetExternalFeed(null, default);
            }
        }
    }
}
