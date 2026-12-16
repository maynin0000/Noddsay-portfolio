using System;
using System.Collections.Generic;
using System.Linq;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static class DesertSkeletonRemains
    {
        private const string Source = "Assets/PolyOne/Cartoon Skeleton/Prefabs/Free Pack - Cartoon Skeleton (Rigged).prefab";
        private const string Folder = "Assets/_Project/Art/Maps/DesertCarpet/SkeletonRemains/";
        private static readonly string[] Names = { "Skull", "Ribcage", "Pelvis", "Left arm bones", "Right arm bones", "Left leg bones", "Right leg bones" };
        private static System.Random random;
        private static float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

        private static int Part(string bone)
        {
            if (bone.Contains("Head")) return 0;
            if (bone.Contains("Spine") || bone.Contains("Neck") || bone.Contains("Shoulder")) return 1;
            if (bone.Contains("Hips")) return 2;
            bool left = bone.Contains("Left");
            if (bone.Contains("Leg") || bone.Contains("Foot") || bone.Contains("Toe")) return left ? 5 : 6;
            return left ? 3 : 4;
        }

        private static Mesh[] BakeParts()
        {
            System.IO.Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            var source = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Source));
            source.hideFlags = HideFlags.HideAndDontSave;
            foreach (var animator in source.GetComponentsInChildren<Animator>()) animator.enabled = false;
            var skin = source.GetComponentInChildren<SkinnedMeshRenderer>();
            var baked = new Mesh();
            skin.BakeMesh(baked);
            var positions = baked.vertices;
            var normals = baked.normals;
            var uvs = baked.uv;
            var weights = skin.sharedMesh.boneWeights;
            var indices = skin.sharedMesh.triangles;
            var parts = new List<int>[Names.Length];
            for (int i = 0; i < parts.Length; i++) parts[i] = new List<int>();
            for (int i = 0; i < indices.Length; i += 3)
            {
                var votes = new float[Names.Length];
                for (int j = 0; j < 3; j++)
                {
                    var w = weights[indices[i + j]];
                    votes[Part(skin.bones[w.boneIndex0].name)] += w.weight0;
                    votes[Part(skin.bones[w.boneIndex1].name)] += w.weight1;
                    votes[Part(skin.bones[w.boneIndex2].name)] += w.weight2;
                    votes[Part(skin.bones[w.boneIndex3].name)] += w.weight3;
                }
                int winner = 0;
                for (int j = 1; j < votes.Length; j++) if (votes[j] > votes[winner]) winner = j;
                parts[winner].AddRange(new[] { indices[i], indices[i + 1], indices[i + 2] });
            }
            var meshes = new Mesh[Names.Length];
            for (int part = 0; part < parts.Length; part++)
            {
                var map = new Dictionary<int, int>();
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
                foreach (int old in parts[part])
                {
                    if (!map.TryGetValue(old, out int current))
                    {
                        current = v.Count; map.Add(old, current);
                        v.Add(skin.transform.TransformPoint(positions[old]));
                        n.Add(skin.transform.TransformDirection(normals[old]).normalized);
                        uv.Add(uvs[old]);
                    }
                    triangles.Add(current);
                }
                if (v.Count == 0) throw new InvalidOperationException("Empty skeleton part: " + Names[part]);
                var bounds = new Bounds(v[0], Vector3.zero);
                foreach (var p in v) bounds.Encapsulate(p);
                for (int j = 0; j < v.Count; j++) v[j] -= bounds.center;
                var mesh = new Mesh { name = "Cartoon Skeleton | " + Names[part] };
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
                var path = Folder + Names[part] + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing) { Object.DestroyImmediate(mesh); meshes[part] = existing; }
                else { AssetDatabase.CreateAsset(mesh, path); meshes[part] = mesh; }
            }
            Object.DestroyImmediate(baked);
            Object.DestroyImmediate(source);
            return meshes;
        }

        private static GameObject Place(Mesh mesh, int kind, Material material, Transform parent, Vector3 floor, float scale)
        {
            var go = new GameObject("Skeleton remains | " + Names[kind]);
            go.transform.SetParent(parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.transform.rotation = Quaternion.Euler(kind == 0 ? R(5, 35) : R(72, 100), R(0, 360), R(-18, 18));
            go.transform.localScale = Vector3.one * scale;
            var b = go.GetComponent<Renderer>().bounds;
            go.transform.position += new Vector3(floor.x - b.center.x, floor.y - b.min.y, floor.z - b.center.z);
            return go;
        }

        public static void Apply()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play first.");
            var cave = GameObject.Find("Desert underground | grand treasure cavern");
            if (!cave || GameObject.Find("Skeleton remains | separated bones")) throw new InvalidOperationException("Missing cave or remains already placed.");
            var meshes = BakeParts();
            var mat = new Material(Shader.Find("Noddsay/Desert/Underground Lit")) { name = "Cartoon skeleton cave ivory" };
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/PolyOne/Cartoon Skeleton/Texture/Texture_Cartoon Skeleton_BaseColor.png"));
            mat.SetColor("_BaseColor", new Color(.9f, .86f, .73f));
            mat.SetFloat("_Ambient", .11f); mat.SetFloat("_Smoothness", .16f);
            AssetDatabase.CreateAsset(mat, Folder + "Cave ivory.mat");
            var root = new GameObject("Skeleton remains | separated bones");
            root.transform.SetParent(cave.transform);
            Undo.RegisterCreatedObjectUndo(root, "Scatter separated skeleton remains");
            random = new System.Random(4112026);

            // Loose relics sit at the lane shoulders, away from the center and the chest bypasses.
            for (int i = 0; i < 16; i++)
            {
                float legacy = 68 + i * 10.5f + R(-2, 2);
                float d = DesertLoopCourse.FromLegacy(legacy);
                var center = DesertLoopCourse.At(d);
                var right = DesertLoopCourse.Right(d);
                var forward = DesertLoopCourse.Tangent(d);
                int side = i % 3 == 0 ? -1 : 1;
                var p = center + right * side * R(6.3f, 7.5f) + Vector3.up * .13f;
                int main = i % 3 == 0 ? 0 : i % 3 == 1 ? 1 : 2;
                Place(meshes[main], main, mat, root.transform, p, R(.8f, 1.1f));
                int limb = 3 + i % 4;
                Place(meshes[limb], limb, mat, root.transform, p + forward * R(.8f, 1.4f) - right * side * .15f, R(.75f, 1.05f));
                if (i % 4 == 0) Place(meshes[0], 0, mat, root.transform, p - forward * 1.2f, .8f);
            }

            // Use the actual coin surfaces to seat bones in the hoards; no permanent physics is added.
            var heaps = cave.GetComponentsInChildren<PharaohCoinHoard>()
                .Where(h => h.name == "Gold coin heap" && h.radiusX > 2 && h.height > 1).ToArray();
            int placed = 0;
            for (int i = 0; i < heaps.Length && placed < 14; i += Math.Max(1, heaps.Length / 14))
            {
                var heap = heaps[i];
                var renderer = heap.GetComponent<Renderer>();
                var collider = heap.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = heap.GetComponent<MeshFilter>().sharedMesh;
                Physics.SyncTransforms();
                var b = renderer.bounds;
                var p = b.center + new Vector3(R(-.25f, .25f) * b.size.x, 0, R(-.25f, .25f) * b.size.z);
                if (collider.Raycast(new Ray(new Vector3(p.x, b.max.y + 2, p.z), Vector3.down), out var hit, b.size.y + 5))
                {
                    int kind = placed % 2;
                    Place(meshes[kind], kind, mat, root.transform, hit.point - Vector3.up * .08f, R(1f, 1.35f));
                    placed++;
                }
                Object.DestroyImmediate(collider);
            }
            var road = GameObject.Find("Cavern road coins").GetComponent<PharaohCoinHoard>();
            road.Rebuild();
            EditorSceneManager.MarkSceneDirty(cave.scene);
            EditorSceneManager.SaveScene(cave.scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Skeleton remains: " + root.transform.childCount + " separated pieces; road vertices: " + road.GetComponent<MeshFilter>().sharedMesh.vertexCount);
        }
    }
}

