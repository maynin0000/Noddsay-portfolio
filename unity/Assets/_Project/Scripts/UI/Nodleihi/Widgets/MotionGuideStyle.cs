using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    [CreateAssetMenu(menuName = "Noddsay/UI/Motion Guide Style")]
    public sealed class MotionGuideStyle : ScriptableObject
    {
        [Header("Presentation")]
        [Range(0, 1)] public float opacity = 1f;
        [Range(0, 1)] public float figureOpacity = .8f;
        [Min(.01f)] public float fadeSeconds = .18f;
        [Min(.1f)] public float animationSpeed = 1.2f;
        [Range(0, 1)] public float spriteOpacity = 1f;
        public Color leftPlayer = new Color(.28f, .72f, 1f);
        public Color rightPlayer = new Color(1f, .64f, .29f);
        public Color text = new Color(1f, .97f, .86f);
        public Color textOutline = new Color(.025f, .07f, .13f, 1);
        [Range(0, .5f)] public float textOutlineWidth = .2f;
        public Color completed = new Color(.42f, 1f, .75f);
        public Color shadow = new Color(.015f, .07f, .13f, .32f);
        [Header("Defence (paired) motion animation")]
        [Tooltip("Colour of the two-person animation (lightning defence motions). Drawn opaque.")]
        public Color pairSpriteTint = new Color(1f, .41f, .71f, 1f); // hot pink #FF69B4
        [Tooltip("Recolours the baked white/grey frames with the tint and removes their baked translucency. Empty keeps the plain multiply.")]
        public Material pairSpriteMaterial;
        [Tooltip("Heading of a defence (paired) prompt instead of the motion name. Empty shows the motion name.")]
        public string pairHeadingText = "아래 동작을 따라해 방어!";
        [Tooltip("Defence heading: neon colour, glowing material and a sparkle pulse so it reads at a glance.")]
        public Color pairHeadingColor = Color.white;
        public Color pairHeadingSparkle = new Color(1f, .86f, .98f, 1f);
        [Tooltip("Text material of the defence motion name (neon underlay glow). Empty keeps the shared guide text material.")]
        public Material pairHeadingMaterial;
        [Tooltip("Text material of the 3P/4P lines during a defence prompt (thicker outline and drop shadow). Empty keeps the shared one.")]
        public Material pairLabelMaterial;
        [Min(0)] public float pairHeadingPulsePerSecond = 1.6f;
        [Range(0, .3f)] public float pairHeadingPulseScale = .08f;
        [Tooltip("Size of the defence motion name relative to the shared heading.")]
        [Range(1, 2)] public float pairHeadingSizeScale = 1.2f;
        [Tooltip("How far the figure colour flashes toward the sparkle colour on each beat (same beat as the name).")]
        [Range(0, 1)] public float pairFigureSparkle = .55f;
        [Range(0, .2f)] public float pairFigurePulseScale = .05f;
        [Tooltip("3P/4P lines during a defence prompt: size relative to the shared lines and colour.")]
        [Range(1, 2)] public float pairLabelSizeScale = 1.35f;
        public Color pairLabelColor = Color.white;
        [Header("Copy")]
        public string prompt = "따라 해주세요";
        public string complete = "동작 완료";
        public string trackingLost = "화면 안으로 들어와 주세요";
        public string partnerHint = "짝 동작";
        [Header("Prefab layout (1280 × 720 reference)")]
        public Vector2 panelSize = new Vector2(390, 304);
        [Range(0, 1)] public float centerHeight = .60f;
    }
}
