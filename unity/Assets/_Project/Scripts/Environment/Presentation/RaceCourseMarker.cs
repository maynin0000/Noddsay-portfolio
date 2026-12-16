using TMPro;
using UnityEngine;

namespace Noddsay.EnvironmentPresentation
{
    /// <summary>Authored course scenery. RaceSession/boat route tracking remain the sole race authority.</summary>
    [DisallowMultipleComponent]
    public sealed class RaceCourseMarker : MonoBehaviour
    {
        public enum MarkerKind { Start, Finish }
        public MarkerKind kind;
        [Min(0)] public float routeDistance;
        [Min(0)] public float signRouteDistance, completionDistance;
        public Transform sign;
        [Min(1)] public float riverHalfWidth;
        public MeshRenderer waterLine;
        public TMP_Text frontLabel, backLabel;
        [Tooltip("Existing finish checkpoint scenery replaced by this marker. The checkpoint logic stays active.")]
        public Renderer[] replacedVisuals;
    }
}
