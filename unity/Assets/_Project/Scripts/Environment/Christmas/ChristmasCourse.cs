using UnityEngine;

namespace Noddsay.Christmas
{
    public static class ChristmasCourse
    {
        public const float Straight = 160f, Radius = 38f, Tail = 48f;
        public const float HalfWidth = 10.5f, Surface = 1f, Start = 5f;
        public static float ArcEnd => Straight + Mathf.PI * Radius;
        public static float Length => ArcEnd + Tail;
        public static float Finish => Length - 12f;

        public static Vector3 At(float distance)
        {
            distance = Mathf.Clamp(distance, 0f, Length);
            if (distance <= Straight) return new Vector3(0f, Surface, distance);
            if (distance >= ArcEnd) return new Vector3(2f * Radius, Surface, Straight - (distance - ArcEnd));
            float angle = (distance - Straight) / Radius;
            return new Vector3(Radius * (1f - Mathf.Cos(angle)), Surface, Straight + Radius * Mathf.Sin(angle));
        }

        public static Vector3 Forward(float distance)
        {
            float angle = Mathf.Clamp((distance - Straight) / Radius, 0f, Mathf.PI);
            return new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
        }

        public static Vector3 Right(float distance) => Vector3.Cross(Vector3.up, Forward(distance));

        public static float Project(Vector3 position)
        {
            float best = Mathf.Clamp(position.z, 0f, Straight);
            float arcAngle = Mathf.Clamp(Mathf.Atan2(position.z - Straight, Radius - position.x), 0f, Mathf.PI);
            float arc = Straight + Radius * arcAngle;
            float tail = ArcEnd + Mathf.Clamp(Straight - position.z, 0f, Tail);
            if (FlatSquare(position - At(arc)) < FlatSquare(position - At(best))) best = arc;
            if (FlatSquare(position - At(tail)) < FlatSquare(position - At(best))) best = tail;
            return best;
        }

        private static float FlatSquare(Vector3 value) => value.x * value.x + value.z * value.z;
    }
}
