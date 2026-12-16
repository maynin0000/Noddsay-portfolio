namespace Noddsay.Gameplay
{
    /// <summary>The collectible item order shared by random selection and the roulette.</summary>
    public static class RaceItems
    {
        public const int MaximumHeld = 3;
        private static readonly RaceItemType[] Collectible =
            { RaceItemType.Wings, RaceItemType.Siren, RaceItemType.LightningArrow };

        /// <summary>
        /// Mystery-box weights in <see cref="Collectible"/> order: wings 2 · siren 2 · lightning arrow 6, i.e. 20% · 20% · 60%
        /// (team decision 2026-11-06, S15P31A206-224; equal thirds before).
        /// </summary>
        private static readonly int[] Weights = { 2, 2, 6 };

        public static int Count => Collectible.Length;
        public static RaceItemType At(int index) => Collectible[(index % Count + Count) % Count];

        /// <summary>Share of mystery boxes that award this item (0..1).</summary>
        public static float Chance(RaceItemType item)
        {
            int total = 0, weight = 0;
            for (int i = 0; i < Count; i++) { total += Weights[i]; if (Collectible[i] == item) weight = Weights[i]; }
            return total > 0 ? weight / (float)total : 0f;
        }

        /// <summary>Weighted mystery-box pick; <paramref name="roll"/> is uniform in [0, 1] (UnityEngine.Random.value).</summary>
        public static RaceItemType Pick(float roll)
        {
            int total = 0;
            foreach (int w in Weights) total += w;
            float x = UnityEngine.Mathf.Clamp01(roll) * total;
            for (int i = 0; i < Count; i++)
            {
                if (x < Weights[i]) return Collectible[i];
                x -= Weights[i];
            }
            return Collectible[Count - 1];
        }

        public static RaceItemType Offset(RaceItemType item, int offset)
        {
            for (int i = 0; i < Count; i++)
                if (Collectible[i] == item) return At(i + offset);
            return RaceItemType.None;
        }
    }
}
