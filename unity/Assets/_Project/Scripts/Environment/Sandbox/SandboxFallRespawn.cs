using UnityEngine;

namespace Noddsay.EnvironmentSandbox
{
    /// <summary>
    /// Teleports a future dynamic boat body from a fall trigger to a configured course anchor.
    /// The environment owns the trigger and anchor; this component does not create a player.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class SandboxFallRespawn : MonoBehaviour
    {
        [SerializeField, Tooltip("Safe return position and heading for a Rigidbody that falls off the open reach.")]
        private Transform respawnPoint;

        [SerializeField, Min(0f), Tooltip("Suppress duplicate entries from colliders attached to the same body.")]
        private float retriggerCooldownSeconds = 0.35f;

        private Rigidbody lastRespawnedBody;
        private float nextAllowedRespawnTime;

        /// <summary>The safe position and rotation used for the next fall recovery.</summary>
        public Transform RespawnPoint
        {
            get => respawnPoint;
            set => respawnPoint = value;
        }

        private void Reset()
        {
            // Configure only the required box; do not replace or resize existing colliders.
            GetComponent<BoxCollider>().isTrigger = true;
        }

        private void OnValidate()
        {
            retriggerCooldownSeconds = Mathf.Max(0f, retriggerCooldownSeconds);
            BoxCollider trigger = GetComponent<BoxCollider>();
            if (trigger != null && !trigger.isTrigger)
                Debug.LogWarning("SandboxFallRespawn requires its BoxCollider to have Is Trigger enabled.", this);
        }

        private void OnTriggerEnter(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            if (body != null && !body.isKinematic) TryRespawn(body);
        }

        /// <summary>
        /// Moves a dynamic body to the anchor and clears its fall momentum.
        /// Returns false for an absent anchor/body, a kinematic body or a duplicate entry.
        /// </summary>
        public bool TryRespawn(Rigidbody body)
        {
            if (body == null || body.isKinematic) return false;
            float now = Time.unscaledTime;
            if (body == lastRespawnedBody && now < nextAllowedRespawnTime) return false;
            // The rowing boat knows its last checkpoint; the anchor only serves other bodies.
            if (body.TryGetComponent(out Noddsay.Gameplay.KeyboardRowingBoat boat))
            {
                boat.RecoverToCourse();
                lastRespawnedBody = body;
                nextAllowedRespawnTime = now + retriggerCooldownSeconds;
                return true;
            }
            if (respawnPoint == null) return false;

            body.position = respawnPoint.position;
            body.rotation = respawnPoint.rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.WakeUp();
            lastRespawnedBody = body;
            nextAllowedRespawnTime = now + retriggerCooldownSeconds;
            return true;
        }

        private void OnDrawGizmosSelected()
        {
            BoxCollider trigger = GetComponent<BoxCollider>();
            if (trigger == null) return;

            Matrix4x4 previousMatrix = Gizmos.matrix;
            Color previousColor = Gizmos.color;
            Gizmos.matrix = trigger.transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.2f, 0.16f, 0.08f);
            Gizmos.DrawCube(trigger.center, trigger.size);
            Gizmos.color = new Color(1f, 0.2f, 0.16f, 0.9f);
            Gizmos.DrawWireCube(trigger.center, trigger.size);
            Gizmos.matrix = Matrix4x4.identity;
            if (respawnPoint != null)
            {
                Gizmos.DrawLine(trigger.transform.TransformPoint(trigger.center), respawnPoint.position);
                Gizmos.DrawWireSphere(respawnPoint.position, 0.65f);
                Gizmos.DrawLine(respawnPoint.position, respawnPoint.position + respawnPoint.forward * 2f);
            }
            Gizmos.matrix = previousMatrix;
            Gizmos.color = previousColor;
        }
    }
}
