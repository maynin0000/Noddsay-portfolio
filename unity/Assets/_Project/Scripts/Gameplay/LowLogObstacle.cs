using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// A fallen log across the river at head height. Its trigger spans the water above the
    /// clearance height, so the hull passes underneath while the rowers' head volume touches
    /// it unless they duck. The canoe decides the penalty.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
    public sealed class LowLogObstacle : MonoBehaviour
    {
        /// <summary>Enabled logs sorted by travelled distance, for HUD prompts and test steering.</summary>
        public static readonly List<LowLogObstacle> Instances = new List<LowLogObstacle>();

        [SerializeField, Min(0f), Tooltip("Travelled distance along the course in metres.")]
        private float routeDistance;
        [SerializeField, Min(0f), Tooltip("Height above the water that a rower must stay below.")]
        private float clearanceHeight = 1.15f;

        public float RouteDistance => routeDistance;
        public float ClearanceHeight => clearanceHeight;

        public void Configure(float distance, float clearance)
        {
            routeDistance = Mathf.Max(0f, distance);
            clearanceHeight = Mathf.Max(0f, clearance);
        }

        /// <summary>The nearest log between 3 m behind and lookAhead metres in front of a travelled distance.</summary>
        public static LowLogObstacle NextAfter(float distance, float lookAhead)
        {
            LowLogObstacle best = null;
            foreach (LowLogObstacle log in Instances)
            {
                float ahead = log.routeDistance - distance;
                if (ahead < -3f || ahead > lookAhead) continue;
                if (best == null || log.routeDistance < best.routeDistance) best = log;
            }
            return best;
        }

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnEnable()
        {
            if (!Instances.Contains(this)) Instances.Add(this);
            Instances.Sort((a, b) => a.routeDistance.CompareTo(b.routeDistance));
        }

        private void OnDisable() => Instances.Remove(this);

        private void OnTriggerEnter(Collider other) => Evaluate(other);
        private void OnTriggerStay(Collider other) => Evaluate(other);

        private void Evaluate(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            if (body != null && body.TryGetComponent(out KeyboardRowingBoat boat))
            {
                if(!boat.IsDucking) GameplayLogRecorder.Touch(boat,transform,"OBSTACLE");
                boat.StrikeLowObstacle(this);
            }
        }
    }
}
