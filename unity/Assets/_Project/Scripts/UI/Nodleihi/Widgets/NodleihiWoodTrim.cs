using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Editable, resolution-independent wood grain and rope ties around a board.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class NodleihiWoodTrim : MaskableGraphic
    {
        public override Texture mainTexture => Texture2D.whiteTexture;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            Vector2 P(float x, float y) => new Vector2(r.xMin + x, r.yMax - y);
            var grain = new Color(.38f, .17f, .05f, .36f);
            for (int i = 0; i < 3; i++)
            {
                float start = 25 + i * 39, length = Mathf.Min(r.width * .30f, r.width - start - 25);
                if (length <= 0) continue;
                float y = 3 + i * 2;
                Stroke(vh, P(start, y), P(start + length, y + 1), .8f, grain);
                Stroke(vh, P(r.width - start, r.height - y), P(r.width - start - length, r.height - y - 1), .8f, grain);
            }
            var shadow = new Color(.35f, .17f, .06f, 1);
            var rope = new Color(1, .86f, .58f, 1);
            for (int corner = 0; corner < 4; corner++)
            {
                bool left = corner % 2 == 0, top = corner < 2;
                float x = left ? 9 : r.width - 9, y = top ? 9 : r.height - 9;
                for (int i = -1; i <= 1; i++)
                {
                    Vector2 a = P(x - 7 + i * 3, y - 7), b = P(x + 7 + i * 3, y + 7);
                    Stroke(vh, a + Vector2.down, b + Vector2.down, 3.8f, shadow);
                    Stroke(vh, a, b, 2.4f, rope);
                }
            }
        }
        private static void Stroke(VertexHelper vh, Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 d = (b - a).normalized, n = new Vector2(-d.y, d.x) * width / 2;
            int i = vh.currentVertCount; Vector2 uv = new Vector2(.5f, .5f);
            vh.AddVert(a - n, color, uv); vh.AddVert(a + n, color, uv);
            vh.AddVert(b + n, color, uv); vh.AddVert(b - n, color, uv);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
