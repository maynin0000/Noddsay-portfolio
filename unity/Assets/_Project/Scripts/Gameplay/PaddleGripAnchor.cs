using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>A hand target on the visible shaft, following any authored paddle offset.</summary>
    [DisallowMultipleComponent]
    public sealed class PaddleGripAnchor : MonoBehaviour
    {
        [SerializeField] private Vector3 localCenter = new Vector3(0f, 0f, 1.85f);
        public Vector3 Center => transform.TransformPoint(localCenter);
        public Vector3 ShaftDirection => transform.forward;
    }
}
