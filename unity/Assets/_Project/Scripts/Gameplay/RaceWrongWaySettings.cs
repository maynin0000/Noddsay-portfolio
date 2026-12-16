using UnityEngine;

namespace Noddsay.Gameplay
{
    [CreateAssetMenu(menuName = "Noddsay/Gameplay/Wrong Way Settings")]
    public sealed class RaceWrongWaySettings : ScriptableObject
    {
        [Min(0)] public float minimumReverseSpeed = .25f;
        [Range(0, 1)] public float minimumAlignment = .45f;
        [Min(0)] public float activationSeconds = .65f;
        [Min(0)] public float recoverySeconds = .25f;
        [Min(0)] public float strokeMemorySeconds = 2.5f;
        [Header("Shared HUD")]
        [Min(0)] public float worldHeight = 3f;
        public Vector2 signSize = new Vector2(86, 86);
        [Min(0)] public float bobPixels = 9f;
        [Min(0)] public float bobCyclesPerSecond = .8f;
        [Min(.01f)] public float fadeSeconds = .16f;
        public Color red = new Color(.94f, .13f, .12f, 1);
        public Color border = Color.white;
    }
}
