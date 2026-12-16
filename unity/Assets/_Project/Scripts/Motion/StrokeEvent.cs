using System;

namespace Noddsay.Motion
{
    public enum OarSide { Left, Right }
    public enum StrokeDirection { Forward, Backward }

    // Local IMotionSource -> game event for four player slots (motion contract v0.1).
    // Camera frames and raw photos are not part of a motion event.
    [Serializable]
    public sealed class StrokeEvent
    {
        public int schemaVersion = 1;
        public int playerSlot;
        public StrokeDirection direction;
        // Calibrated motion intensity [0, 1], not measured physical force.
        public float intensity01;
        public float confidence01;
        // Camera frame capture time: Time.realtimeSinceStartupAsDouble * 1000 (not arrival time).
        public long capturedAtMs;
        public long sequence;
    }
}
