using UnityEngine;

namespace Noddsay.EnvironmentSandbox
{
    /// <summary>
    /// Gives the small project-owned cave butterflies a quiet orbit and an asymmetric wing beat.
    /// The component owns no mesh or material, so a licensed replacement model can retain the
    /// same placement and simply map its two wing transforms to this animator.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CaveButterflyFlutter : MonoBehaviour
    {
        [SerializeField] private Vector3 anchor;
        [SerializeField, Min(0.05f)] private float orbitRadius = 0.75f;
        [SerializeField, Min(0.05f)] private float orbitSpeed = 1f;
        [SerializeField] private float phase;
        [SerializeField] private Transform leftWing;
        [SerializeField] private Transform rightWing;

        public void Configure(Vector3 anchorPosition, float radius, float speed, float startPhase, Transform left, Transform right)
        {
            anchor = anchorPosition;
            orbitRadius = Mathf.Max(0.05f, radius);
            orbitSpeed = Mathf.Max(0.05f, speed);
            phase = startPhase;
            leftWing = left;
            rightWing = right;
            PoseWings(startPhase);
        }

        private void Update()
        {
            if (!Application.isPlaying || leftWing == null || rightWing == null) return;

            float time = Time.time * orbitSpeed + phase;
            float bobTime = time * 1.7f;
            Vector3 offset = new Vector3(Mathf.Cos(time) * orbitRadius, Mathf.Sin(bobTime) * 0.24f, Mathf.Sin(time) * orbitRadius * 0.62f);
            Vector3 velocity = new Vector3(-Mathf.Sin(time) * orbitRadius, Mathf.Cos(bobTime) * 0.41f, Mathf.Cos(time) * orbitRadius * 0.62f);
            transform.position = anchor + offset;
            Vector3 facing = new Vector3(velocity.x, 0f, velocity.z);
            if (facing.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(facing.normalized) * Quaternion.Euler(8f * Mathf.Sin(time * .7f), 0, 7f * Mathf.Sin(time));

            PoseWings(Time.time * 18f + phase);
        }

        private void PoseWings(float time)
        {
            if (leftWing == null || rightWing == null) return;
            float flutter = Mathf.Lerp(-12f, 64f, (Mathf.Sin(time) + 1f) * 0.5f);
            leftWing.localRotation = Quaternion.AngleAxis(-flutter, Vector3.forward);
            rightWing.localRotation = Quaternion.AngleAxis(flutter, Vector3.forward);
        }
    }
}
