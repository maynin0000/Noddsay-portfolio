using UnityEngine;

namespace Noddsay.Desert
{
    [DisallowMultipleComponent, RequireComponent(typeof(DesertCarpetController))]
    public sealed class DesertMiniMap : MonoBehaviour
    {
        private DesertCarpetController carpet;
        private Texture2D map, arrow;
        private Font font;
        private GUIStyle text, legend;
        public static Vector2 Project(Vector3 position) => new Vector2(
            Mathf.InverseLerp(-55, 55, position.x), 1f - Mathf.InverseLerp(0, 270, position.z));
        public static Vector2 ProjectLoop(Vector3 p) => new Vector2(
            Mathf.InverseLerp(-84, 84, p.x), 1f - Mathf.InverseLerp(6, 254, p.z));

        public static Texture2D CreateMap(int width, int height, bool figureEight = false, float startDistance = 0)
        {
            if (figureEight) return CreateLoopMap(width, height, startDistance);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                float wx = Mathf.Lerp(-55, 55, x / (float)(width - 1));
                float z = Mathf.Lerp(0, 270, y / (float)(height - 1));
                float d = Mathf.Abs(wx - DesertCourse.CenterX(z));
                float grain = Mathf.PerlinNoise(wx * 0.1f + 20, z * 0.1f) * 0.06f;
                Color color = new Color(0.49f + grain, 0.34f + grain, 0.2f + grain);
                if (d < DesertCourse.HalfWidth + 0.65f) color = new Color(0.38f, 0.25f, 0.13f);
                if (d < DesertCourse.HalfWidth) color = new Color(0.95f, 0.76f, 0.42f);
                if (d < 0.22f && ((int)(z / 4) % 2 == 0)) color = new Color(1, 0.94f, 0.74f);
                if (Vector2.Distance(new Vector2(wx, z), new Vector2(DesertCourse.CenterX(8), 8)) < 2.6f)
                    color = new Color(0.2f, 0.86f, 0.68f);
                if (Vector2.Distance(new Vector2(wx, z), new Vector2(DesertCourse.CenterX(260), 260)) < 2.6f)
                    color = new Color(1, 0.35f, 0.3f);
                pixels[y * width + x] = color;
            }
            texture.SetPixels(pixels); texture.Apply();
            return texture;
        }

        private static Texture2D CreateLoopMap(int width, int height, float startDistance)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var pixels = new Color[width * height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(0.48f, 0.34f, 0.20f);
            for (int pass = 0; pass < 4; pass++)
            for (int i = 0; i < DesertLoopCourse.Samples; i++)
            {
                Vector3 p = DesertLoopCourse.Points[i];
                if (pass >= 2 && p.y < 14) continue;
                Vector2 uv = ProjectLoop(p);
                int px = Mathf.RoundToInt(uv.x * (width - 1));
                int py = Mathf.RoundToInt((1 - uv.y) * (height - 1));
                float distance = DesertLoopCourse.Distances[i];
                int radius = Mathf.CeilToInt((DesertLoopCourse.Width(distance) + 1) * width / 168f) - pass % 2;
                for (int dy = -radius; dy <= radius; dy++) for (int dx = -radius; dx <= radius; dx++)
                {
                    int x = px + dx, y = py + dy;
                    if (x < 0 || x >= width || y < 0 || y >= height || dx * dx + dy * dy > radius * radius) continue;
                    Color color = pass % 2 == 0
                        ? new Color(0.28f, 0.19f, 0.1f) : Color.Lerp(new Color(0.83f, 0.58f, 0.25f), new Color(1f, 0.86f, 0.52f), p.y / 17f);
                    if(pass%2==1) color=Color.Lerp(color,new Color(.25f,.19f,.33f),DesertLoopCourse.Depth(DesertLoopCourse.LegacyDistances[i])/12f);
                    pixels[y * width + x] = color;
                }
            }
            foreach (bool start in new[] { true, false })
            {
                Vector2 uv = ProjectLoop(DesertLoopCourse.At(start ? startDistance : DesertLoopCourse.SphinxDistance));
                int px = Mathf.RoundToInt(uv.x * (width - 1)), py = Mathf.RoundToInt((1 - uv.y) * (height - 1));
                for (int y = py - 4; y <= py + 4; y++) for (int x = px - 4; x <= px + 4; x++)
                    if (x >= 0 && x < width && y >= 0 && y < height)
                        pixels[y * width + x] = start ? new Color(0.2f, 0.86f, 0.68f) : new Color(1, 0.85f, 0.1f);
            }
            texture.SetPixels(pixels); texture.Apply();
            return texture;
        }

        private void Awake()
        {
            carpet = GetComponent<DesertCarpetController>();
            map = CreateMap(220, 340, carpet.figureEight, carpet.startDistance);
            arrow = new Texture2D(16, 20, TextureFormat.RGBA32, false);
            for (int y = 0; y < 20; y++) for (int x = 0; x < 16; x++)
            {
                bool inside = y >= 4 && Mathf.Abs(x - 7.5f) < (20 - y) * 0.45f;
                arrow.SetPixel(x, y, inside ? new Color(0.1f, 0.95f, 1) : Color.clear);
            }
            arrow.Apply();
        }

        private void OnGUI()
        {
            if (text == null)
            {
                font = KoreanGuiFont.Create(15);
                text = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, alignment = TextAnchor.MiddleCenter };
                legend = new GUIStyle(text) { fontSize = 11, wordWrap = false };
            }
            Rect viewport = carpet.HudRect;
            GUI.BeginGroup(viewport);
            float height = Mathf.Min(viewport.width < 700 ? 160 : 270, viewport.height * .35f), width = height * (carpet.figureEight ? 168f / 248f : 110f / 270f);
            var area = new Rect(viewport.width - width - 18, 140, width, height);
            Color old = GUI.color;
            GUI.color = new Color(0.06f, 0.09f, 0.1f, 0.92f);
            GUI.DrawTexture(new Rect(area.x - 8, area.y - 29, width + 16, height + 58), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(area.x - 6, area.y - 26, width + 12, 24), carpet.figureEight ? "입체 8자 코스" : "사막 코스", text);
            GUI.DrawTexture(area, map);
            Vector2 uv = carpet.figureEight ? ProjectLoop(carpet.transform.position) : Project(carpet.transform.position);
            Vector2 point = new Vector2(area.x + uv.x * width, area.y + uv.y * height);
            Matrix4x4 matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(carpet.transform.eulerAngles.y, point);
            GUI.DrawTexture(new Rect(point.x - 8, point.y - 10, 16, 20), arrow);
            GUI.matrix = matrix;
            legend.fontSize = viewport.width < 700 ? 10 : 11;
            GUI.Label(new Rect(area.x - 6, area.yMax + 3, width + 12, 25), carpet.figureEight ? "초록: 출발·결승" : "초록 출발 / 빨강 결승", legend);
            GUI.color = old;
            GUI.EndGroup();
        }

        private void OnDestroy()
        {
            if (map != null) Destroy(map);
            if (arrow != null) Destroy(arrow);
            KoreanGuiFont.Release(font);
        }
    }
}
