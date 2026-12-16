using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>A soft ellipse for a preview's backlight or ground shadow; never a pointer target.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CharacterSelectionHalo : MaskableGraphic
    {
        [Range(.5f,6)] public float falloff = 3.5f;
        public static Color Tint(bool active) => new Color(1, .94f, .62f, active ? .82f : .68f);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var rect = GetPixelAdjustedRect();
            const int rings = 24, segments = 64;
            for (int ring = 0; ring <= rings; ring++)
            {
                float radius = (float)ring / rings;
                float alpha = Mathf.Exp(-falloff * radius * radius)
                    * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.7f, 1, radius)));
                for (int segment = 0; segment < segments; segment++)
                {
                    float angle = segment * Mathf.PI * 2 / segments;
                    var vertex = UIVertex.simpleVert;
                    vertex.position = rect.center + Vector2.Scale(rect.size * .5f,
                        new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
                    Color tint = color; tint.a *= alpha; vertex.color = tint;
                    vh.AddVert(vertex);
                }
            }
            for (int ring = 0; ring < rings; ring++) for (int segment = 0; segment < segments; segment++)
            {
                int a = ring * segments + segment, b = ring * segments + (segment + 1) % segments;
                vh.AddTriangle(a, a + segments, b);
                vh.AddTriangle(b, a + segments, b + segments);
            }
        }
    }
}
