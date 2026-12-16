using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.StartScreen
{
    /// <summary>A resolution-independent rounded UI surface with a subtle vertical gradient.</summary>
    [AddComponentMenu("Noddsay/Start Screen/Rounded Panel")]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RoundedPanel : MaskableGraphic
    {
        [Min(0)] public float radius = 28f;
        public Color bottomColor = Color.white;
        [Range(3, 20)] public int cornerSegments = 10;
        public override Texture mainTexture => Texture2D.whiteTexture;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float rr = Mathf.Clamp(radius, 0f, Mathf.Min(r.width, r.height) * .5f);
            Vector2 center = r.center;
            AddVertex(vh, center, r);
            int count = 0;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 cc = new Vector2(corner == 0 || corner == 3 ? r.xMax - rr : r.xMin + rr,
                    corner < 2 ? r.yMax - rr : r.yMin + rr);
                for (int s = 0; s <= cornerSegments; s++)
                {
                    float angle = (corner * 90f + s * 90f / cornerSegments) * Mathf.Deg2Rad;
                    AddVertex(vh, cc + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * rr, r);
                    count++;
                }
            }
            for (int i = 0; i < count; i++) vh.AddTriangle(0, (i + 1) % count + 1, i + 1);
        }

        private void AddVertex(VertexHelper vh, Vector2 position, Rect rect)
        {
            UIVertex v = UIVertex.simpleVert;
            v.position = position;
            v.color = Color.Lerp(bottomColor, color, Mathf.InverseLerp(rect.yMin, rect.yMax, position.y));
            v.uv0 = new Vector2(.5f, .5f);
            vh.AddVert(v);
        }
    }
}
