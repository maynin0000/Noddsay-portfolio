using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// A reusable, centred row of river boost tiles. Lane directions follow <see cref="LanePattern"/> (left to right, Y forward /
    /// R reverse) when it is set; an empty pattern keeps the original alternating layout that starts from <see cref="StartsWithRed"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RiverBoostRow : MonoBehaviour
    {
        [SerializeField] private RiverBoostSettings settings;
        [SerializeField] private bool startsWithRed;
        [SerializeField, Tooltip("Lane directions left to right: Y = yellow forward (downstream), R = red reverse (upstream). One letter per lane; empty = alternate from Starts With Red. Arranging and normalising keep this pattern.")]
        private string lanePattern = "";

        public bool StartsWithRed => startsWithRed;
        public RiverBoostSettings Settings => settings;
        public float TileSize => settings != null ? settings.tileSize : 0f;
        public float Gap => settings != null ? settings.gap : 0f;
        public float SurfaceClearance => settings != null ? settings.surfaceClearance : 0f;
        public RiverBoostPad[] Lanes => GetComponentsInChildren<RiverBoostPad>(true);
        /// <summary>The authored pattern (may be empty: alternating).</summary>
        public string LanePattern => lanePattern ?? "";
        public string Pattern
        {
            get
            {
                var pattern = new char[Lanes.Length];
                for (int i = 0; i < pattern.Length; i++) pattern[i] = IsReverseLane(i) ? 'R' : 'Y';
                return new string(pattern);
            }
        }

        /// <summary>Whether lane <paramref name="index"/> pushes upstream: the authored letter, else the alternating rule.</summary>
        public bool IsReverseLane(int index) => index >= 0 && index < LanePattern.Length ? LanePattern[index] == 'R' : (index % 2 == 0) == startsWithRed;

        public void Configure(bool firstRed, RiverBoostSettings profile) { startsWithRed = firstRed; settings = profile; }

        /// <summary>Sets the explicit lane directions ("YRY", ...); null or empty returns to the alternating layout.</summary>
        public void SetLanePattern(string pattern)
        {
            pattern = pattern ?? "";
            foreach (char lane in pattern)
                if (lane != 'Y' && lane != 'R') throw new System.ArgumentException("Lane pattern letters must be Y or R: " + pattern, nameof(pattern));
            lanePattern = pattern;
            if (pattern.Length > 0) startsWithRed = pattern[0] == 'R';
        }

        public static string LaneName(int index, bool red) => $"Lane_{index + 1:00}_{(red ? "Red_Reverse" : "Yellow_Forward")}";

        /// <summary>The pivot is the middle of the whole row, including rows with an even tile count.</summary>
        public void Arrange()
        {
            var lanes = Lanes;
            if (settings == null) return;
            float middle = (lanes.Length - 1) * .5f;
            for (int i = 0; i < lanes.Length; i++)
            {
                bool red = IsReverseLane(i);
                var lane = lanes[i];
                lane.Configure(settings);
                lane.name = LaneName(i, red);
                lane.FlowDirection = red ? RiverBoostPad.Direction.Upstream : RiverBoostPad.Direction.Downstream;
                lane.transform.SetLocalPositionAndRotation(Vector3.right * ((i - middle) * (TileSize + Gap)), Quaternion.identity);
                lane.transform.localScale = Vector3.one;
            }
        }
    }
}
