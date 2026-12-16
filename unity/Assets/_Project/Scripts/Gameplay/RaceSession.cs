using System;
using Noddsay.Core;
using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.Gameplay
{
    public enum RaceState { Idle, Holding, Racing, Finished }

    /// <summary>
    /// Owns one race on a stage: the common start clock, hold/release of both rafts, the finish rule
    /// (<see cref="RaceOutcome"/>), the escape X at any time plus a stuck-boat reminder, and the "rowing together" measure.
    /// It composes the authored boats, input rig and obstacles; it never duplicates their physics.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-120)]
    public sealed class RaceSession : MonoBehaviour
    {
        [SerializeField] private RaceStageRoot stage;
        [SerializeField, Tooltip("Shared rules asset: second-team grace, time limit and SOS prompt timing.")]
        private GameRules rules;
        [SerializeField, Min(0f), Tooltip("Planar speed under which a rowing boat counts as wedged.")]
        private float stuckSpeed = .3f;

        private readonly float[] finishTimes = { -1f, -1f };
        private readonly float[] rowingSeconds = new float[VisionPlayerState.TeamCount], togetherSeconds = new float[VisionPlayerState.TeamCount];
        private readonly float[] escapePromptUntil = new float[VisionPlayerState.TeamCount];
        private readonly int[] lastStrokeTotals = new int[VisionPlayerState.TeamCount];
        private readonly float[] lastStrokeAt = new float[VisionPlayerState.TeamCount], escapeRetryAt = new float[VisionPlayerState.TeamCount];
        private readonly float[] stuckSince = { -1f, -1f };
        private float startedAt = -1f, frozenElapsed;
        private bool subscribed;
        private readonly RowingCombo[] combos = new RowingCombo[VisionPlayerState.TeamCount];
        private readonly KeyboardRowingBoat[] comboBoats = new KeyboardRowingBoat[VisionPlayerState.TeamCount];
        private readonly float[] comboRespawnAt = new float[VisionPlayerState.TeamCount];
        public int ComboCapacity => rules ? rules.ComboCapacity : 1;
        public int ComboCount(int team) => team >= 0 && team < combos.Length ? combos[team]?.Count ?? 0 : 0;
        private void ResetCombos()
        {
            for (int t = 0; t < combos.Length; t++)
            {
                if (comboBoats[t]) comboBoats[t].StrokeAccepted -= OnAcceptedStroke;
                comboBoats[t] = stage ? stage.Boat(t) : null;
                combos[t] = rules ? new RowingCombo(rules.ComboCapacity, rules.ComboPairWindowSeconds) : null;
                if (!comboBoats[t]) continue;
                comboRespawnAt[t] = comboBoats[t].LastRespawnTime;
                comboBoats[t].StrokeAccepted += OnAcceptedStroke;
            }
        }
        private void OnAcceptedStroke(KeyboardRowingBoat boat, KeyboardRowingBoat.OarSide side, KeyboardRowingBoat.StrokeDirection direction)
        {
            if (!IsRacing || !rules) return;
            int team = Array.IndexOf(comboBoats, boat);
            if (team < 0 || combos[team] == null) return;
            var combo = combos[team];
            if (boat.IsComboBoostActive) { combo.ClearPending(); return; }
            if (comboRespawnAt[team] != boat.LastRespawnTime) { combo.Reset(); comboRespawnAt[team] = boat.LastRespawnTime; }
            if (combo.Accept(side == KeyboardRowingBoat.OarSide.Left ? 0 : 1, direction == KeyboardRowingBoat.StrokeDirection.Forward, Time.time)
                && boat.TryStartComboBoost(rules.ComboBoostSpeedMultiplier, rules.ComboBoostDurationSeconds)) combo.Reset();
        }
        private void TickCombo(int team, KeyboardRowingBoat boat)
        {
            var combo = combos[team]; if (combo == null) return;
            if (comboRespawnAt[team] != boat.LastRespawnTime || boat.HasFinished)
            { combo.Reset(); comboRespawnAt[team] = boat.LastRespawnTime; return; }
            // Pause pairing across stun, gesture requests and lost tracking; never join stale strokes.
            var router = Router;
            bool ready = router != null && router.IsPlayerSignalLive(router.Player(team * 2)) && router.IsPlayerSignalLive(router.Player(team * 2 + 1));
            if (boat.IsStunned || boat.IsEscapeHeld || !ready || (stage.Passage && stage.Passage.IsPassing(team))) combo.ClearPending();
            else combo.Tick(Time.time);
        }

        public RaceState State { get; private set; } = RaceState.Idle;
        public RaceStageRoot Stage => stage;
        public GameplayLogRecorder Telemetry { get; private set; }
        public Guid EventId { get; private set; }
        /// <summary>The shared rules asset of this race (null in a bare stage).</summary>
        public GameRules Rules => rules;
        public bool IsRacing => State == RaceState.Racing;
        /// <summary>Latched after either boat accepts its first stroke in this race; preparation and recognition do not count.</summary>
        public bool HasAppliedStroke { get; private set; }
        /// <summary>Race clock shared by both teams: 0 before the start, frozen once the race is over.</summary>
        public float Elapsed => State == RaceState.Racing ? Time.time - startedAt : frozenElapsed;
        public float FinishTime(int team) => team >= 0 && team < finishTimes.Length ? finishTimes[team] : -1f;
        public float[] FinishTimesCopy() => (float[])finishTimes.Clone();
        public int Winner => RaceOutcome.Winner(finishTimes);
        public float SecondTeamGraceSeconds => rules != null ? rules.SecondTeamGraceSeconds : 15f;
        public float TimeLimitSeconds => rules != null ? rules.RaceTimeLimitSeconds : 0f;
        public float GraceRemaining => State == RaceState.Racing ? RaceOutcome.GraceRemaining(finishTimes, Elapsed, SecondTeamGraceSeconds) : 0f;
        /// <summary>Fraction of a team's rowing time during which both rowers had an applied input at once (0..1).</summary>
        public float TogetherRatio(int team) => team >= 0 && team < rowingSeconds.Length && rowingSeconds[team] > 0f ? Mathf.Clamp01(togetherSeconds[team] / rowingSeconds[team]) : 0f;
        /// <summary>The stuck-boat reminder ("둘이 함께 X") is showing; X itself works with or without it.</summary>
        public bool IsEscapePromptActive(int team) => team >= 0 && team < escapePromptUntil.Length && Time.time < escapePromptUntil[team];

        /// <summary>Raised once when the race is over (both finished, grace elapsed or time limit).</summary>
        public event Action<RaceSession> Finished;
        /// <summary>Short HUD notices: team index and text (SOS results, finish).</summary>
        public event Action<int, string> Notice;

        private VisionInputRouter Router => stage != null ? stage.Router : null;

        private void Awake()
        {
            if (stage == null) stage = GetComponent<RaceStageRoot>();
            Telemetry = GetComponent<GameplayLogRecorder>() ?? gameObject.AddComponent<GameplayLogRecorder>();
            ApplyEmergencyRules();
        }

        private void ApplyEmergencyRules()
        {
            if (!stage || !rules) return;
            for (int team = 0; team < VisionPlayerState.TeamCount; team++)
            {
                var boat = stage.Boat(team);
                if (boat) boat.ConfigureEmergencyReset(rules);
            }
        }

        private void OnEnable()
        {
            Subscribe();
            foreach (var boat in comboBoats)
                if (boat) { boat.StrokeAccepted -= OnAcceptedStroke; boat.StrokeAccepted += OnAcceptedStroke; }
        }
        private void OnDisable()
        {
            Unsubscribe(); ClearEscapePrompts();
            foreach (var boat in comboBoats) if (boat) boat.StrokeAccepted -= OnAcceptedStroke;
        }

        private void Subscribe()
        {
            if (subscribed || Router == null) return;
            Router.TeamEscapeReceived += OnTeamEscape;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (Router != null) Router.TeamEscapeReceived -= OnTeamEscape;
            subscribed = false;
        }

        /// <summary>Preparation: rafts parked at the start line, motion requests allowed, no stroke reaches a boat.</summary>
        public void Hold()
        {
            ApplyEmergencyRules();
            Subscribe();
            ClearEscapePrompts();
            ResetCombos();
            State = RaceState.Holding;
            HasAppliedStroke = false;
            frozenElapsed = 0f; startedAt = -1f;
            finishTimes[0] = finishTimes[1] = -1f;
            for (int team = 0; team < VisionPlayerState.TeamCount; team++)
            {
                var boat = stage.Boat(team);
                if (boat == null) continue;
                boat.Restart();
                SetHeld(boat, true);
            }
            if (stage.Driver != null) stage.Driver.StrokesEnabled = false;
            // Gesture requests (ready pose, tutorial) only work while the round is Start; the driver gate keeps the boats still.
            if (Router != null) Router.SetRound(RoundState.Start);
        }

        /// <summary>Countdown reached "go": both rafts are released on the same frame and the shared clock starts.</summary>
        public bool Begin()
        {
            if (State != RaceState.Holding || stage == null || !stage.IsComplete) return false;
            ApplyEmergencyRules();
            Subscribe();
            for (int team = 0; team < VisionPlayerState.TeamCount; team++)
            {
                var boat = stage.Boat(team);
                SetHeld(boat, false);
                boat.Restart();
                rowingSeconds[team] = togetherSeconds[team] = 0f;
                lastStrokeTotals[team] = boat.LeftStrokes + boat.RightStrokes;
                lastStrokeAt[team] = -100f; escapeRetryAt[team] = 0f;
                stuckSince[team] = -1f;
            }
            finishTimes[0] = finishTimes[1] = -1f;
            if (Router != null) Router.SetRound(RoundState.Start);
            if (stage.Driver != null) stage.Driver.StrokesEnabled = true;
            ResetCombos();
            startedAt = Time.time;
            HasAppliedStroke = false;
            State = RaceState.Racing;
            var local = AppSession.LocalGame;
            var candidate = local != null && local.Phase == Noddsay.Networking.LocalPlayPhase.Playing ? local.EventId : Guid.Empty;
            EventId = candidate != Guid.Empty && candidate != EventId ? candidate : Guid.NewGuid();
            Telemetry.Begin(this);
            if (stage.CameraSource) stage.CameraSource.BeginRace(EventId); // 경기/카메라/실시간 로그 공통 ID
            return true;
        }

        /// <summary>Back out of a race or a preparation: rafts held, requests cancelled, no result.</summary>
        public void Abort()
        {
            if (State == RaceState.Idle) return;
            if (State == RaceState.Racing) Telemetry.Finish("ABORTED");
            if (stage.CameraSource) stage.CameraSource.AbortRace(); // 카메라: 하이라이트 버림 · 인식 요약은 그만둔 경기로
            frozenElapsed = State == RaceState.Racing ? Time.time - startedAt : 0f;
            Hold();
        }

        /// <summary>
        /// User intent from the HUD SOS button or both rowers' X: the boat decides whether an escape is possible right now
        /// (20 s cooldown, not while crocodile-held, airborne or held by the sphinx quiz).
        /// </summary>
        public bool RequestEscape(int team)
        {
            var boat = stage != null ? stage.Boat(team) : null;
            if (State != RaceState.Racing || boat == null) return false;
            bool ok = boat.TryEscape();
            if (ok) escapePromptUntil[team] = 0f;
            ShowEscapeNotice(team, boat, ok);
            return ok;
        }

        // Escape X at any time (S15P31A206-220): no request, so rowing is never blocked while waiting for it.
        private void OnTeamEscape(Team team)
        {
            int t = (int)team;
            if (State != RaceState.Racing || t < 0 || t >= finishTimes.Length || finishTimes[t] >= 0f) return;
            var boat = stage != null ? stage.Boat(t) : null;
            // Crocodile claps briefly look like X (11-06 race recording): stay silent where X cannot escape anyway.
            if (boat == null || boat.IsCrocodileHeld || (boat.CourseMotor != null && !boat.CourseMotor.CanRow)) return;
            RequestEscape(t);
        }

        private void ShowEscapeNotice(int team, KeyboardRowingBoat boat, bool succeeded)
        {
            Notice?.Invoke(team, succeeded ? "SOS · 중앙으로 복귀!"
                : boat && boat.EscapeCooldownRemaining > 0f
                    ? "SOS 재사용까지 " + Mathf.CeilToInt(boat.EscapeCooldownRemaining) + "초"
                    : "지금은 탈출할 수 없어요");
        }

        private void Update()
        {
            if (State != RaceState.Racing || stage == null) return;
            float elapsed = Elapsed;
            for (int team = 0; team < VisionPlayerState.TeamCount; team++)
            {
                var boat = stage.Boat(team);
                if (boat == null) continue;
                int strokes = boat.LeftStrokes + boat.RightStrokes;
                if (strokes != lastStrokeTotals[team])
                {
                    lastStrokeTotals[team] = strokes;
                    lastStrokeAt[team] = Time.time;
                    HasAppliedStroke = true;
                }
                if (finishTimes[team] < 0f && boat.HasFinished)
                {
                    finishTimes[team] = elapsed;
                    GameAudio.Play("Finish");
                    escapePromptUntil[team] = 0f;
                    Notice?.Invoke(team, "도착!");
                }
                TickCombo(team, boat);
                MeasureTogether(team);
                UpdateEscapePrompt(team, boat);
            }
            if (RaceOutcome.IsOver(finishTimes, elapsed, SecondTeamGraceSeconds, TimeLimitSeconds)) End(elapsed);
        }

        private void End(float elapsed)
        {
            frozenElapsed = elapsed;
            State = RaceState.Finished;
            Telemetry.Finish(finishTimes[0]>=0f && finishTimes[1]>=0f ? "COMPLETED" : TimeLimitSeconds>0f && elapsed>=TimeLimitSeconds ? "TIME_LIMIT" : "GRACE_TIMEOUT");
            ClearEscapePrompts();
            if (stage.Driver != null) stage.Driver.StrokesEnabled = false;
            for (int team = 0; team < VisionPlayerState.TeamCount; team++)
            {
                var boat = stage.Boat(team);
                if (boat != null) SetHeld(boat, true);
            }
            if (stage.CameraSource) stage.CameraSource.EndRace(); // 카메라: 팀별 웃음 하이라이트(최대 10초씩) → LastHighlights, 인식 요약 · 진단 로그 마무리
            Finished?.Invoke(this);
        }

        private void MeasureTogether(int team)
        {
            var router = Router;
            if (router == null || finishTimes[team] >= 0f) return;
            bool left = router.DisplayedInput(router.Player(team * 2)) != AppliedInput.None;
            bool right = router.DisplayedInput(router.Player(team * 2 + 1)) != AppliedInput.None;
            if (left || right) rowingSeconds[team] += Time.deltaTime;
            if (left && right) togetherSeconds[team] += Time.deltaTime;
        }

        /// <summary>
        /// A team that keeps rowing without moving is wedged: remind both rowers that X escapes. X works at any time
        /// (S15P31A206-220), so this is only a notice, never a motion request that would stop rowing.
        /// </summary>
        private void UpdateEscapePrompt(int team, KeyboardRowingBoat boat)
        {
            var router = Router;
            if (router == null || !router.HasSource || router.Round != RoundState.Start) return;
            float promptAfter = rules != null ? rules.StuckSecondsBeforeEscapePrompt : 2.5f;
            bool passing = stage.Passage != null && stage.Passage.IsPassing(team);
            bool wedged = finishTimes[team] < 0f && boat.CanEscape && boat.IsAfloat && !boat.IsStunned && !passing
                && boat.Speed < stuckSpeed
                && Time.time - lastStrokeAt[team] <= promptAfter;
            if (!wedged) stuckSince[team] = -1f;
            else if (stuckSince[team] < 0f) stuckSince[team] = Time.time;
            if (!wedged || IsEscapePromptActive(team) || Time.time - stuckSince[team] < promptAfter || Time.time < escapeRetryAt[team]) return;
            float window = rules != null ? rules.EscapePromptWindowSeconds : 6f;
            escapePromptUntil[team] = Time.time + window;
            escapeRetryAt[team] = Time.time + window + 3f; // still wedged: remind again 3 s after the reminder ends
            Notice?.Invoke(team, "배가 걸렸어요 · 둘이 함께 X!");
        }

        private void ClearEscapePrompts()
        {
            for (int team = 0; team < escapePromptUntil.Length; team++) escapePromptUntil[team] = escapeRetryAt[team] = 0f;
        }

        private static void SetHeld(KeyboardRowingBoat boat, bool held)
        {
            var body = boat.Body;
            if (held && !body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.isKinematic = held || boat.CourseMotor != null;
            boat.enabled = !held;
        }
    }
}
