using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ResultLaurelGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var rect = GetPixelAdjustedRect();
            foreach (int side in new[] { -1, 1 })
                for (int leaf = 0; leaf < 9; leaf++)
                {
                    float t = leaf / 8f, curve = Mathf.Sin(t * Mathf.PI);
                    var centre = new Vector2(rect.center.x + side * rect.width * (.33f + .12f * curve), rect.yMin + rect.height * (.12f + .76f * t));
                    Leaf(mesh, centre, rect.height * .19f, rect.width * .014f, side * (35 - t * 95));
                }
        }
        private void Leaf(VertexHelper mesh, Vector2 centre, float length, float width, float angle)
        {
            int start = mesh.currentVertCount; var turn = Quaternion.Euler(0, 0, angle);
            Vector2[] points = { new Vector2(0, -length / 2), new Vector2(-width, -length * .1f), new Vector2(-width * .75f, length * .2f), new Vector2(0, length / 2), new Vector2(width * .75f, length * .2f), new Vector2(width, -length * .1f) };
            for (int i = 0; i < points.Length; i++)
            {
                var tint = color; if (i < 3) tint = Color.Lerp(color, Color.white, .30f);
                mesh.AddVert(centre + (Vector2)(turn * points[i]), tint, Vector2.zero);
            }
            for (int i = 1; i < points.Length - 1; i++) mesh.AddTriangle(start, start + i, start + i + 1);
        }
    }
}
