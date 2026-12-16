using System;

namespace Noddsay.Gameplay
{
    /// <summary>Pairs accepted forward strokes once; missed or invalid pairs preserve earned charge.</summary>
    public sealed class RowingCombo
    {
        private readonly float window;
        private int pendingSide = -1;
        private float pendingAt;

        public int Capacity { get; }
        public int Count { get; private set; }

        public RowingCombo(int capacity, float pairingWindow)
        {
            Capacity = Math.Max(1, capacity);
            window = Math.Max(.01f, pairingWindow);
        }

        public void Reset()
        {
            Count = 0;
            ClearPending();
        }

        public void ClearPending() => pendingSide = -1;

        public void Tick(float now)
        {
            if (pendingSide >= 0 && now - pendingAt > window) ClearPending();
        }

        public bool Accept(int side, bool forward, float now)
        {
            if (side < 0 || side > 1) return false;
            Tick(now);
            if (!forward)
            {
                ClearPending();
                return false;
            }
            if (pendingSide >= 0 && pendingSide != side)
            {
                Count = Math.Min(Capacity, Count + 1);
                ClearPending();
                return Count == Capacity;
            }

            // Repeated strokes replace this rower's pending stroke, without spending earned charge.
            pendingSide = side;
            pendingAt = now;
            return false;
        }
    }
}
