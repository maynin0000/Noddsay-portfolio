using UnityEngine;

namespace Noddsay.Desert
{
    public static class DesertOasisSurface
    {
        public const float WaterLevel = 11.764f;
        public const float HalfWidth = 24f;
        public const float HalfLength = 32f;

        public static Vector3 PondCenter { get; } = DesertLoopCourse.At(DesertLoopCourse.FromLegacy(407.5f));
        public static Vector3 PondForward { get; } = Vector3.ProjectOnPlane(
            DesertLoopCourse.Tangent(DesertLoopCourse.FromLegacy(407.5f)), Vector3.up).normalized;
        public static Vector3 PondRight { get; } = Vector3.Cross(Vector3.up, PondForward).normalized;

        public static Vector3 Position(float courseDistance)
        {
            Vector3 position = DesertLoopCourse.At(courseDistance);
            position.y = ProfileHeight(courseDistance, position.y);
            return position;
        }

        public static float Height(float courseDistance) =>
            ProfileHeight(courseDistance, DesertLoopCourse.At(courseDistance).y);

        private static float ProfileHeight(float courseDistance, float originalHeight)
        {
            float legacy = DesertLoopCourse.ToLegacy(courseDistance);
            float blend = Mathf.SmoothStep(0f, 1f, (legacy - 375f) / 11f)
                * (1f - Mathf.SmoothStep(0f, 1f, (legacy - 434f) / 32f));
            return Mathf.Lerp(originalHeight, WaterLevel - .04f, blend);
        }

        public static Vector3 Tangent(float courseDistance) =>
            (Position(courseDistance + .5f) - Position(courseDistance - .5f)).normalized;

        // Angle is in radians: 0 is PondRight, PI/2 is PondForward.
        public static float ShoreRadius(float angle) => 1f + .035f * Mathf.Sin(3f * angle) + .02f * Mathf.Cos(5f * angle);

        public static float PondMeasure(Vector3 position)
        {
            Vector3 delta = position - PondCenter;
            float u = Vector3.Dot(delta, PondRight) / HalfWidth;
            float v = Vector3.Dot(delta, PondForward) / HalfLength;
            return Mathf.Sqrt(u * u + v * v) / ShoreRadius(Mathf.Atan2(v, u));
        }

        public static Vector3 PondPoint(float angle, float radialFraction = 1f)
        {
            float radius = ShoreRadius(angle) * radialFraction;
            Vector3 position = PondCenter + PondRight * (Mathf.Cos(angle) * HalfWidth * radius)
                + PondForward * (Mathf.Sin(angle) * HalfLength * radius);
            position.y = WaterLevel;
            return position;
        }
    }
}
