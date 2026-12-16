using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>Course-specific movement behind the shared race/input/HUD contract.</summary>
    public interface IRowingCourseMotor
    {
        float Progress { get; }
        float Distance { get; }
        float Speed { get; }
        bool Finished { get; }
        bool CanRow { get; }
        Vector3 CourseForward { get; }
        Vector3 Velocity { get; }
        float SurfaceHeight { get; }
        bool Stroke(bool left, bool backward);
        /// <param name="followRoute">The wings item: the motor steers along the course route itself while this is set.</param>
        void Step(float boostSpeed, bool stopped, bool followRoute);
        void Restart();
        void Recover(float setback);
        Vector3 CameraPosition(float distance, float height);
    }
}
