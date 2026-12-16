using UnityEngine;

namespace Noddsay.Desert
{
    /// <summary>
    /// Double door across the treasure-cave mouth. The first carpet that comes within <see cref="openDistance"/> of the
    /// door line (measured along the course, approaching) swings both leaves into the cave, and they stay open from then
    /// on. The leaves carry no colliders, so a late opening can never stop a carpet. A new race reloads the scene closed.
    /// </summary>
    public sealed class DesertCaveDoor : MonoBehaviour
    {
        [SerializeField] private Transform leftHinge, rightHinge;
        [SerializeField, Tooltip("Course distance of the door line.")] private float courseDistance = 45f;
        [SerializeField, Min(1f)] private float openDistance = 40f;
        [SerializeField, Min(.1f)] private float openSeconds = 1.6f;
        // Signed yaw of each open leaf, in degrees. The cave bends just inside the door, so each leaf gets its own swing
        // that lays it against its own wall (set by DesertCaveDoorBuilder).
        [SerializeField] private float leftOpenYaw = -88f, rightOpenYaw = 88f;

        private DesertCarpetController[] carpets;
        private Quaternion leftClosed, rightClosed;
        private float openedAt = -1f;

        public bool IsOpen => openedAt >= 0f;

        private void Awake()
        {
            carpets = FindObjectsByType<DesertCarpetController>(FindObjectsInactive.Include);
            leftClosed = leftHinge.localRotation;
            rightClosed = rightHinge.localRotation;
        }

        private void Update()
        {
            if (openedAt < 0f)
            {
                foreach (var carpet in carpets)
                {
                    if (!carpet || !carpet.isActiveAndEnabled) continue;
                    float ahead = Mathf.Repeat(courseDistance - carpet.CourseDistance, DesertLoopCourse.Length);
                    if (ahead <= openDistance) { openedAt = Time.time; break; }
                }
                if (openedAt < 0f) return;
            }
            float t = Mathf.SmoothStep(0f, 1f, (Time.time - openedAt) / openSeconds);
            leftHinge.localRotation = leftClosed * Quaternion.Euler(0f, leftOpenYaw * t, 0f);
            rightHinge.localRotation = rightClosed * Quaternion.Euler(0f, rightOpenYaw * t, 0f);
            if (t >= 1f) enabled = false;
        }
    }
}
