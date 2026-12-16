using UnityEngine;
using UnityEngine.InputSystem;

namespace Noddsay.EnvironmentSandbox
{
    /// <summary>
    /// Environment-only ninety-second camera tour. Space pauses/resumes and R restarts.
    /// This is a visual timing reference, not a boat controller or gameplay timer.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class TropicalRiverPreview : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float durationSeconds = 90f;
        [SerializeField] private bool automaticPreview = true;
        [SerializeField, Range(2.5f, 6f)] private float cameraHeight = 3.4f;
        [SerializeField, Min(0f)] private float trailingDistance = 10f;
        [SerializeField, Min(1f)] private float lookAheadDistance = 18f;
        [SerializeField] private bool drawCourseGizmos = true;

        private float elapsedSeconds;
        private bool isRunning;

        /// <summary>Centreline length in metres; duration determines the preview travel speed.</summary>
        public float ApproximateLength => TropicalRiverCourse.ApproximateLength;
        public float DurationSeconds { get => durationSeconds; set => durationSeconds = Mathf.Max(1f, value); }
        public bool IsRunning => isRunning;
        public float NormalizedTime => Mathf.Clamp01(elapsedSeconds / Mathf.Max(1f, durationSeconds));

        private void Start()
        {
            elapsedSeconds = 0f;
            isRunning = automaticPreview;
            SampleCamera(0f);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.rKey.wasPressedThisFrame) Restart();
                if (keyboard.spaceKey.wasPressedThisFrame)
                {
                    if (!isRunning && elapsedSeconds >= durationSeconds) Restart();
                    else isRunning = !isRunning;
                }
            }

            if (!isRunning) return;
            elapsedSeconds = Mathf.Min(elapsedSeconds + Time.deltaTime, durationSeconds);
            SampleCamera(NormalizedTime);
            if (elapsedSeconds >= durationSeconds) isRunning = false;
        }

        /// <summary>
        /// Positions and aims this camera at a clamped fraction of the course.
        /// Safe to call from the Editor generator without entering Play mode.
        /// </summary>
        public void SampleCamera(float normalizedTime)
        {
            float distance = Mathf.Clamp01(normalizedTime) * ApproximateLength;
            Vector3 position = TropicalRiverCourse.CenterAtDistance(distance - trailingDistance)
                + Vector3.up * cameraHeight;
            Vector3 target = TropicalRiverCourse.CenterAtDistance(distance + lookAheadDistance)
                + Vector3.up * 1.2f;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        }

        /// <summary>Restarts the tour at the entrance and resumes camera movement.</summary>
        [ContextMenu("Restart River Preview")]
        public void Restart()
        {
            elapsedSeconds = 0f;
            isRunning = true;
            SampleCamera(0f);
        }

        private void OnValidate()
        {
            durationSeconds = Mathf.Max(1f, durationSeconds);
            cameraHeight = Mathf.Clamp(cameraHeight, 2.5f, 6f);
            trailingDistance = Mathf.Max(0f, trailingDistance);
            lookAheadDistance = Mathf.Max(1f, lookAheadDistance);
        }

        private void OnDrawGizmosSelected()
        {
            if (!drawCourseGizmos) return;
            const int samples = 64;
            for (int i = 0; i < samples; i++)
            {
                float a = i / (float)samples;
                float b = (i + 1) / (float)samples;
                Vector3 centerA = TropicalRiverCourse.Center(a) + Vector3.up * 0.15f;
                Vector3 centerB = TropicalRiverCourse.Center(b) + Vector3.up * 0.15f;
                Vector3 rightA = TropicalRiverCourse.Right(a) * TropicalRiverCourse.HalfWidth(a);
                Vector3 rightB = TropicalRiverCourse.Right(b) * TropicalRiverCourse.HalfWidth(b);
                Gizmos.color = new Color(1f, 0.75f, 0.2f, 0.9f);
                Gizmos.DrawLine(centerA, centerB);
                Gizmos.color = new Color(0.1f, 0.9f, 0.9f, 0.65f);
                Gizmos.DrawLine(centerA - rightA, centerB - rightB);
                Gizmos.DrawLine(centerA + rightA, centerB + rightB);
            }
        }
    }
}
