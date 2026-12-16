using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Three racing lamps in a wood and brass housing; vector UI with no material or texture allocations.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RaceStartSignalGraphic : MaskableGraphic
    {
        public RaceStartSignalStyle style;
        public int LitCount => litCount;
        private int litCount;
        private float pulse;

        public void Present(int count, float intensity)
        {
            count = Mathf.Clamp(count, 0, 3);
            intensity = Mathf.Clamp01(intensity);
            if (litCount == count && Mathf.Approximately(pulse, intensity)) return;
            litCount = count;
            pulse = intensity;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!style) return;
            Rect rect = rectTransform.rect;
            Vector2 scale = new Vector2(rect.width / 420f, rect.height / 150f);
            Vector2 center = rect.center;
            Box(vh, center, scale, new Rect(-210, -81, 420, 150), 29, style.shadow, style.shadow);
            Box(vh, center, scale, new Rect(-210, -75, 420, 150), 27, style.woodDark, style.woodDark);
            Box(vh, center, scale, new Rect(-207, -71, 414, 143), 25, style.goldHighlight, style.wood);
            Box(vh, center, scale, new Rect(-202, -66, 404, 132), 22, style.gold, style.woodDark);
            Box(vh, center, scale, new Rect(-198, -62, 396, 124), 19, style.goldHighlight, style.gold);
            Box(vh, center, scale, new Rect(-192, -56, 384, 112), 15, style.faceTop, style.faceBottom);
            // Recessed upper lip and a narrow reflected line below the lamps.
            Box(vh, center, scale, new Rect(-175, 47, 350, 4), 2, style.shadow, style.shadow);
            var reflection = style.goldHighlight; reflection.a = .24f;
            Box(vh, center, scale, new Rect(-172, -52, 344, 2), 1, reflection, reflection);
            for (int i = 0; i < 4; i++)
            {
                var bolt = center + Vector2.Scale(new Vector2(i % 2 == 0 ? -192 : 192, i < 2 ? 56 : -56), scale);
                Disc(vh, bolt + Vector2.Scale(Vector2.down, scale), Vector2.Scale(Vector2.one * 4.6f, scale), style.woodDark, style.woodDark);
                Disc(vh, bolt, Vector2.Scale(Vector2.one * 3.3f, scale), style.goldHighlight, style.gold);
            }
            for (int i = 0; i < 3; i++)
                Lamp(vh, center + Vector2.Scale(new Vector2((i - 1) * 120, 0), scale), scale, i < litCount);
        }

        private void Lamp(VertexHelper vh, Vector2 center, Vector2 scale, bool enabled)
        {
            Disc(vh, center + Vector2.Scale(Vector2.down * 2, scale), Vector2.Scale(Vector2.one * 50, scale), style.shadow, style.shadow);
            Disc(vh, center, Vector2.Scale(Vector2.one * 48, scale), style.rim, style.woodDark);
            Disc(vh, center, Vector2.Scale(Vector2.one * 45.5f, scale), style.goldHighlight, style.rim);
            Disc(vh, center, Vector2.Scale(Vector2.one * 43, scale), style.faceBottom, style.faceBottom);
            if (enabled)
            {
                Color glow = style.lit;
                glow.a = style.glowOpacity * Mathf.Lerp(.7f, 1f, pulse);
                Disc(vh, center, Vector2.Scale(Vector2.one * (42 + style.glowSpread), scale), glow, WithAlpha(glow, 0));
                Disc(vh, center, Vector2.Scale(Vector2.one * 40, scale), style.lampCore, style.lit);
                Ring(vh, center, scale, 34, 36.4f, WithAlpha(style.lampRing, .9f));
                Ring(vh, center, scale, 29.3f, 30.5f, WithAlpha(style.lampRing, .6f));
                Disc(vh, center, Vector2.Scale(Vector2.one * 26, scale), WithAlpha(style.lampCore, .6f), WithAlpha(style.lampCore, 0));
            }
            else
            {
                Disc(vh, center, Vector2.Scale(Vector2.one * 40, scale), Color.Lerp(style.unlit, style.lit, .12f), style.unlit);
                Ring(vh, center, scale, 34, 35.5f, WithAlpha(style.lit, .14f));
                Ring(vh, center, scale, 29.5f, 30.3f, WithAlpha(style.lit, .09f));
            }
            // Soft glass reflection stays visible even in an unlit lens.
            var shine = new Color(1, .93f, .8f, enabled ? .25f : .10f);
            Disc(vh, center + Vector2.Scale(new Vector2(-10, 22), scale), Vector2.Scale(new Vector2(21, 9), scale), shine, WithAlpha(shine, 0));
            Disc(vh, center + Vector2.Scale(new Vector2(-23, 21), scale), Vector2.Scale(new Vector2(4, 6), scale), WithAlpha(Color.white, enabled ? .55f : .20f), WithAlpha(Color.white, 0));
        }

        private void Box(VertexHelper vh, Vector2 origin, Vector2 scale, Rect rect, float radius, Color top, Color bottom)
        {
            const int cornerSteps = 8;
            int start = vh.currentVertCount;
            vh.AddVert(origin + Vector2.Scale(rect.center, scale), Tint(Color.Lerp(bottom, top, .5f)), Vector2.zero);
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 pivot = new Vector2(corner == 0 || corner == 3 ? rect.xMax - radius : rect.xMin + radius,
                    corner < 2 ? rect.yMax - radius : rect.yMin + radius);
                for (int step = 0; step <= cornerSteps; step++)
                {
                    float angle = (corner * 90f + step * 90f / cornerSteps) * Mathf.Deg2Rad;
                    Vector2 point = pivot + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    Color tint = Color.Lerp(bottom, top, Mathf.InverseLerp(rect.yMin, rect.yMax, point.y));
                    vh.AddVert(origin + Vector2.Scale(point, scale), Tint(tint), Vector2.zero);
                }
            }
            const int perimeter = (cornerSteps + 1) * 4;
            for (int i = 0; i < perimeter; i++) vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % perimeter);
        }

        private void Disc(VertexHelper vh, Vector2 center, Vector2 radius, Color inside, Color outside)
        {
            const int segments = 64;
            int start = vh.currentVertCount;
            vh.AddVert(center, Tint(inside), Vector2.zero);
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                vh.AddVert(center + Vector2.Scale(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), radius), Tint(outside), Vector2.zero);
            }
            for (int i = 0; i < segments; i++) vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % segments);
        }

        private void Ring(VertexHelper vh, Vector2 center, Vector2 scale, float inner, float outer, Color tint)
        {
            const int segments = 64;
            int start = vh.currentVertCount;
            Color value = Tint(tint);
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                Vector2 direction = Vector2.Scale(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), scale);
                vh.AddVert(center + direction * inner, value, Vector2.zero);
                vh.AddVert(center + direction * outer, value, Vector2.zero);
            }
            for (int i = 0; i < segments; i++)
            {
                int a = start + i * 2;
                vh.AddTriangle(a, a + 1, a + 3); vh.AddTriangle(a, a + 3, a + 2);
            }
        }

        private Color Tint(Color value) => value * color;
        private static Color WithAlpha(Color value, float alpha) { value.a = alpha; return value; }
    }
}
