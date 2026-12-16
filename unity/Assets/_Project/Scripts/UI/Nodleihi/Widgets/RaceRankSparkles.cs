using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Small, pooled uGUI geometry around supplied glyphs. No particles, textures or runtime materials.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RaceRankSparkles : MaskableGraphic
    {
        private readonly List<Rect> glyphs = new List<Rect>(4);
        private RaceRankStyle style;
        private float time;

        public void SetPresentation(RaceRankStyle presentation, bool firstPlace)
        {
            style = presentation;
            raycastTarget = false;
            bool show = firstPlace && style && style.sparklesEnabled && style.sparkleCount > 0;
            if (enabled != show) enabled = show;
        }

        public void SetTime(float unscaledTime)
        {
            time = unscaledTime;
            if (isActiveAndEnabled) SetVerticesDirty();
        }

        public void SetText(TMP_TextInfo info)
        {
            glyphs.Clear();
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible) continue;
                var m = ch.textElement.glyph.metrics;
                var v = info.meshInfo[ch.materialReferenceIndex].vertices;
                int first = ch.vertexIndex;
                float shift = v[first].y - ch.bottomLeft.y;
                float bottom = ch.baseLine + (m.horizontalBearingY - m.height) * ch.scale + shift;
                float top = bottom + m.height * ch.scale;
                float padding = (v[first + 2].x - v[first + 1].x - m.width * ch.scale) * .5f;
                float t0 = Mathf.InverseLerp(v[first].y, v[first + 1].y, bottom);
                float t1 = Mathf.InverseLerp(v[first].y, v[first + 1].y, top);
                float left = Mathf.Min(Mathf.Lerp(v[first].x, v[first + 1].x, t0), Mathf.Lerp(v[first].x, v[first + 1].x, t1)) + padding;
                float right = Mathf.Max(Mathf.Lerp(v[first + 3].x, v[first + 2].x, t0), Mathf.Lerp(v[first + 3].x, v[first + 2].x, t1)) - padding;
                glyphs.Add(Rect.MinMaxRect(left, bottom, right, top));
            }
            if (isActiveAndEnabled) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!style || !style.sparklesEnabled || glyphs.Count == 0) return;
            int count = style.sparkleCount;
            for (int i = 0; i < count; i++)
            {
                float phase = Mathf.Repeat(time / Mathf.Max(.01f, style.sparklePeriod) + i / (float)count, 1f);
                if (phase >= style.sparkleDuty) continue;
                float pulse = Mathf.Sin(Mathf.PI * phase / Mathf.Max(.01f, style.sparkleDuty));
                int glyphIndex = count > 1 ? i * (glyphs.Count - 1) / (count - 1) : 0;
                Rect glyph = glyphs[glyphIndex];
                float angle = style.sparkleAngleDegrees * Mathf.Deg2Rad + i * Mathf.PI * 2f / count;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                direction /= Mathf.Max(Mathf.Abs(direction.x), Mathf.Abs(direction.y));
                Vector2 point = glyph.center + Vector2.Scale(glyph.size * .5f, direction) + direction.normalized * style.sparkleEdgeOffset;
                Color tint = style.sparkleColour;
                tint.a *= style.sparkleIntensity * pulse * pulse;
                Star(vh, point, style.sparkleSize * .5f * pulse, tint, style.sparkleCoreRatio);
            }
        }

        private static void Star(VertexHelper vh, Vector2 point, float radius, Color tint, float coreRatio)
        {
            int start = vh.currentVertCount;
            vh.AddVert(point, tint, Vector2.zero);
            // An eight-edge fan forms a soft four-point glint. The outer tips fade to transparent.
            for (int edge = 0; edge < 8; edge++)
            {
                bool tip = edge % 2 == 0;
                float angle = edge * Mathf.PI / 4f;
                var offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius * (tip ? 1f : coreRatio);
                Color boundary = tint; boundary.a = tip ? 0f : tint.a;
                vh.AddVert(point + offset, boundary, Vector2.zero);
            }
            for (int edge = 0; edge < 8; edge++) vh.AddTriangle(start, start + edge + 1, start + (edge + 1) % 8 + 1);
        }
    }
}
