using UnityEngine;

namespace Noddsay.Desert
{
    public static class DesertCourse
    {
        public const float Length = 260f;
        public const float HalfWidth = 9f;
        public static float CenterX(float z) => Mathf.Sin(z / 32f) * 26f + Mathf.Sin(z / 79f) * 8f;
        public static float Height(float z) => 0.8f * Mathf.Sin(z / 45f) + 0.3f * Mathf.Sin(z / 17f);
        public static Vector3 Center(float z) => new Vector3(CenterX(z), Height(z), z);
        public static float Ground(float x, float z)
        {
            float edge = Mathf.SmoothStep(0f, 1f, (Mathf.Abs(x - CenterX(z)) - HalfWidth) / 18f);
            float dunes = (Mathf.Sin(x * 0.035f + z * 0.025f) + 1f) * 3f
                + Mathf.PerlinNoise(x * 0.027f + 10f, z * 0.022f + 10f) * 7f;
            return Height(z) + edge * dunes;
        }
    }
}
