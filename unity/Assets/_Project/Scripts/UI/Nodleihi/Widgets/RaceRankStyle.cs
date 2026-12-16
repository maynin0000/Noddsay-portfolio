using TMPro;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Shared rank typography and colour settings. The material is a dedicated TMP preset.</summary>
    [CreateAssetMenu(menuName = "noddsay/UI/Race Rank Style")]
    public sealed class RaceRankStyle : ScriptableObject
    {
        public TMP_FontAsset font;
        public Material material;
        [Min(1f)] public float numberSize = 104f;
        [Range(.1f, 1f)] public float secondPlaceNumberScale = .9f;
        [Range(.1f, 1f)] public float suffixScale = .44f;
        [Tooltip("Additional gap before the suffix, in number-font em units. Negative values bring it closer.")]
        [Range(-.25f, .25f)] public float suffixSpacingEm = -.04f;
        [Min(0f)] public float bottomInset = 3f;
        public Color bottomColour = new Color(1f, .46f, .025f);
        public Color topColour = new Color(1f, .96f, .24f);
        [Header("First place shimmer")]
        public Gradient iridescence = new Gradient();
        [Range(0f, 1f)] public float iridescenceStrength = .7f;
        [Range(.01f, 1f)] public float shimmerWidth = .46f;
        [Min(0f)] public float cyclesPerSecond = .32f;
        [Range(-1f, 1f)] public float diagonal = .22f;
        [Header("First place outer sparkles")]
        public bool sparklesEnabled = true;
        [Range(0, 8)] public int sparkleCount = 2;
        [Min(0f)] public float sparkleSize = 10f;
        [Range(0f, 1f)] public float sparkleIntensity = .65f;
        public Color sparkleColour = new Color(1f, .98f, .75f, 1f);
        [Min(.01f)] public float sparklePeriod = 2.8f;
        [Range(.01f, 1f)] public float sparkleDuty = .3f;
        [Min(0f)] public float sparkleEdgeOffset = 2f;
        [Range(0f, 360f)] public float sparkleAngleDegrees = 45f;
        [Range(.01f, .5f)] public float sparkleCoreRatio = .16f;
    }
}
