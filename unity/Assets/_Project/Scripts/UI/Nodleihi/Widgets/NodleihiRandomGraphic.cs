using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Ocean-coloured circular button with two solid return arrows.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class NodleihiRandomGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            float scale = Mathf.Min(r.width, r.height);
            Vector2 center = r.center;
            Disc(vh, center, scale * .49f, NodleihiUi.Navy, NodleihiUi.Navy);
            Disc(vh, center, scale * .472f, NodleihiUi.Hex("FFE5A0"), NodleihiUi.Hex("DEA335"));
            Disc(vh, center, scale * .45f, NodleihiUi.Hex("28B9AD"), NodleihiUi.Hex("076578"));
            Color ink = NodleihiUi.Cream * color;
            for (int arrow = 0; arrow < 2; arrow++)
            {
                float start = 145 + arrow * 180, end = 28 + arrow * 180;
                Vector2 Point(float angle) => center + new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad)) * scale * .31f;
                Vector2 previous = Point(start);
                Dot(vh, previous, scale * .033f, ink);
                for (int i = 1; i <= 40; i++)
                {
                    Vector2 next = Point(Mathf.Lerp(start, end, i / 40f));
                    Stroke(vh, previous, next, scale * .066f, ink);
                    Dot(vh, next, scale * .033f, ink);
                    previous = next;
                }
                Vector2 direction = new Vector2(Mathf.Sin(end * Mathf.Deg2Rad), -Mathf.Cos(end * Mathf.Deg2Rad));
                Vector2 normal = new Vector2(-direction.y, direction.x);
                int k = vh.currentVertCount;
                vh.AddVert(previous + direction * scale * .09f, ink, Vector2.zero);
                vh.AddVert(previous - direction * scale * .04f + normal * scale * .09f, ink, Vector2.zero);
                vh.AddVert(previous - direction * scale * .04f - normal * scale * .09f, ink, Vector2.zero);
                vh.AddTriangle(k, k + 1, k + 2);
            }
        }
        private void Disc(VertexHelper vh, Vector2 center, float radius, Color top, Color bottom)
        {
            int k = vh.currentVertCount;
            vh.AddVert(center, Color.Lerp(bottom, top, .5f) * color, Vector2.zero);
            for (int i = 0; i <= 80; i++)
            {
                float a = i * Mathf.PI * 2 / 80;
                Vector2 p = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                vh.AddVert(center + p * radius, Color.Lerp(bottom, top, (p.y + 1) * .5f) * color, Vector2.zero);
                if (i > 0) vh.AddTriangle(k, k + i, k + i + 1);
            }
        }
        private static void Stroke(VertexHelper vh, Vector2 a, Vector2 b, float width, Color ink)
        {
            Vector2 d = (b - a).normalized, n = new Vector2(-d.y, d.x) * width * .5f;
            int k = vh.currentVertCount;
            vh.AddVert(a - n, ink, Vector2.zero); vh.AddVert(a + n, ink, Vector2.zero);
            vh.AddVert(b + n, ink, Vector2.zero); vh.AddVert(b - n, ink, Vector2.zero);
            vh.AddTriangle(k, k + 1, k + 2); vh.AddTriangle(k, k + 2, k + 3);
        }
        private static void Dot(VertexHelper vh, Vector2 p, float radius, Color ink)
        {
            int k = vh.currentVertCount; vh.AddVert(p, ink, Vector2.zero);
            for (int i = 0; i <= 8; i++)
            {
                float a = i * Mathf.PI * .25f;
                vh.AddVert(p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, ink, Vector2.zero);
                if (i > 0) vh.AddTriangle(k, k + i, k + i + 1);
            }
        }
    }
}
