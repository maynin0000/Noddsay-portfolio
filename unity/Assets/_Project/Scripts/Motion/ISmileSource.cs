using System;

namespace Noddsay.Motion
{
    /// <summary>Optional AI extension. Emit on Unity's main thread; player slots are 1–4.</summary>
    public interface ISmileSource
    {
        event Action<SmileEvent> SmileDetected;
    }

    public readonly struct SmileEvent
    {
        public readonly int PlayerSlot;
        public readonly float Confidence;
        public SmileEvent(int playerSlot, float confidence) { PlayerSlot = playerSlot; Confidence = confidence; }
    }
}
