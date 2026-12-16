using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// Presentation of the race item effects (asset: Settings/ItemEffects). Balance values (durations, speeds, stun seconds,
    /// defence motions) live in <see cref="Noddsay.Core.GameRules"/>; this asset only tunes how the effects look.
    /// </summary>
    [CreateAssetMenu(menuName = "noddsay/Item Effect Style")]
    public sealed class ItemEffectStyle : ScriptableObject
    {
        [Header("Wings: visual hover of the raft model (metres, seconds)")]
        [Tooltip("How far the raft model, rowers and oars rise above the physical hull.")]
        [Min(0f)] public float liftHeight = .6f;
        [Min(.05f)] public float riseSeconds = .7f;
        [Min(.05f)] public float fallSeconds = .6f;
        [Tooltip("Gentle up-and-down while hovering.")]
        [Min(0f)] public float bobAmplitude = .08f;
        [Min(0f)] public float bobHertz = 1.1f;
        [Header("Wings: model shown on the raft while it flies")]
        public Mesh wingMesh;
        public Material wingMaterial;
        [Tooltip("Local offset of the wing model from the hull origin (before the lift is added).")]
        public Vector3 wingOffset = new Vector3(0f, .55f, -.1f);
        [Min(.01f)] public float wingScale = 1.5f;
        [Tooltip("Rocking of the wing model about the hull axis, in degrees.")]
        [Range(0f, 60f)] public float flapDegrees = 12f;
        [Min(0f)] public float flapHertz = 1.6f;

        [Header("Stun daze: stars, birds and a ring over each stunned rower")]
        public Material dazeMaterial;
        public Color starColor = new Color(1f, .84f, .2f);
        public Color birdColor = new Color(.55f, .82f, 1f);
        public Color ringColor = new Color(1f, 1f, 1f, 1f);
        [Tooltip("Clearance of the orbit centre above the top of the seated figure (measured from its posed mesh).")]
        [Min(0f)] public float dazeHeight = .2f;
        [Min(.05f)] public float orbitRadius = .38f;
        [Min(0f)] public float orbitDegreesPerSecond = 220f;
        [Min(.01f)] public float starSize = .22f;
        [Min(.01f)] public float birdSize = .17f;
        [Min(.005f)] public float ringThickness = .025f;
        [Range(1, 6)] public int starCount = 3;
        [Range(0, 4)] public int birdCount = 2;
        [Tooltip("Scale in/out time when a stun starts or ends; the state itself comes from the boat.")]
        [Min(.02f)] public float dazeFadeSeconds = .15f;
    }
}
