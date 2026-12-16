using UnityEngine;

namespace Noddsay.Christmas
{
    /// <summary>
    /// A fixed obstacle standing on the ice (a decorated tree). <see cref="ChristmasBoatMotor"/> bounces sleds off any
    /// collider under an object carrying this marker; scenery colliders without it are ignored.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChristmasObstacle : MonoBehaviour
    {
    }
}
