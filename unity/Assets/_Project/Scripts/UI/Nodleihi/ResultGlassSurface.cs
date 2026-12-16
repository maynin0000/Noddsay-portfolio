using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Analytic rounded glass surface. UV0 carries the local UV and canvas size for a consistent bevel.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ResultGlassSurface : MaskableGraphic
    {
        public Color bottomColor = Color.white;
        [Min(0)] public float margin = 10;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var rect = GetPixelAdjustedRect();
            if (rect.width <= 0 || rect.height <= 0) return;
            var extent = new Vector2(margin / rect.width, margin / rect.height);
            Add(mesh, rect, new Vector2(-extent.x, -extent.y));
            Add(mesh, rect, new Vector2(-extent.x, 1 + extent.y));
            Add(mesh, rect, new Vector2(1 + extent.x, 1 + extent.y));
            Add(mesh, rect, new Vector2(1 + extent.x, -extent.y));
            mesh.AddTriangle(0, 1, 2); mesh.AddTriangle(2, 3, 0);
        }
        private void Add(VertexHelper mesh, Rect rect, Vector2 uv)
        {
            var vertex = UIVertex.simpleVert;
            vertex.position = new Vector3(rect.xMin + uv.x * rect.width, rect.yMin + uv.y * rect.height);
            vertex.color = Color.Lerp(bottomColor, color, Mathf.Clamp01(uv.y));
            vertex.uv0 = new Vector4(uv.x, uv.y, rect.width, rect.height);
            mesh.AddVert(vertex);
        }
    }
}
