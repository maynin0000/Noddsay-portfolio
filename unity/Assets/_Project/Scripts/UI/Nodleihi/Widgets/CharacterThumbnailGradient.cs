using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Vertex colour gradient that keeps the pack's rounded edges and selection shader.</summary>
    [DisallowMultipleComponent]
    public sealed class CharacterThumbnailGradient : BaseMeshEffect
    {
        public Color topColor = Color.white;
        public Color bottomColor = Color.gray;

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive()) return;
            Rect rect = graphic.rectTransform.rect;
            if (rect.height <= 0) return;
            var vertex = new UIVertex();
            for (int i = 0; i < vertices.currentVertCount; i++)
            {
                vertices.PopulateUIVertex(ref vertex, i);
                float height = Mathf.InverseLerp(rect.yMin, rect.yMax, vertex.position.y);
                vertex.color = (Color)vertex.color * Color.Lerp(bottomColor, topColor, height);
                vertices.SetUIVertex(vertex, i);
            }
        }
    }
}
