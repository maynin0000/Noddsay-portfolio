using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>A frame that is coloured at the rect's edges and fades to clear inward; the middle stays untouched.</summary>
    public sealed class AttackAlertEdgeGraphic : MaskableGraphic
    {
        [Min(0)] public float thickness = 120f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            float t = Mathf.Min(thickness, r.width * .5f, r.height * .5f);
            Color outer = color, inner = color; inner.a = 0;
            // 0..3 outer corners (bl, tl, tr, br), 4..7 the same corners inset by the thickness.
            vh.AddVert(new Vector2(r.xMin, r.yMin), outer, Vector2.zero);
            vh.AddVert(new Vector2(r.xMin, r.yMax), outer, Vector2.zero);
            vh.AddVert(new Vector2(r.xMax, r.yMax), outer, Vector2.zero);
            vh.AddVert(new Vector2(r.xMax, r.yMin), outer, Vector2.zero);
            vh.AddVert(new Vector2(r.xMin + t, r.yMin + t), inner, Vector2.zero);
            vh.AddVert(new Vector2(r.xMin + t, r.yMax - t), inner, Vector2.zero);
            vh.AddVert(new Vector2(r.xMax - t, r.yMax - t), inner, Vector2.zero);
            vh.AddVert(new Vector2(r.xMax - t, r.yMin + t), inner, Vector2.zero);
            for (int side = 0; side < 4; side++)
            {
                int a = side, b = (side + 1) % 4;
                vh.AddTriangle(a, b, b + 4);
                vh.AddTriangle(a, b + 4, a + 4);
            }
        }

        public void SetThickness(float value)
        {
            if (Mathf.Approximately(thickness, value)) return;
            thickness = value; SetVerticesDirty();
        }
    }
}
