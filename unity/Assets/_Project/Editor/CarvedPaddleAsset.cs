using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>One continuous carved wooden paddle; local -Z points towards the water.</summary>
    public static class CarvedPaddleAsset
    {
        public const string MeshPath = "Assets/_Project/Art/Meshes/Noddsay_TeardropPaddle.asset";
        private const string Materials = "Assets/_Project/Art/Materials/Props/";
        // z, half-width, half-thickness. The blade occupies 44% of the length.
        // A broad rounded toe, bevelled edge and shallow spine replace the old pointed diamond.
        private static readonly Vector3[] Sections =
        {
            new Vector3(-2.55f, .26f, .035f),
            new Vector3(-2.48f, .46f, .065f),
            new Vector3(-2.28f, .65f, .105f),
            new Vector3(-1.94f, .75f, .125f),
            new Vector3(-1.55f, .72f, .13f),
            new Vector3(-1.13f, .56f, .125f),
            new Vector3(-.76f, .34f, .115f),
            new Vector3(-.48f, .16f, .105f),
            new Vector3(-.24f, .105f, .095f),
            new Vector3(.55f, .10f, .09f),
            new Vector3(1.55f, .105f, .095f),
            new Vector3(2.15f, .12f, .10f),
            new Vector3(2.35f, .12f, .10f),
            new Vector3(2.42f, .08f, .065f)
        };
        // Clockwise cross section: two broad carved panels on each face, narrow edge bevels.
        private static readonly Vector2[] Profile =
        {
            new Vector2(-1f, .35f), new Vector2(-.8f, .8f), new Vector2(0, 1),
            new Vector2(.8f, .8f), new Vector2(1f, .35f), new Vector2(1f, -.35f),
            new Vector2(.8f, -.8f), new Vector2(0, -1), new Vector2(-.8f, -.8f),
            new Vector2(-1f, -.35f)
        };

        public static void Configure(Transform visual, int side)
        {
            visual.name = "Noddsay carved wood paddle";
            // Roll only the visual around its shaft: the wide face catches water and faces the chase camera.
            visual.localRotation = Quaternion.Euler(0, 0, side * 65f);
            // A missing component comes back as Unity's fake null, which ?? would keep, so test with ==.
            var filter = visual.GetComponent<MeshFilter>();
            if (filter == null) filter = visual.gameObject.AddComponent<MeshFilter>();
            var renderer = visual.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = visual.gameObject.AddComponent<MeshRenderer>();
            filter.sharedMesh = EnsureMesh();
            renderer.sharedMaterials = EnsureMaterials(false);
        }

        [MenuItem("noddsay/Sandbox/Update Carved Paddles Only")]
        public static void UpdatePaddles()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before updating paddle assets.");
            var root = PrefabUtility.LoadPrefabContents(KeyboardBoatSetup.PrefabPath);
            try
            {
                // Resolve both targets before touching assets. Never rebuild the hull, rowers or scene.
                Transform left = Paddle(root, "Left oar"), right = Paddle(root, "Right oar");
                RebuildMesh();
                EnsureMaterials(true);
                Configure(left, -1);
                Configure(right, 1);
                PrefabUtility.SaveAsPrefabAsset(root, KeyboardBoatSetup.PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssetIfDirty(EnsureMesh());
            foreach (Material material in EnsureMaterials(false)) AssetDatabase.SaveAssetIfDirty(material);
            Debug.Log("CARVED_PADDLES_READY: continuous bevelled mesh, honey wood, mirrored 65 degree face roll.");
        }

        private static Transform Paddle(GameObject root, string name)
        {
            Transform pivot = root.transform.Find(name);
            if (pivot == null || pivot.childCount != 1 || pivot.GetChild(0).GetComponent<MeshFilter>() == null)
                throw new InvalidOperationException("Expected one paddle visual below " + name);
            return pivot.GetChild(0);
        }

        private static Mesh EnsureMesh() => AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath) ?? RebuildMesh();

        private static Mesh RebuildMesh()
        {
            var draft = new Draft();
            for (int row = 0; row < Sections.Length - 1; row++)
                for (int edge = 0; edge < Profile.Length; edge++)
                {
                    int next = (edge + 1) % Profile.Length;
                    // Slightly darker edge, nearly identical broad-face tones: one piece of timber.
                    int material = edge == 4 || edge == 9 ? 2 : (edge == 1 || edge == 6 ? 1 : 0);
                    draft.Quad(Point(row, edge), Point(row + 1, edge), Point(row + 1, next), Point(row, next), material);
                }
            for (int edge = 0; edge < Profile.Length; edge++)
            {
                int next = (edge + 1) % Profile.Length, last = Sections.Length - 1;
                draft.Triangle(new Vector3(0, 0, Sections[0].x), Point(0, edge), Point(0, next), 2);
                draft.Triangle(new Vector3(0, 0, Sections[last].x), Point(last, next), Point(last, edge), 2);
            }
            // A few long tapered fibres follow the carved panels on both faces, with no painted outline.
            foreach (float across in new[] { -.58f, -.25f, .32f, .61f })
                foreach (int face in new[] { -1, 1 })
                    for (int row = 1; row < 6; row++)
                    {
                        for (int step = 0; step < 8; step++)
                        {
                            float u = step / 8f, v = (step + 1) / 8f;
                            float a = across + Mathf.Sin((row + u) * .7f + across) * .025f;
                            float b = across + Mathf.Sin((row + v) * .7f + across) * .025f;
                            float widthA = Mathf.Min(1f, row + u - 1f, 6f - row - u) * .006f;
                            float widthB = Mathf.Min(1f, row + v - 1f, 6f - row - v) * .006f;
                            Vector3 p = Grain(row, u, a - widthA, face), q = Grain(row, v, b - widthB, face);
                            Vector3 r = Grain(row, v, b + widthB, face), s = Grain(row, u, a + widthA, face);
                            if (face > 0) draft.Quad(p, q, r, s, 3);
                            else draft.Quad(s, r, q, p, 3);
                        }
                    }
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (mesh == null)
            {
                Folder(Path.GetDirectoryName(MeshPath).Replace('\\', '/'));
                mesh = new Mesh();
                AssetDatabase.CreateAsset(mesh, MeshPath);
            }
            mesh.Clear(); // Keep the asset GUID and every prefab reference intact.
            mesh.name = "Noddsay_TeardropPaddle";
            mesh.SetVertices(draft.vertices);
            mesh.SetUVs(0, draft.uv);
            mesh.subMeshCount = draft.indices.Length;
            for (int i = 0; i < draft.indices.Length; i++) mesh.SetTriangles(draft.indices[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static Vector3 Point(int row, int edge)
        {
            Vector3 section = Sections[row]; Vector2 profile = Profile[edge];
            return new Vector3(profile.x * section.y, profile.y * section.z, section.x);
        }

        private static Vector3 Grain(int row, float along, float across, int face)
        {
            Vector3 section = Vector3.Lerp(Sections[row], Sections[row + 1], along);
            Vector3 point = new Vector3(across * section.y, 0, section.x);
            int edge = across < 0 ? 1 : 2;
            Vector3 a = Point(row, edge), b = Point(row + 1, edge);
            Vector3 c = Point(row + 1, edge + 1), d = Point(row, edge + 1);
            // The loft quad may be non-planar. Project onto its actual triangle, not a bilinear surface.
            float surface = SurfaceHeight(point, a, b, c, out bool inside);
            if (!inside) surface = SurfaceHeight(point, a, c, d, out _);
            point.y = face * (surface + .003f);
            return point;
        }

        private static float SurfaceHeight(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out bool inside)
        {
            float denominator = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            float u = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.z - c.z)) / denominator;
            float v = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.z - c.z)) / denominator;
            inside = u >= -.0001f && v >= -.0001f && u + v <= 1.0001f;
            return u * a.y + v * b.y + (1f - u - v) * c.y;
        }

        private static Material[] EnsureMaterials(bool update)
        {
            return new[]
            {
                Material("Noddsay_PaddleShaft", new Color(.76f, .52f, .28f), update),
                Material("Noddsay_PaddleBlade", new Color(.80f, .56f, .31f), update),
                Material("Noddsay_PaddleEdge", new Color(.69f, .445f, .225f), update),
                Material("Noddsay_PaddleGrain", new Color(.64f, .405f, .205f), update)
            };
        }

        private static Material Material(string name, Color color, bool update)
        {
            string path = Materials + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null && !update) return material;
            if (material == null)
            {
                Folder(Materials.TrimEnd('/'));
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP Lit shader missing.");
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", .16f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            Folder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private sealed class Draft
        {
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int>[] indices = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int material)
            {
                Triangle(a, b, c, material); Triangle(a, c, d, material);
            }
            public void Triangle(Vector3 a, Vector3 b, Vector3 c, int material)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1e-12f) return;
                int index = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                // Each triangle owns its corners for crisp carved planes, including bevels and end grain.
                uv.Add(Project(a, normal)); uv.Add(Project(b, normal)); uv.Add(Project(c, normal));
                indices[material].Add(index); indices[material].Add(index + 1); indices[material].Add(index + 2);
            }
            private static Vector2 Project(Vector3 point, Vector3 normal)
            {
                float x = Mathf.Abs(normal.x), y = Mathf.Abs(normal.y), z = Mathf.Abs(normal.z);
                if (z > x && z > y) return new Vector2(point.x, point.y);
                return x > y ? new Vector2(point.z, point.y) : new Vector2(point.x, point.z);
            }
        }
    }
}
