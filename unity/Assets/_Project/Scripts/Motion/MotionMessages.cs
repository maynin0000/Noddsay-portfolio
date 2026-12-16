using System;

namespace Noddsay.Motion
{
    // Shared v0.1 contract: docs/api/motion-signal-contract.md.
    public enum Team { A, B }
    public enum TrackingState { Tracked, Lost, OutOfArea }
    public enum RowState { None, Forward, Backward }
    public enum RoundState { Ready, Start, End }
    public enum MotionCode { EscapeX, CrocClap, DodgeLeft, DodgeRight, Bow, CircleO, Eagle, Peek, Hula, Surprise, Patmat, Fusion, Tada }
    [Serializable] public sealed class TrackingEvent
    {
        public int playerSlot;
        public TrackingState state;
        public float confidence01;
        public long capturedAtMs;
    }
    [Serializable] public sealed class RowStateEvent
    {
        public int playerSlot;
        public RowState state;
        public long capturedAtMs;
        public long sequence;
    }
    [Serializable] public sealed class GestureEvent
    {
        public int requestId;
        public MotionCode motionCode;
        public int playerSlot;
        public Team team;
        public float confidence01;
        public long capturedAtMs;
        public long sequence;
    }
    [Serializable] public sealed class MotionRequest
    {
        public int requestId;
        public MotionCode[] motionCodes;
        public int playerSlot;
        public Team team;
        public int windowMs;
    }
    public readonly struct MotionStatus
    {
        public readonly float fps;
        public readonly int people;
        public readonly float msPerFrame;
        public MotionStatus(float fps, int people, float msPerFrame) { this.fps = fps; this.people = people; this.msPerFrame = msPerFrame; }
    }
}
