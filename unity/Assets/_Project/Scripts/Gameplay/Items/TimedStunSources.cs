namespace Noddsay.Gameplay
{
    /// <summary>
    /// Independent timed stun sources (siren, lightning arrow …) of one boat, free of UnityEngine so tests/MotionSignal
    /// can check the merge rules: a new stun only ever extends a source (a short hit never cuts a longer one short),
    /// clearing one source leaves every other source untouched, and the boat is stunned while any source is still running.
    /// </summary>
    public sealed class TimedStunSources
    {
        private readonly float[] until;

        public TimedStunSources(int sourceCount)
        {
            until = new float[sourceCount < 1 ? 1 : sourceCount];
            ClearAll();
        }

        public int Count => until.Length;

        /// <summary>Extends a source to <paramref name="untilTime"/> when that is later than its current end. Returns false for invalid input.</summary>
        public bool Apply(int source, float untilTime)
        {
            if (!Valid(source) || float.IsNaN(untilTime)) return false;
            if (untilTime <= until[source]) return false;
            until[source] = untilTime;
            return true;
        }

        public void Clear(int source)
        {
            if (Valid(source)) until[source] = float.NegativeInfinity;
        }

        public void ClearAll()
        {
            for (int i = 0; i < until.Length; i++) until[i] = float.NegativeInfinity;
        }

        public bool IsActive(int source, float now) => Valid(source) && now < until[source];

        /// <summary>Seconds until the last running source ends; 0 when none is running.</summary>
        public float Remaining(float now)
        {
            float remaining = 0f;
            for (int i = 0; i < until.Length; i++)
            {
                float left = until[i] - now;
                if (left > remaining) remaining = left;
            }
            return remaining;
        }

        public float RemainingOf(int source, float now)
        {
            if (!Valid(source)) return 0f;
            float left = until[source] - now;
            return left > 0f ? left : 0f;
        }

        private bool Valid(int source) => source >= 0 && source < until.Length;
    }
}
