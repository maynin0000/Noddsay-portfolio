using System;
using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Motion
{
    /// <summary>Assign an IMotionSource component. Both fake input and real inference use the same v0.1 contract.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-200)]
    public sealed class VisionInputRouter : MonoBehaviour
    {
        public const int PlayerCount = 4, TeamCount = 2;
        [SerializeField, Tooltip("IMotionSource를 구현한 컴포넌트. 지금은 FakeMotionSource, 이후 CameraMotionSource로 교체합니다.")]
        private MonoBehaviour motionSource;
        [SerializeField] private RoundState initialRoundState = RoundState.Start;
        [SerializeField, Min(.05f)] private float strokeDisplaySeconds = .7f;
        [Header("팀 영상 영역 (거울 화면 기준, 왼쪽 위 원점, 0~1)")]
        [SerializeField] private Rect[] fallbackTeamRegions = { new Rect(0, 0, .5f, 1), new Rect(.5f, 0, .5f, 1) };
        [SerializeField, Range(0, .3f)] private float regionPadding = .04f;
        private VisionInputCore core;
        private VisionInputCore Core => core ?? (core = new VisionInputCore(() => Time.realtimeSinceStartup));
        public MonoBehaviour MotionSourceComponent { get => motionSource; set { motionSource = value; if (Application.isPlaying && isActiveAndEnabled) BindSource(); } }
        public IMotionSource Source => Core.Source;
        public bool HasSource => Source != null;
        public VisionPlayerState[] Players => Core.Players;
        public VisionPlayerState Player(int player) => Players[Mathf.Clamp(player, 0, 3)];
        public MotionStatus Status => Core.Status;
        public RoundState Round => Core.Round;
        public event Action<VisionPlayerState, StrokeEvent> StrokeReceived { add => Core.StrokeReceived += value; remove => Core.StrokeReceived -= value; }
        public event Action<VisionPlayerState, RowState> RowStateChanged { add => Core.RowStateChanged += value; remove => Core.RowStateChanged -= value; }
        public event Action<VisionPlayerState> TrackingChanged { add => Core.TrackingChanged += value; remove => Core.TrackingChanged -= value; }
        public event Action<GestureEvent> GestureReceived { add => Core.GestureReceived += value; remove => Core.GestureReceived -= value; }
        public event Action<int> RequestExpired { add => Core.RequestExpired += value; remove => Core.RequestExpired -= value; }
        /// <summary>Both rowers of a team showed the escape X; no request needed (S15P31A206-220).</summary>
        public event Action<Team> TeamEscapeReceived { add => Core.TeamEscapeReceived += value; remove => Core.TeamEscapeReceived -= value; }
        /// <summary>Both rowers of a team showed a standing team motion (the item use Eagle); no request needed, rowing never pauses (S15P31A206-250).</summary>
        public event Action<Team, MotionCode> TeamMotionReceived { add => Core.TeamMotionReceived += value; remove => Core.TeamMotionReceived -= value; }
        /// <summary>Pending motion prompts changed; the UI reads a snapshot without owning inference requests.</summary>
        public event Action RequestsChanged { add => Core.RequestsChanged += value; remove => Core.RequestsChanged -= value; }
        public event Action<MotionRequest> RequestStarted { add => Core.RequestStarted += value; remove => Core.RequestStarted -= value; }
        public event Action<MotionRequest, string> RequestResolved { add => Core.RequestResolved += value; remove => Core.RequestResolved -= value; }
        private void OnEnable() => Core.SetRound(initialRoundState);
        // A future CameraMotionSource may initialize in Awake/OnEnable. Bind after all scene Awake calls.
        private void Start() => BindSource();
        private void OnDisable() => Core.SetSource(null);
        private void BindSource() => Core.SetSource(motionSource != null && motionSource.isActiveAndEnabled ? motionSource as IMotionSource : null);
        private void Update() { BindSource(); Core.StrokeDisplaySeconds = strokeDisplaySeconds; Core.Tick(); }
        public void SetRound(RoundState state) => Core.SetRound(state);
        public bool Request(MotionRequest request) => Core.Request(request);
        public int AllocateRequestId() => Core.AllocateRequestId();
        public void ReleasePlayerInput(int player) => Core.ReleasePlayerInput(player);
        public void Cancel(int requestId) => Core.Cancel(requestId);
        public bool IsRequestPending(int requestId) => Core.IsRequestPending(requestId);
        public void CopyPendingRequestsTo(List<MotionRequest> destination) => Core.CopyPendingRequestsTo(destination);
        public void ReportApplied(int player, AppliedInput input, bool held) => Core.ReportApplied(player, input, held);
        public AppliedInput DisplayedInput(VisionPlayerState p) => Core.DisplayedInput(p);
        public bool IsPlayerSignalLive(VisionPlayerState p) => Core.IsPlayerSignalLive(p);
        public bool IsRecognized(VisionPlayerState p) => Core.IsRecognized(p);
        public string TrackingLabel(VisionPlayerState p) => !HasSource ? "입력 소스 없음" : IsRecognized(p) ? "인식됨" : p.Tracking == TrackingState.OutOfArea ? "영역 이탈" : "인식 안 됨";
        public string ConnectionLabel()
        {
            if (!HasSource) return "IMotionSource 컴포넌트를 연결하세요";
            if (Source is FakeMotionSource fake && !fake.HasValidKeyboardBindings) return "키 설정 없음/오류 · FakeMotionSource 참조 확인";
            string name = Source is FakeMotionSource ? "가짜 입력 · 카메라 인식 아님" : motionSource.GetType().Name;
            return name + " · " + Status.people + "명 · " + Status.fps.ToString("0") + "fps";
        }
        public Rect? PlayerRegionMirrorView(int player)
        {
            if (Source is IMotionPreviewSource preview && preview.TryGetPlayerRegion(player + 1, out var r)) return r;
            return null;
        }
        public Rect TeamRegionMirrorView(int team)
        {
            team = Mathf.Clamp(team, 0, 1);
            Rect fallback = fallbackTeamRegions != null && team < fallbackTeamRegions.Length ? fallbackTeamRegions[team] : new Rect(team * .5f, 0, .5f, 1);
            var first = PlayerRegionMirrorView(team * 2);
            var second = PlayerRegionMirrorView(team * 2 + 1);
            if (!first.HasValue || !second.HasValue) return Clamp(fallback);
            return Clamp(Rect.MinMaxRect(Mathf.Min(first.Value.xMin, second.Value.xMin) - regionPadding,
                Mathf.Min(first.Value.yMin, second.Value.yMin) - regionPadding,
                Mathf.Max(first.Value.xMax, second.Value.xMax) + regionPadding, Mathf.Max(first.Value.yMax, second.Value.yMax) + regionPadding));
        }
        private static Rect Clamp(Rect r)
        {
            float x = Mathf.Clamp(r.xMin, 0, .95f), y = Mathf.Clamp(r.yMin, 0, .95f);
            return Rect.MinMaxRect(x, y, Mathf.Clamp(r.xMax, x + .05f, 1), Mathf.Clamp(r.yMax, y + .05f, 1));
        }
    }
}
