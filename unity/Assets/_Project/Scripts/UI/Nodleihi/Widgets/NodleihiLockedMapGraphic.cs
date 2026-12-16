using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class NodleihiLockedMapGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); Rect r = rectTransform.rect;
            Vector2 P(float x, float y) => new Vector2(r.xMin + x * r.width, r.yMax - y * r.height);
            for (int diagonal = 0; diagonal < 2; diagonal++)
            {
                Vector2 a = P(.02f, diagonal == 0 ? .04f : .96f), b = P(.98f, diagonal == 0 ? .96f : .04f);
                float angle = Mathf.Atan2(b.y - a.y, b.x - a.x);
                int count = Mathf.CeilToInt(Vector2.Distance(a, b) / 26);
                for (int i = 0; i <= count; i++)
                {
                    Vector2 c = Vector2.Lerp(a, b, i / (float)count);
                    float twist = angle + (i % 2 == 0 ? .14f : -.14f);
                    Ring(vh, c + Vector2.down * 3, 18, 8, twist, 9, NodleihiUi.Hex("40372F"));
                    Ring(vh, c, 18, 8, twist, 6, NodleihiUi.Hex(i % 2 == 0 ? "92A4AE" : "C8D2D5"));
                    Ring(vh, c + Vector2.up, 18, 8, twist, 2, NodleihiUi.Hex("EEF3EC"));
                }
            }
            Vector2 center = P(.5f, .5f);
            Ring(vh, center + Vector2.up * 23, 23, 29, 0, 15, NodleihiUi.Hex("463E32"));
            Ring(vh, center + Vector2.up * 24, 23, 29, 0, 9, NodleihiUi.Hex("DAE1DC"));
            Rounded(vh, center + Vector2.down * 13, 80, 66, 11, NodleihiUi.Hex("663D14"));
            Rounded(vh, center + Vector2.down * 10, 72, 58, 9, NodleihiUi.Hex("E7AC3E"));
            Rounded(vh, center + Vector2.down * 5, 62, 42, 7, NodleihiUi.Hex("FFDA77"));
            Rounded(vh, center + Vector2.down * 5, 14, 14, 7, NodleihiUi.Navy);
            Rounded(vh, center + Vector2.down * 16, 8, 17, 2, NodleihiUi.Navy);
        }
        private static void Ring(VertexHelper vh, Vector2 c, float rx, float ry, float angle, float width, Color ink)
        {
            Vector2 P(float theta, float inset)
            {
                Vector2 p = new Vector2((rx + inset) * Mathf.Cos(theta), (ry + inset) * Mathf.Sin(theta));
                return c + new Vector2(p.x * Mathf.Cos(angle) - p.y * Mathf.Sin(angle), p.x * Mathf.Sin(angle) + p.y * Mathf.Cos(angle));
            }
            for (int i = 0; i < 40; i++)
            {
                float a = i * Mathf.PI / 20, b = (i + 1) * Mathf.PI / 20;
                int k = vh.currentVertCount;
                vh.AddVert(P(a, width / 2), ink, Vector2.zero); vh.AddVert(P(a, -width / 2), ink, Vector2.zero);
                vh.AddVert(P(b, -width / 2), ink, Vector2.zero); vh.AddVert(P(b, width / 2), ink, Vector2.zero);
                vh.AddTriangle(k, k + 1, k + 2); vh.AddTriangle(k, k + 2, k + 3);
            }
        }
        private static void Rounded(VertexHelper vh, Vector2 c, float w, float h, float radius, Color ink)
        {
            int k = vh.currentVertCount; vh.AddVert(c, ink, Vector2.zero);
            for (int i = 0; i <= 48; i++)
            {
                float a = i * Mathf.PI / 24;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Vector2 p = c + new Vector2(Mathf.Sign(d.x) * (w / 2 - radius), Mathf.Sign(d.y) * (h / 2 - radius)) + d * radius;
                vh.AddVert(p, ink, Vector2.zero);
                if (i > 0) vh.AddTriangle(k, k + i, k + i + 1);
            }
        }
    }
}
