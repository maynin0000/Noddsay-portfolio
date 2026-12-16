using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Noddsay.Motion
{
    /// <summary>Keyboard event source, not camera recognition. Replace the router reference with CameraMotionSource later.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-100)]
    public sealed class FakeMotionSource : MonoBehaviour, IMotionSource, ITeamEscapeSource, ITeamMotionSource
    {
        [SerializeField] private bool trackAllOnEnable = true;
        [SerializeField] private MotionKeyboardBindings keyboardBindings;
        public MotionKeyboardBindings KeyboardBindings { get => keyboardBindings; set => keyboardBindings = value; }
        public bool HasValidKeyboardBindings => keyboardBindings != null && keyboardBindings.IsValid;
        public string KeyboardSummary => keyboardBindings != null ? keyboardBindings.Summary() : "키 설정 에셋 없음";
        public string GestureKeyLabel(int slot) => keyboardBindings != null ? keyboardBindings.GestureLabel(slot) : "—";
        [SerializeField, Tooltip("H/J/K/L로 각 자리에서 감지한 것으로 보낼 모션. 기본은 숙이기(Bow). 요청된 모션만 성공합니다.")]
        private MotionCode simulatedGesture = MotionCode.Bow;
        public MotionCode SimulatedGesture { get => simulatedGesture; set => simulatedGesture = value; }
        /// <summary>Dev gesture key: answers what the seat is currently asked for (Bow at a log, CrocClap in the jaws), else the simulated code.</summary>
        public int SimulateGesture(int playerSlot) => Input.DetectGesture(playerSlot, Input.RequestedCode(playerSlot, simulatedGesture) ?? simulatedGesture);
        private ManualMotionSource input;
        public ManualMotionSource Input => input ?? (input = new ManualMotionSource(() => (long)(Time.realtimeSinceStartupAsDouble * 1000)));
        public event Action<StrokeEvent> StrokeDetected { add => Input.StrokeDetected += value; remove => Input.StrokeDetected -= value; }
        public event Action<RowStateEvent> RowStateChanged { add => Input.RowStateChanged += value; remove => Input.RowStateChanged -= value; }
        public event Action<GestureEvent> GestureDetected { add => Input.GestureDetected += value; remove => Input.GestureDetected -= value; }
        public event Action<TrackingEvent> TrackingChanged { add => Input.TrackingChanged += value; remove => Input.TrackingChanged -= value; }
        public event Action<Team> TeamEscapeDetected { add => Input.TeamEscapeDetected += value; remove => Input.TeamEscapeDetected -= value; }
        public event Action<Team, MotionCode> TeamMotionDetected { add => Input.TeamMotionDetected += value; remove => Input.TeamMotionDetected -= value; }
        public MotionStatus Status => Input.Status;
        public TrackingState GetTracking(int slot) => Input.GetTracking(slot);
        public void Request(MotionRequest request) => Input.Request(request);
        public void Cancel(int requestId) => Input.Cancel(requestId);
        public void SetRound(RoundState state) => Input.SetRound(state);
        private void OnEnable() { if (trackAllOnEnable) for (int slot = 1; slot <= 4; slot++) Input.SetTracking(slot, TrackingState.Tracked); }
        private void OnDisable() => Input.SetRound(RoundState.End);
        private void Update()
        {
            var k = Keyboard.current;
            if (k == null || !Application.isFocused) return;
            PollKeyboard(k);
        }
        internal void PollKeyboard(Keyboard keyboard)
        {
            if (keyboardBindings == null || !keyboardBindings.IsValid) return;
            foreach (var keys in keyboardBindings.players)
            {
                if (keys == null) continue;
                int slot = keys.playerSlot;
                if (Pressed(keyboard, keys.forward)) Input.Stroke(slot, StrokeDirection.Forward);
                if (Pressed(keyboard, keys.backward)) Input.Stroke(slot, StrokeDirection.Backward);
                if (Pressed(keyboard, keys.heldRow)) Input.Row(slot, Input.GetRow(slot) == RowState.None ? RowState.Forward : RowState.None);
                if (Pressed(keyboard, keys.tracking)) Input.SetTracking(slot, Input.GetTracking(slot) == TrackingState.Tracked ? TrackingState.Lost : TrackingState.Tracked);
                if (Pressed(keyboard, keys.gesture)) SimulateGesture(slot);
                if (Pressed(keyboard, keys.dodgeLeft)) Dodge(slot, MotionCode.DodgeLeft);
                if (Pressed(keyboard, keys.dodgeRight)) Dodge(slot, MotionCode.DodgeRight);
            }
        }
        private static bool Pressed(Keyboard keyboard, Key key) => key != Key.None && keyboard[key].wasPressedThisFrame;

        /// <summary>A rower leaned left or right (dev dodge key), whether or not a dodge was asked for. Slot is 1-4.</summary>
        public event Action<int, MotionCode> DodgeKeyPressed;
        /// <summary>Answers a pending dodge request in that direction, if any, and reports the lean either way.</summary>
        public int Dodge(int playerSlot, MotionCode direction)
        {
            int completed = Input.DetectGesture(playerSlot, direction);
            DodgeKeyPressed?.Invoke(playerSlot, direction);
            return completed;
        }
    }
}
