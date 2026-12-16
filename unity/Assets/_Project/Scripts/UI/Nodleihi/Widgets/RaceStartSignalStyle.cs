using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Presentation only. The match flow continues to own countdown duration and race start.</summary>
    [CreateAssetMenu(menuName = "noddsay/UI/Race Start Signal Style")]
    public sealed class RaceStartSignalStyle : ScriptableObject
    {
        [Header("Layout (reference canvas units)")]
        public Vector2 position = new Vector2(0, 65);
        public Vector2 housingSize = new Vector2(420, 150);

        [Header("Motion (unscaled seconds)")]
        [Min(.01f)] public float enterSeconds = .22f;
        [Min(.01f)] public float exitSeconds = .18f;
        [Min(.01f)] public float startPopSeconds = .18f;
        [Min(0)] public float startHoldSeconds = .65f;
        [Min(.01f)] public float startFadeSeconds = .3f;
        [Min(0)] public float exitRise = 50;

        [Header("Start text")]
        public string startText = "START!";
        [Min(1)] public float startFontSize = 108;
        public Color startColor = new Color(1f, .95f, .77f);
        public Color startBottomColor = new Color(1f, .68f, .08f);
        public Color outlineColor = new Color(.025f, .10f, .18f);
        [Range(0, 1)] public float outlineWidth = .18f;

        [Header("Housing")]
        public Color shadow = new Color(.015f, .035f, .07f, .65f);
        public Color woodDark = new Color(.30f, .12f, .045f);
        public Color wood = new Color(.66f, .29f, .075f);
        public Color gold = new Color(1f, .67f, .16f);
        public Color goldHighlight = new Color(1f, .91f, .57f);
        public Color faceTop = new Color(.075f, .17f, .25f);
        public Color faceBottom = new Color(.025f, .065f, .12f);
        public Color rim = new Color(.36f, .23f, .12f);

        [Header("Lamps")]
        public Color unlit = new Color(.20f, .055f, .055f);
        public Color lit = new Color(1f, .11f, .055f);
        public Color lampCore = new Color(1f, .59f, .22f);
        public Color lampRing = new Color(1f, .84f, .40f);
        [Range(0, 1)] public float glowOpacity = .36f;
        [Min(0)] public float glowSpread = 17;
        [Min(0)] public float pulseCyclesPerSecond = .8f;
    }
}
