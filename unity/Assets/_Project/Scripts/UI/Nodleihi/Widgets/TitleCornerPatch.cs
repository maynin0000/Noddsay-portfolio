using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Small feathered clean plate over controls baked into the legacy title movie.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TitleCornerPatch : MaskableGraphic
    {
        public Texture2D texture;
        public Rect sourceRegion;
        [Min(0)] public float feather = 18;
        public override Texture mainTexture => texture ? texture : Texture2D.whiteTexture;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var rect = GetPixelAdjustedRect();
            float fx = Mathf.Min(feather, rect.width * .5f), fy = Mathf.Min(feather, rect.height * .5f);
            float[] xs = { 0, fx, rect.width }, ys = { 0, fy, rect.height };
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                {
                    var v = UIVertex.simpleVert;
                    v.position = new Vector2(rect.xMin + xs[x], rect.yMin + ys[y]);
                    var tint = color; tint.a *= x == 0 || y == 0 ? 0 : 1; v.color = tint;
                    v.uv0 = new Vector2(sourceRegion.x + sourceRegion.width * xs[x] / rect.width,
                        sourceRegion.y + sourceRegion.height * ys[y] / rect.height);
                    vh.AddVert(v);
                }
            for (int y = 0; y < 2; y++) for (int x = 0; x < 2; x++)
            { int i = y * 3 + x; vh.AddTriangle(i, i + 3, i + 1); vh.AddTriangle(i + 1, i + 3, i + 4); }
        }
    }
}
