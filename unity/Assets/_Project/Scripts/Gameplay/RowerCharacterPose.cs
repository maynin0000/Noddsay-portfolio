using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>Character-specific seated proportions, stored with the selectable character prefab.</summary>
    [DisallowMultipleComponent]
    public sealed class RowerCharacterPose : MonoBehaviour
    {
        [SerializeField] private bool straightLegs = true;
        [SerializeField, Range(.6f,1.2f)] private float headScale = 1f;
        [SerializeField] private Vector2 legDownAngles;

        public bool StraightLegs => straightLegs;
        public float HeadScale => headScale;
        public Vector2 LegDownAngles => legDownAngles;

        public void Configure(bool straight, float head, Vector2 legs)
        {
            straightLegs = straight;
            headScale = Mathf.Clamp(head,.6f,1.2f);
            legDownAngles = legs;
        }
    }
}
