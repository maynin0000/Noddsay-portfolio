using System.Collections.Generic;
using Noddsay.Christmas;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Editor
{
    public static partial class ChristmasMapBuilder
    {
        /// <summary>Guardrail line just outside the ice, on the foot of the snow bank (the ice ends at 10.5 m).</summary>
        private const float RailOffset = 11.1f, PostSpacing = 3.5f, PostHeight = 1.15f, PostRadius = .1f, RailRadius = .065f;
        private static readonly float[] RailHeights = { .55f, 1.02f };

        /// <summary>
        /// Candy-cane guardrails along both edges of the ice: red-and-white striped posts every 3.5 m and two white rails.
        /// Scenery only (the sled motor already keeps the hull on the ice); one mesh per side keeps it to two draw calls.
        /// The rail opens where the START and FINISH gate posts stand.
        /// </summary>
        private static void Guardrails(Transform zone)
        {
            var red = Material("Candy rail red", new Color(.84f, .10f, .13f), .5f);
            var white = Material("Candy rail white", new Color(.97f, .96f, .94f), .5f);
            var gaps = new[] { (StartLine - 1.6f, StartLine + 1.6f), (ChristmasCourse.Finish - 5.4f, ChristmasCourse.Finish + 1.6f) };
            bool Open(float d) { foreach (var (from, to) in gaps) if (d > from && d < to) return true; return false; }
            for (int side = -1; side <= 1; side += 2)
            {
                var redTriangles = new List<int>(); var whiteTriangles = new List<int>();
                var vertices = new List<Vector3>(); var normals = new List<Vector3>();
                // Posts: five bands, alternately red and white, with a white cap.
                for (float d = 2f; d < ChristmasCourse.Length - 1f; d += PostSpacing)
                {
                    if (Open(d)) continue;
                    Vector3 foot = Lane(d, side, RailOffset); foot.y = GroundHeight(foot);
                    const int bands = 5;
                    for (int b = 0; b < bands; b++)
                        Tube(vertices, normals, b % 2 == 0 ? redTriangles : whiteTriangles,
                            foot + Vector3.up * (PostHeight * b / bands), foot + Vector3.up * (PostHeight * (b + 1) / bands), PostRadius, Vector3.forward);
                    Tube(vertices, normals, whiteTriangles, foot + Vector3.up * PostHeight, foot + Vector3.up * (PostHeight + .06f), PostRadius * 1.3f, Vector3.forward);
                }
                // Rails: continuous white tubes following the course, broken at the gate openings.
                foreach (float height in RailHeights)
                {
                    Vector3? previous = null;
                    for (float d = 2f; d <= ChristmasCourse.Length - 1f; d += 1f)
                    {
                        if (Open(d)) { previous = null; continue; }
                        Vector3 point = Lane(d, side, RailOffset); point.y = GroundHeight(point) + height;
                        if (previous.HasValue) Tube(vertices, normals, whiteTriangles, previous.Value, point, RailRadius, Vector3.up);
                        previous = point;
                    }
                }
                var mesh = new Mesh { name = "Candy-cane guardrail " + (side < 0 ? "outer" : "inner"), indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(vertices); mesh.SetNormals(normals);
                mesh.subMeshCount = 2; mesh.SetTriangles(redTriangles, 0); mesh.SetTriangles(whiteTriangles, 1);
                mesh.RecalculateBounds();
                MeshObject(zone, mesh.name, mesh, red, white);
            }
        }

        private static void MeshObject(Transform parent, string name, Mesh mesh, params Material[] materials)
        {
            string path = Art + "/" + name + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
        }

        /// <summary>Appends an open 8-sided tube from <paramref name="a"/> to <paramref name="b"/> with outward normals.</summary>
        private static void Tube(List<Vector3> vertices, List<Vector3> normals, List<int> triangles, Vector3 a, Vector3 b, float radius, Vector3 hint)
        {
            const int sides = 8;
            Vector3 axis = (b - a).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(Vector3.Dot(axis, hint)) > .9f ? Vector3.right : hint).normalized, v = Vector3.Cross(axis, u);
            int start = vertices.Count;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                Vector3 n = u * Mathf.Cos(angle) + v * Mathf.Sin(angle);
                vertices.Add(a + n * radius); normals.Add(n);
                vertices.Add(b + n * radius); normals.Add(n);
            }
            for (int i = 0; i < sides; i++)
            {
                int i0 = start + i * 2, i1 = start + ((i + 1) % sides) * 2;
                triangles.AddRange(new[] { i0, i0 + 1, i1, i1, i0 + 1, i1 + 1 });
            }
        }
    }
}
