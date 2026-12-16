using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Reference-style no-entry sign; solid white horizontal bar, no text texture dependency.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class WrongWaySignGraphic : MaskableGraphic
    {
        public Color face = new Color(.94f, .13f, .12f, 1);
        public Color rim = Color.white;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = GetPixelAdjustedRect(); float size = Mathf.Min(r.width, r.height);
            Disk(vh, r.center + new Vector2(2, -4), size * .49f, new Color(.02f, .08f, .14f, .25f));
            Disk(vh, r.center, size * .48f, rim); Disk(vh, r.center, size * .413f, face);
            var bar = new Rect(r.center.x - size * .27f, r.center.y - size * .07f, size * .54f, size * .14f);
            int first = vh.currentVertCount;
            vh.AddVert(new Vector2(bar.xMin, bar.yMin), rim, Vector2.zero); vh.AddVert(new Vector2(bar.xMin, bar.yMax), rim, Vector2.zero);
            vh.AddVert(new Vector2(bar.xMax, bar.yMax), rim, Vector2.zero); vh.AddVert(new Vector2(bar.xMax, bar.yMin), rim, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2); vh.AddTriangle(first, first + 2, first + 3);
        }
        private static void Disk(VertexHelper vh, Vector2 center, float radius, Color color)
        {
            const int count = 64; int start = vh.currentVertCount;
            vh.AddVert(center, color, Vector2.zero);
            for (int i = 0; i <= count; i++)
            {
                float angle = i * Mathf.PI * 2 / count;
                vh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, color, Vector2.zero);
                if (i > 0) vh.AddTriangle(start, start + i, start + i + 1);
            }
        }
    }
}
