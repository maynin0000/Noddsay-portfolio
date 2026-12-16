using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Translucent torn paper tape. Geometry stays crisp at any canvas scale.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ResultPaperTapeGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = rectTransform.rect;
            var points = new[] {
                new Vector2(r.xMin + 2, r.yMin), new Vector2(r.xMax - 3, r.yMin + 1),
                new Vector2(r.xMax - 1, r.yMin + r.height * .18f), new Vector2(r.xMax - 4, r.yMin + r.height * .37f),
                new Vector2(r.xMax, r.yMin + r.height * .54f), new Vector2(r.xMax - 3, r.yMin + r.height * .76f),
                new Vector2(r.xMax - 1, r.yMax), new Vector2(r.xMin + 1, r.yMax - 1),
                new Vector2(r.xMin + 4, r.yMin + r.height * .76f), new Vector2(r.xMin, r.yMin + r.height * .57f),
                new Vector2(r.xMin + 3, r.yMin + r.height * .38f), new Vector2(r.xMin, r.yMin + r.height * .18f),
            };
            vh.AddVert(r.center, color, Vector2.zero);
            foreach (var point in points) vh.AddVert(point, color, Vector2.zero);
            for (int i = 0; i < points.Length; i++) vh.AddTriangle(0, i + 1, (i + 1) % points.Length + 1);
            for (int i = 0; i < 32; i++)
            {
                float x = Mathf.Repeat(i * 17.73f, r.width - 10) + r.xMin + 5;
                float y = Mathf.Repeat(i * 7.19f, r.height - 4) + r.yMin + 2;
                float width = 3 + i % 7;
                var fiber = new Color(.98f, 1, .91f, color.a * .13f);
                int n = vh.currentVertCount;
                vh.AddVert(new Vector2(x, y), fiber, Vector2.zero); vh.AddVert(new Vector2(Mathf.Min(r.xMax - 3, x + width), y), fiber, Vector2.zero);
                vh.AddVert(new Vector2(Mathf.Min(r.xMax - 3, x + width), y + .45f), fiber, Vector2.zero); vh.AddVert(new Vector2(x, y + .45f), fiber, Vector2.zero);
                vh.AddTriangle(n, n + 1, n + 2); vh.AddTriangle(n, n + 2, n + 3);
            }
        }
    }
}
