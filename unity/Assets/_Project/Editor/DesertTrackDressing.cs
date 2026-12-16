using System.IO;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    public static class DesertTrackDressing
    {
        private const string Art = "Assets/_Project/Art/Maps/DesertCarpet/";

        public static void Apply()
        {
            if (GameObject.Find("Desert track | visible S road") != null)
                throw new System.InvalidOperationException("Track already dressed.");
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("DesertCarpetSandbox.unity"))
                throw new System.InvalidOperationException("Open the desert sandbox first.");
            EditorSceneManager.SaveScene(scene);
            File.Copy(scene.path, "output/desert/backup/DesertBeforeVisibleTrack.unity", true);
            var root = new GameObject("Desert track | visible S road");
            Undo.RegisterCreatedObjectUndo(root, "Dress desert track");
            root.transform.SetParent(GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform);

            var road = new Material(AssetDatabase.LoadAssetAtPath<Material>(Art + "Golden ripple sand.mat"));
            road.name = "Packed track sand";
            road.SetColor("_BaseColor", new Color(1f, 0.89f, 0.63f));
            road.SetTextureScale("_BaseMap", new Vector2(1f, 20f));
            road.SetTextureScale("_BumpMap", new Vector2(1f, 20f));
            road.SetFloat("_BumpScale", 0.18f);
            AssetDatabase.CreateAsset(road, Art + "PackedTrackSand.mat");
            var pale = Material("Track limestone", new Color(0.78f, 0.57f, 0.31f));
            var dark = Material("Track ochre", new Color(0.43f, 0.25f, 0.12f));
            var paint = Material("Track direction", new Color(0.52f, 0.30f, 0.12f));
            const int rows = 521;
            var vertices = new Vector3[rows * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(rows - 1) * 6];
            for (int i = 0; i < rows; i++)
            {
                float z = i * 0.5f;
                for (int side = 0; side < 2; side++)
                {
                    vertices[i * 2 + side] = new Vector3(DesertCourse.CenterX(z) + (side == 0 ? -9 : 9),
                        DesertCourse.Height(z) + 0.065f, z);
                    uv[i * 2 + side] = new Vector2(side, z / DesertCourse.Length);
                }
                if (i == rows - 1) continue;
                int v = i * 2, t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            var mesh = new Mesh { name = "Continuous S sand road", vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, Art + "VisibleTrack.asset");
            var surface = new GameObject("Continuous packed sand | start to finish");
            surface.transform.SetParent(root.transform);
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            surface.AddComponent<MeshRenderer>().sharedMaterial = road;

            for (int i = 0; i < 130; i++)
            {
                float z0 = i * 2f, z1 = z0 + 2f;
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 a = DesertCourse.Center(z0) + Vector3.right * side * 9.65f;
                    Vector3 b = DesertCourse.Center(z1) + Vector3.right * side * 9.65f;
                    var curb = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    curb.name = "Sandstone track boundary";
                    curb.transform.SetParent(root.transform);
                    curb.transform.position = (a + b) * 0.5f + Vector3.up * 0.35f;
                    curb.transform.rotation = Quaternion.LookRotation(b - a);
                    curb.transform.localScale = new Vector3(0.55f, 0.7f, Vector3.Distance(a, b) + 0.06f);
                    curb.GetComponent<Renderer>().sharedMaterial = i % 4 < 2 ? pale : dark;
                    GameObjectUtility.SetStaticEditorFlags(curb, StaticEditorFlags.BatchingStatic);
                }
            }
            for (int z = 20; z < 250; z += 20)
            {
                var arrow = new Mesh { name = "Forward sand arrow" };
                var center = DesertCourse.Center(z) + Vector3.up * 0.085f;
                var rotation = Quaternion.LookRotation(DesertCourse.Center(z + 1) - DesertCourse.Center(z));
                arrow.vertices = new[] { center + rotation * new Vector3(-0.8f, 0, -0.6f),
                    center + rotation * new Vector3(0, 0, 1.5f), center + rotation * new Vector3(0.8f, 0, -0.6f) };
                arrow.triangles = new[] { 0, 1, 2 };
                arrow.RecalculateNormals(); arrow.RecalculateBounds();
                AssetDatabase.CreateAsset(arrow, Art + "TrackArrow" + z + ".asset");
                var marker = new GameObject("Route direction | " + z);
                marker.transform.SetParent(root.transform);
                marker.AddComponent<MeshFilter>().sharedMesh = arrow;
                marker.AddComponent<MeshRenderer>().sharedMaterial = paint;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        private static Material Material(string name, Color color)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.08f);
            AssetDatabase.CreateAsset(material, Art + name.Replace(" ", "") + ".mat");
            return material;
        }
    }
}
