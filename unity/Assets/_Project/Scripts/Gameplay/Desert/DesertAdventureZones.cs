using UnityEngine;

namespace Noddsay.Desert
{
    [DefaultExecutionOrder(100), RequireComponent(typeof(DesertCarpetController))]
    public sealed class DesertAdventureZones : MonoBehaviour
    {
        public static float PalaceCenter => DesertLoopCourse.FromLegacy(155f);
        public static float PalaceEntry => DesertLoopCourse.FromLegacy(45f);
        public static float PalaceExit => DesertLoopCourse.FromLegacy(265f);
        public static float OasisEntry => DesertLoopCourse.FromLegacy(380f);
        public static float OasisExit => DesertLoopCourse.FromLegacy(435f);
        public Light sun;
        public float PalaceBlend { get; private set; }
        private DesertCarpetController carpet;
        private Font font;
        private GUIStyle label;
        private static float waterHeight = float.NaN;

        public static string Section(float distance, float start = 0)
        {
            if (distance >= PalaceEntry && distance < PalaceExit) return "궁전 · 보물방";
            if (distance >= PalaceExit && distance < OasisEntry) return "사막 · 유적길";
            if (distance >= OasisEntry && distance < OasisExit) return "오아시스";
            // The open desert between the oasis and the palace holds the start/finish line, wherever it is.
            float sinceStart = Mathf.Repeat(distance - start, DesertLoopCourse.Length);
            if (sinceStart > DesertLoopCourse.Length - .1f) sinceStart = 0;
            return sinceStart < Mathf.Repeat(PalaceEntry - start, DesertLoopCourse.Length) ? "사막 · 출발" : "사막 · 결승으로";
        }

        public static float WaterHeight
        {
            get
            {
                if (!float.IsNaN(waterHeight)) return waterHeight;
                float height = float.MaxValue;
                for (float s = OasisEntry; s <= OasisExit; s += 1) height = Mathf.Min(height, DesertLoopCourse.At(s).y);
                waterHeight = height - 0.45f;
                return waterHeight;
            }
        }

        public static float PondMeasure(Vector3 p)
        {
            float best = float.MaxValue, distance = 0, offset = 0;
            for (float s = OasisEntry - 8; s <= OasisExit + 8; s += 1.5f)
            {
                Vector3 q = DesertLoopCourse.At(s);
                float sq = (new Vector2(p.x - q.x, p.z - q.z)).sqrMagnitude;
                if (sq >= best) continue;
                best = sq; distance = s + Vector3.Dot(p - q, DesertLoopCourse.Tangent(s));
                offset = Vector3.Dot(p - q, DesertLoopCourse.Right(s));
            }
            float u = (distance - (OasisEntry + OasisExit) * 0.5f) / ((OasisExit - OasisEntry) * 0.5f);
            float v = (Mathf.Abs(offset) - 23f) / 9f;
            return Mathf.Sqrt(u * u + v * v);
        }

        public static float OasisGround(Vector3 p, float original)
        {
            float measure = PondMeasure(p);
            if (measure >= 1.3f) return original;
            float water = WaterHeight;
            if (measure < 1) return water - 1.7f + Mathf.Pow(measure, 4) * 1.5f;
            if (measure < 1.05f) return Mathf.Lerp(water - 0.2f, water + 0.25f, (measure - 1) / 0.05f);
            return Mathf.Lerp(water + 0.25f, original, Mathf.SmoothStep(0, 1, (measure - 1.05f) / 0.25f));
        }

        private void OnEnable()
        {
            carpet = GetComponent<DesertCarpetController>();
        }

        private void LateUpdate()
        {
            if (!carpet.figureEight) return;
            float distance = carpet.CourseDistance;
            if (carpet.followCamera)
            {
                int seed = 0;
                while (seed < DesertLoopCourse.Samples - 1 && DesertLoopCourse.Distances[seed + 1] < distance) seed++;
                DesertLoopCourse.Project(carpet.followCamera.transform.position, seed, out distance, out _);
            }
            PalaceBlend = Mathf.SmoothStep(0, 1, (distance - PalaceEntry) / 6)
                * (1 - Mathf.SmoothStep(0, 1, (distance - (PalaceExit - 6)) / 6));
        }

        private void OnGUI()
        {
            if (!carpet.figureEight) return;
            if (label == null)
            {
                font = KoreanGuiFont.Create(19);
                label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 19,
                    alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1, 0.9f, 0.6f) } };
            }
            Rect area = carpet.HudRect;
            GUI.BeginGroup(area);
            label.fontSize = area.width < 700 ? 15 : 19;
            GUI.Label(new Rect(0, 76, area.width, 30), Section(carpet.CourseDistance, carpet.startDistance), label);
            GUI.EndGroup();
        }

        private void OnDisable()
        {
            PalaceBlend = 0;
        }

        private void OnDestroy() => KoreanGuiFont.Release(font);
    }
}
