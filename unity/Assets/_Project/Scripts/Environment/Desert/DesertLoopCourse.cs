using UnityEngine;

namespace Noddsay.Desert
{
    public static class DesertLoopCourse
    {
        public const int Samples = 720;
        // 21 m road, the river course's usual width, so two team carpets race side by side.
        // Changing it needs the in-place pass in Editor/DesertRoadWidening.cs; the builders assume the old 9 m.
        public const float HalfWidth = 10.5f;
        public static readonly Vector3[] Points = new Vector3[Samples + 1];
        public static readonly Vector3[] SurfacePoints = new Vector3[Samples + 1];
        public static readonly float[] LegacyDistances = new float[Samples + 1];
        public static readonly float[] Distances = new float[Samples + 1];
        private static readonly float[] Widths = new float[Samples + 1];
        public static float Length => Distances[Samples];
        public static float SphinxDistance => Length * 0.5f;

        static DesertLoopCourse()
        {
            for (int i = 0; i <= Samples; i++)
            {
                float t = Mathf.PI * 0.5f + i * Mathf.PI * 2f / Samples;
                SurfacePoints[i] = new Vector3(58f * Mathf.Sin(2f * t), 1f + 8f * (1f + Mathf.Cos(t)),
                    130f + 104f * Mathf.Sin(t));
                if (i > 0) LegacyDistances[i] = LegacyDistances[i - 1] + Vector3.Distance(SurfacePoints[i - 1], SurfacePoints[i]);
            }
            for (int i = 0; i <= Samples; i++)
            {
                Points[i] = SurfacePoints[i] - Vector3.up * Depth(LegacyDistances[i]);
                if (i > 0) Distances[i] = Distances[i - 1] + Vector3.Distance(Points[i - 1], Points[i]);
            }
            SurfacePoints[Samples] = SurfacePoints[0];
            Points[Samples] = Points[0];
            for (int i = 0; i <= Samples; i++) Widths[i] = Width(Distances[i]);
        }

        public static int Wrap(int i) => (i % Samples + Samples) % Samples;

        public static float Depth(float legacyDistance) => 12f * Mathf.SmoothStep(0, 1, (legacyDistance - 45f) / 60f)
            * (1 - Mathf.SmoothStep(0, 1, (legacyDistance - 205f) / 60f));

        private static int Segment(float[] distances, float distance)
        {
            int low = 0, high = Samples;
            while (low + 1 < high)
            {
                int mid = (low + high) / 2;
                if (distances[mid] <= distance) low = mid; else high = mid;
            }
            return low;
        }

        public static float FromLegacy(float distance)
        {
            distance = Mathf.Clamp(distance, 0, LegacyDistances[Samples]);
            int i = Segment(LegacyDistances, distance);
            return Mathf.Lerp(Distances[i], Distances[i + 1], Mathf.InverseLerp(LegacyDistances[i], LegacyDistances[i + 1], distance));
        }

        public static float ToLegacy(float distance)
        {
            distance = Mathf.Repeat(distance, Length);
            int i = Segment(Distances, distance);
            return Mathf.Lerp(LegacyDistances[i], LegacyDistances[i + 1], Mathf.InverseLerp(Distances[i], Distances[i + 1], distance));
        }

        public static Vector3 At(float distance)
        {
            distance = Mathf.Repeat(distance, Length);
            int low = 0, high = Samples;
            while (low + 1 < high)
            {
                int mid = (low + high) / 2;
                if (Distances[mid] <= distance) low = mid; else high = mid;
            }
            return Vector3.Lerp(Points[low], Points[low + 1],
                Mathf.InverseLerp(Distances[low], Distances[low + 1], distance));
        }

        public static Vector3 Tangent(float distance) => (At(distance + 0.5f) - At(distance - 0.5f)).normalized;
        public static Vector3 Right(float distance) => Vector3.Cross(Vector3.up, Tangent(distance)).normalized;

        public static float Width(float distance)
        {
            // Keep the sphinx approach as narrow as the road; its old shoulders allowed a visual bypass.
            return HalfWidth;
        }

        // The local window keeps the two crossing branches distinct, including when reversing.
        public static int Project(Vector3 p, int seed, out float distance, out Vector3 center)
        {
            float best = float.MaxValue;
            int found = Wrap(seed);
            distance = 0;
            center = Points[found];
            for (int k = seed - 14; k <= seed + 14; k++)
            {
                int i = Wrap(k);
                Vector3 a = Points[i], b = Points[i + 1], v = b - a;
                float t = Mathf.Clamp01(((p.x - a.x) * v.x + (p.z - a.z) * v.z) / (v.x * v.x + v.z * v.z));
                Vector3 q = Vector3.Lerp(a, b, t);
                float sq = (new Vector2(p.x - q.x, p.z - q.z)).sqrMagnitude;
                if (sq >= best) continue;
                best = sq; found = i; center = q;
                distance = Mathf.Lerp(Distances[i], Distances[i + 1], t);
            }
            return found;
        }

        public static float Ground(float x, float z)
        {
            float closest = float.MaxValue, height = float.MaxValue;
            for (int i = 0; i < Samples; i += 2)
            {
                Vector3 a = SurfacePoints[i], v = SurfacePoints[i + 2] - a;
                float t = Mathf.Clamp01(((x - a.x) * v.x + (z - a.z) * v.z) / (v.x * v.x + v.z * v.z));
                Vector3 q = a + v * t;
                float sq = (x - q.x) * (x - q.x) + (z - q.z) * (z - q.z);
                float edgeDistance = Mathf.Sqrt(sq) - Mathf.Lerp(Widths[i], Widths[i + 2], t);
                closest = Mathf.Min(closest, edgeDistance);
                height = Mathf.Min(height, q.y - 0.9f + Mathf.Max(0, edgeDistance) * 0.23f);
            }
            height = Mathf.Min(height, 10f);
            float dunes = Mathf.SmoothStep(0, 1, closest / 20f);
            return height + dunes * (3f + Mathf.PerlinNoise(x * 0.035f + 30, z * 0.027f) * 6f);
        }
    }
}
