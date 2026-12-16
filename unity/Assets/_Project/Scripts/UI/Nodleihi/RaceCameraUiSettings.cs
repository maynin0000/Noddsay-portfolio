using UnityEngine;

namespace Noddsay.Nodleihi
{
    /// <summary>Canvas-reference poses, kept separate from the world-space camera choreography.</summary>
    [CreateAssetMenu(fileName = "RaceCameraUi", menuName = "noddsay/UI/Race Camera Dock")]
    public sealed class RaceCameraUiSettings : ScriptableObject
    {
        [Header("Aspect-preserving preview")]
        public Vector2 recognitionBounds = new Vector2(960, 400);
        public Vector2 recognitionCenter = new Vector2(.5f, .54f);
        public Vector2 dockedBounds = new Vector2(195, 237);
        public Vector2 dockedInset = new Vector2(20, 20);
        [Min(.1f)] public float fallbackAspect = 16f / 9;
        [Min(0)] public float completedPreviewHold = .8f;
        // Retained for existing scene/intro bindings; preview geometry is now driven by the bounds above.
        [HideInInspector]
        public Vector2 overviewPosition = new Vector2(55, -475);
        public Vector2 overviewSize = new Vector2(1170, 190);
        public Vector2 recognitionOrigin = new Vector2(75, -490);
        public Vector2 recognitionStride = new Vector2(570, 0);
        public Vector3 recognitionScale = new Vector3(560f / 480, 155f / 250, 1);
        public Vector2[] dockedPositions = { new Vector2(20, -550), new Vector2(995, -550) };
        public Vector3 dockedScale = new Vector3(265f / 480, 150f / 250, 1);
        public Vector2 badgeOrigin = new Vector2(90, -440);
        public Vector2 badgeStride = new Vector2(280, 0);
        public Vector3 badgeScale = new Vector3(250f / 235, .72f, 1);
        public Vector2 dockedBadgeOffset = new Vector2(0, 40);
        public Vector2 dockedBadgeStride = new Vector2(134, 0);
        public Vector3 dockedBadgeScale = new Vector3(130f / 235, .64f, 1);
        public Vector2 practicePosition = new Vector2(365, -660);
        public Vector2 retryPosition = new Vector2(655, -555);
        public Vector2 backPosition = new Vector2(25, -665);
        public Vector2 dockedBackPosition = new Vector2(545, -640);
        [Header("Countdown")]
        public Vector2 countdownPosition = new Vector2(510, -200);
        public Vector2 countdownSize = new Vector2(260, 180);
        [Min(1)] public float countdownFontSize = 140;
        public Color countdownColor = new Color(1, .78f, .12f, 1);
        public Color countdownOutlineColor = new Color(.06f, .17f, .28f, 1);
        [Range(0, 1)] public float countdownOutlineWidth = .22f;
    }
}
