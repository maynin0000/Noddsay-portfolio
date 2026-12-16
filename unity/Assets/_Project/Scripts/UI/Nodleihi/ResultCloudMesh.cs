using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>One smooth, closed storm-cloud surface. Soft sphere unions avoid intersecting puff seams.</summary>
    public static class ResultCloudMesh
    {
        private static readonly Vector3[] Centres = { new Vector3(-1.10f, -.12f, 0), new Vector3(-.76f, .26f, .03f), new Vector3(-.13f, .48f, 0), new Vector3(.55f, .27f, .04f), new Vector3(1.08f, -.12f, 0), new Vector3(.30f, -.23f, .12f), new Vector3(-.40f, -.23f, .12f) };
        private static readonly float[] Radii = { .40f, .45f, .53f, .46f, .38f, .47f, .46f };
        private static readonly Vector3Int[] Corners = { new Vector3Int(0,0,0),new Vector3Int(1,0,0),new Vector3Int(1,1,0),new Vector3Int(0,1,0),new Vector3Int(0,0,1),new Vector3Int(1,0,1),new Vector3Int(1,1,1),new Vector3Int(0,1,1) };
        private static readonly int[,] Tetrahedra = { {0,5,1,6},{0,1,2,6},{0,2,3,6},{0,3,7,6},{0,7,4,6},{0,4,5,6} };

        private static float Distance(Vector3 point)
        {
            float value = 100;
            for (int i = 0; i < Centres.Length; i++)
            {
                float next = (point - Centres[i]).magnitude - Radii[i];
                const float smoothing = .12f;
                float h = Mathf.Clamp01(.5f + .5f * (next - value) / smoothing);
                value = Mathf.Lerp(next, value, h) - smoothing * h * (1 - h);
            }
            return value;
        }
        private static Vector3 Normal(Vector3 p)
        {
            const float e = .004f;
            return new Vector3(Distance(p + Vector3.right * e) - Distance(p - Vector3.right * e), Distance(p + Vector3.up * e) - Distance(p - Vector3.up * e), Distance(p + Vector3.forward * e) - Distance(p - Vector3.forward * e)).normalized;
        }
        public static Mesh Build()
        {
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var indices = new List<int>();
            var p = new Vector3[8]; var d = new float[8]; var inside = new int[4]; var outside = new int[4];
            const int nx = 64, ny = 36, nz = 30;
            var minimum = new Vector3(-1.65f, -.8f, -.85f); var step = new Vector3(3.3f / nx, 1.9f / ny, 1.7f / nz);
            Vector3 Edge(int a, int b) => Vector3.Lerp(p[a], p[b], d[a] / (d[a] - d[b]));
            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                var na = Normal(a); var nb = Normal(b); var nc = Normal(c);
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), na + nb + nc) < 0) { var swap = b; b = c; c = swap; var normal = nb; nb = nc; nc = normal; }
                int start = vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c);
                normals.Add(na); normals.Add(nb); normals.Add(nc); indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
            }
            for (int z = 0; z < nz; z++) for (int y = 0; y < ny; y++) for (int x = 0; x < nx; x++)
            {
                for (int corner = 0; corner < 8; corner++) { p[corner] = minimum + Vector3.Scale(new Vector3(x, y, z) + (Vector3)Corners[corner], step); d[corner] = Distance(p[corner]); }
                for (int tetra = 0; tetra < 6; tetra++)
                {
                    int ins = 0, outs = 0;
                    for (int corner = 0; corner < 4; corner++) { int index = Tetrahedra[tetra, corner]; if (d[index] < 0) inside[ins++] = index; else outside[outs++] = index; }
                    if (ins == 1) Triangle(Edge(inside[0], outside[0]), Edge(inside[0], outside[1]), Edge(inside[0], outside[2]));
                    else if (ins == 3) Triangle(Edge(outside[0], inside[0]), Edge(outside[0], inside[1]), Edge(outside[0], inside[2]));
                    else if (ins == 2)
                    {
                        var a = Edge(inside[0], outside[0]); var b = Edge(inside[0], outside[1]); var c = Edge(inside[1], outside[0]); var e = Edge(inside[1], outside[1]);
                        Triangle(a, b, c); Triangle(b, e, c);
                    }
                }
            }
            var mesh = new Mesh { name = "Smooth result storm cloud", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetTriangles(indices, 0); mesh.RecalculateBounds(); return mesh;
        }
    }
}
