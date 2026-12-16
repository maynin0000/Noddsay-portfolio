using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>개발용 키보드(A/D/Z/C)와 비전 입력이 같은 보트에 겹치지 않게 하는 방식.</summary>
    public enum DevKeyboardPolicy
    {
        /// <summary>키보드를 그대로 둬요(둘 다 TryStroke를 부르므로 동시에 치면 두 번 저어져요).</summary>
        KeepKeyboard,
        /// <summary>입력 소스가 활성화돼 있는 동안만 보트의 키보드를 꺼요. 끊기면 다시 켜져 혼자서도 테스트할 수 있어요.</summary>
        DisableWhileMotionSourceActive,
        /// <summary>이 드라이버가 켜져 있는 동안 키보드를 꺼요.</summary>
        DisableKeyboard
    }

    /// <summary>
    /// 비전 입력(1P~4P) → 팀 보트. 각 팀의 <see cref="KeyboardRowingBoat"/>에 플레이어의 노(1P·3P 왼쪽, 2P·4P 오른쪽)로
    /// <see cref="KeyboardRowingBoat.TryStroke"/>를 불러요. 방향 조작은 보트의 기존 규칙 그대로예요:
    /// 왼쪽만 전진하면 오른쪽으로 돌고, 한쪽 전진·한쪽 후진이면 제자리 회전(게임 설계 v1 §방향).
    /// 이동·회전 크기는 보트 프리팹의 strokeSpeed·strokeTurnDegrees·backstrokeSpeed가 정해요.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-150)]
    public sealed class VisionTeamBoatDriver : MonoBehaviour
    {
        [SerializeField] private VisionInputRouter router;
        [SerializeField, Tooltip("0 = 1팀(1P·2P) 보트, 1 = 2팀(3P·4P) 보트. 비워 두면 그 팀 입력은 어디에도 적용되지 않아요.")]
        private KeyboardRowingBoat[] teamBoats = new KeyboardRowingBoat[VisionPlayerState.TeamCount];
        [SerializeField] private RaceTeamDefinition[] teamDefinitions;
        public void SetTeamDefinitions(RaceTeamDefinition[] definitions)
        {
            teamDefinitions = definitions;
            AssignInventoryTeams();
        }
        private void AssignInventoryTeams()
        {
            if (teamDefinitions == null) return;
            for (int i = 0; i < teamBoats.Length && i < teamDefinitions.Length; i++)
                if (teamBoats[i] != null && teamBoats[i].TryGetComponent(out ItemInventory inventory)) inventory.Team = teamDefinitions[i];
        }

        [Header("입력 → 스트로크")]
        [SerializeField, Min(0.1f), Tooltip("RowStateChanged 상태(FORWARD/BACKWARD)가 유지되는 동안 이 간격으로 TryStroke를 반복해요. 보트의 strokeCooldown(0.22초)보다 길게.")]
        private float heldRowStrokeInterval = 0.8f;
        [SerializeField, Tooltip("끄면 BACKWARD 스트로크·상태를 무시해요(전진만 검증할 때).")]
        private bool applyBackwardStrokes = true;

        [Header("개발용 키보드와의 중복 방지")]
        [SerializeField] private DevKeyboardPolicy keyboardPolicy = DevKeyboardPolicy.DisableWhileMotionSourceActive;

        [Header("경기 흐름 게이트")]
        [SerializeField, Tooltip("끄면 입력 이벤트는 계속 받지만 보트에 스트로크를 넣지 않아요(튜토리얼·카메라 확인·카운트다운 동안). 거부된 입력은 '입력 없음'으로 표시돼요.")]
        private bool strokesEnabled = true;
        /// <summary>Race-flow gate: requests and tracking keep working, but no stroke reaches a boat while false.</summary>
        public bool StrokesEnabled { get => strokesEnabled; set => strokesEnabled = value; }

        private readonly HeldRowRepeater repeater = new HeldRowRepeater(0.8f);
        private bool[] keyboardWasOn = new bool[VisionPlayerState.TeamCount];
        private bool keyboardSuppressed;
        private VisionLowLogPassage passage;

        public VisionInputRouter Router { get => router; set => router = value; }
        public KeyboardRowingBoat BoatOf(int team) => team >= 0 && team < teamBoats.Length ? teamBoats[team] : null;

        public void SetBoat(int team, KeyboardRowingBoat boat)
        {
            if (teamBoats.Length < VisionPlayerState.TeamCount) System.Array.Resize(ref teamBoats, VisionPlayerState.TeamCount);
            if (team >= 0 && team < teamBoats.Length) teamBoats[team] = boat;
            AssignInventoryTeams();
        }

        private void Reset()
        {
            router = GetComponent<VisionInputRouter>();
        }

        private void OnEnable()
        {
            passage = GetComponent<VisionLowLogPassage>();
            AssignInventoryTeams();
            if (router == null) router = GetComponent<VisionInputRouter>();
            if (router == null)
            {
                Debug.LogWarning("[Vision] VisionTeamBoatDriver: 씬에 VisionInputRouter가 없어요.", this);
                enabled = false;
                return;
            }
            if (keyboardWasOn.Length != teamBoats.Length) keyboardWasOn = new bool[teamBoats.Length];
            router.StrokeReceived += OnStroke;
            router.RowStateChanged += OnRowStateChanged;
            ApplyKeyboardPolicy();
        }

        private void OnDisable()
        {
            if (router != null)
            {
                router.StrokeReceived -= OnStroke;
                router.RowStateChanged -= OnRowStateChanged;
            }
            RestoreKeyboard();
        }

        /// <summary>StrokeDetected 한 번 = TryStroke 한 번. 보트가 받아들였을 때만 '적용됨'으로 알려요.</summary>
        private void OnStroke(VisionPlayerState p, StrokeEvent e)
        {
            var boat = BoatOf(p.Team);
            if (!strokesEnabled || boat == null || (passage != null && passage.Blocks(boat))) return;
            if (e.direction == StrokeDirection.Backward && !applyBackwardStrokes) return;
            if (boat.TryStroke(ToBoat(p.Side), ToBoat(e.direction)))
                router.ReportApplied(p.Player, VisionPlayerState.ToApplied(e.direction), false);
        }

        /// <summary>RowStateChanged 상태가 바뀌었어요. NONE(해제)은 즉시 '입력 없음'으로, 유지 상태는 Update에서 간격마다 저어요.</summary>
        private void OnRowStateChanged(VisionPlayerState p, RowState state)
        {
            if (state == RowState.None || (state == RowState.Backward && !applyBackwardStrokes))
            {
                router.ReportApplied(p.Player, AppliedInput.None, false);
                return;
            }
            repeater.Arm(p.Player); // 첫 스트로크는 바로.
        }

        private void Update()
        {
            if (router == null) return;
            ApplyKeyboardPolicy();
            repeater.Interval = heldRowStrokeInterval;
            repeater.Tick(router.Players, router.IsPlayerSignalLive, Time.time, TryStrokeBoat, ReportApplied, applyBackwardStrokes);
        }

        private bool TryStrokeBoat(VisionPlayerState p, StrokeDirection direction)
        {
            var boat = BoatOf(p.Team);
            return strokesEnabled && boat != null && (passage == null || !passage.Blocks(boat)) && boat.TryStroke(ToBoat(p.Side), ToBoat(direction));
        }

        private void ReportApplied(VisionPlayerState p, AppliedInput input, bool held) => router.ReportApplied(p.Player, input, held);

        private void ApplyKeyboardPolicy()
        {
            bool suppress = keyboardPolicy == DevKeyboardPolicy.DisableKeyboard
                || (keyboardPolicy == DevKeyboardPolicy.DisableWhileMotionSourceActive && router.HasSource);
            if (suppress == keyboardSuppressed) return;
            keyboardSuppressed = suppress;
            for (int t = 0; t < teamBoats.Length; t++)
            {
                var boat = teamBoats[t];
                if (boat == null) continue;
                if (suppress)
                {
                    keyboardWasOn[t] = boat.KeyboardControl;
                    boat.KeyboardControl = false;
                }
                else boat.KeyboardControl = keyboardWasOn[t];
            }
        }

        private void RestoreKeyboard()
        {
            if (!keyboardSuppressed) return;
            keyboardSuppressed = false;
            for (int t = 0; t < teamBoats.Length; t++)
                if (teamBoats[t] != null) teamBoats[t].KeyboardControl = keyboardWasOn[t];
        }

        private static KeyboardRowingBoat.OarSide ToBoat(OarSide side) =>
            side == OarSide.Left ? KeyboardRowingBoat.OarSide.Left : KeyboardRowingBoat.OarSide.Right;

        private static KeyboardRowingBoat.StrokeDirection ToBoat(StrokeDirection direction) =>
            direction == StrokeDirection.Backward ? KeyboardRowingBoat.StrokeDirection.Backward : KeyboardRowingBoat.StrokeDirection.Forward;
    }
}
