using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Rounded video mask/outline. Joined previews round only their outside corners.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CameraPreviewShape : MaskableGraphic
    {
        [Min(0)] public float radius = 18;
        [Min(0)] public float borderWidth;
        public bool roundLeft = true, roundRight = true;
        private const int Segments = 12;
        private const int Points = (Segments + 1) * 4;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            float curve = Mathf.Min(radius, rect.width * .5f, rect.height * .5f);
            if (borderWidth <= 0)
            {
                mesh.AddVert(rect.center, color, Vector2.zero);
                for (int i = 0; i < Points; i++) mesh.AddVert(Point(rect, curve, i), color, Vector2.zero);
                for (int i = 0; i < Points; i++) mesh.AddTriangle(0, i + 1, (i + 1) % Points + 1);
                return;
            }
            float inset = Mathf.Min(borderWidth, rect.width * .5f, rect.height * .5f);
            var inner = Rect.MinMaxRect(rect.xMin + inset, rect.yMin + inset, rect.xMax - inset, rect.yMax - inset);
            for (int i = 0; i < Points; i++)
            {
                mesh.AddVert(Point(rect, curve, i), color, Vector2.zero);
                mesh.AddVert(Point(inner, Mathf.Max(0, curve - inset), i), color, Vector2.zero);
            }
            for (int i = 0; i < Points; i++)
            {
                int a = i * 2, b = (i + 1) % Points * 2;
                mesh.AddTriangle(a, b, a + 1); mesh.AddTriangle(b, b + 1, a + 1);
            }
        }

        private Vector2 Point(Rect rect, float curve, int index)
        {
            int corner = index / (Segments + 1), step = index % (Segments + 1);
            bool left = corner == 0 || corner == 3, bottom = corner < 2;
            float r = (left ? roundLeft : roundRight) ? curve : 0;
            var center = new Vector2(left ? rect.xMin + r : rect.xMax - r, bottom ? rect.yMin + r : rect.yMax - r);
            float angle = (180 + corner * 90 + step * 90f / Segments) * Mathf.Deg2Rad;
            return center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
        }
    }
}
