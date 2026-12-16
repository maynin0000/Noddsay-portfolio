using UnityEngine;

namespace Noddsay.EnvironmentPresentation
{
    [CreateAssetMenu(menuName = "noddsay/Environment/Race Course Markers")]
    public sealed class RaceCourseMarkerStyle : ScriptableObject
    {
        [Header("Placement (metres)")]
        [Min(0)] public float launchForwardOffset = 2.5f;
        [Min(1)] public float startBoardWidth = 4.2f;
        [Min(0),Tooltip("The visual FINISH ribbon precedes the authoritative finish plane by this many metres.")]
        public float finishRunInDistance = 3.5f;
        [Min(.03f)] public float waterClearance = .16f;
        [Min(.1f)] public float lineDepth = 2.6f;
        [Min(1)] public int checkerColumns = 20;
        [Min(1)] public int checkerRows = 2;
        [Min(0)] public float bankInset = .9f;
        [Min(3)] public float boardHeight = 4.6f;
        [Min(1)] public float boardWidth = 10.5f;
        [Min(1)] public float boardSize = 1.6f;
        [Header("Jungle HUD palette")]
        public Color cream = new Color(1,.95f,.82f);
        public Color navy = new Color(.035f,.13f,.22f);
        public Color turquoise = new Color(.025f,.68f,.74f);
        public Color gold = new Color(1,.66f,.08f);
        public Color wood = new Color(.54f,.27f,.10f);
        public Color woodLight = new Color(.78f,.43f,.16f);
        public Color rope = new Color(.95f,.77f,.44f);
    }
}
