using System.Collections.Generic;
using System.IO;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    public static class DesertEightBuilder
    {
        private const string Art = "Assets/_Project/Art/Maps/DesertCarpet/Eight/";

        private static Bounds BoundsOf(GameObject g)
        {
            var renderers = g.GetComponentsInChildren<Renderer>(true);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        private static bool RoadClear(Bounds b, float margin = 2f)
        {
            for (int i = 0; i < DesertLoopCourse.Samples; i += 2)
            {
                var p = DesertLoopCourse.Points[i];
                float dx = Mathf.Max(b.min.x - p.x, 0, p.x - b.max.x);
                float dz = Mathf.Max(b.min.z - p.z, 0, p.z - b.max.z);
                float clearance = DesertLoopCourse.Width(DesertLoopCourse.Distances[i]) + margin;
                if (dx * dx + dz * dz < clearance * clearance) return false;
            }
            return true;
        }

        private static void GroundObject(Transform t)
        {
            var b = BoundsOf(t.gameObject);
            t.position += Vector3.up * (DesertLoopCourse.Ground(b.center.x, b.center.z) - b.min.y - 0.1f);
        }

        public static Mesh Ribbon(int edge)
        {
            int count = DesertLoopCourse.Samples;
            var vertices = new Vector3[(count + 1) * 4];
            var uv = new Vector2[vertices.Length];
            var tops = new List<int>();
            var sides = new List<int>();
            for (int i = 0; i <= count; i++)
            {
                float s = DesertLoopCourse.Distances[i];
                float width = DesertLoopCourse.Width(s);
                float left = edge == 0 ? -width : edge * width - 0.35f;
                float right = edge == 0 ? width : edge * width + 0.35f;
                float top = edge == 0 ? 0.045f : 0.75f;
                float bottom = edge == 0 ? -1f : 0;
                var p = DesertLoopCourse.Points[i];
                var normal = DesertLoopCourse.Right(s);
                int v = i * 4;
                vertices[v] = p + normal * left + Vector3.up * top;
                vertices[v + 1] = p + normal * right + Vector3.up * top;
                vertices[v + 2] = p + normal * left + Vector3.up * bottom;
                vertices[v + 3] = p + normal * right + Vector3.up * bottom;
                for (int k = 0; k < 4; k++) uv[v + k] = new Vector2((k % 2), s / 20f);
                if (i == count) continue;
                tops.AddRange(new[] { v, v + 4, v + 1, v + 1, v + 4, v + 5 });
                sides.AddRange(new[] { v + 2, v + 3, v + 6, v + 3, v + 7, v + 6,
                    v, v + 2, v + 4, v + 2, v + 6, v + 4,
                    v + 1, v + 5, v + 3, v + 3, v + 5, v + 7 });
            }
            var mesh = new Mesh { name = edge == 0 ? "Eight road and bridge" : "Eight sandstone parapet", vertices = vertices, uv = uv, subMeshCount = 2 };
            mesh.SetTriangles(tops, 0); mesh.SetTriangles(sides, 1);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static GameObject MeshObject(string name, Mesh mesh, Material top, Material side, Transform root)
        {
            AssetDatabase.CreateAsset(mesh, Art + name + ".asset");
            var go = new GameObject(name);
            go.transform.SetParent(root);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { top, side };
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        public static void Apply()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (EditorApplication.isPlaying || !scene.path.EndsWith("DesertCarpetSandbox.unity"))
                throw new System.InvalidOperationException("Open desert scene outside Play mode.");
            if (GameObject.Find("Desert | grade separated figure eight"))
                throw new System.InvalidOperationException("Eight course already built.");
            Directory.CreateDirectory(Art);
            AssetDatabase.Refresh();
            var world = GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform;
            var roots = new List<Transform>();
            foreach (Transform t in world)
            {
                if (t.name.Contains("cloud") || t.name == "Sand road and sculpted dunes" || t.name == "Distant sand horizon"
                    || t.name.StartsWith("START") || t.name.StartsWith("FINISH") || t.name.StartsWith("Sphinx |")
                    || t.name.StartsWith("Desert track |") || t.name.StartsWith("Desert course |")) continue;
                if (t.name.StartsWith("Desert dressing |") || t.name.StartsWith("Desert village |"))
                { foreach (Transform child in t) roots.Add(child); }
                else if (t.GetComponentsInChildren<Renderer>(true).Length > 0) roots.Add(t);
            }
            int pyramid = 0;
            foreach (var t in roots)
            {
                Undo.RecordObject(t, "Move desert scenery around eight course");
                var before = BoundsOf(t.gameObject);
                bool columnPart = t.name.Contains("Column") || t.name.Contains("column")
                    || t.name.Contains("obelisk") || t.name == "Lapis inscription";
                float altitude = columnPart ? Mathf.Max(0,
                    before.min.y - DesertCourse.Ground(before.center.x, before.center.z)) : 0;
                if (t.name == "Imported pyramid temple")
                {
                    float x = pyramid % 2 == 0 ? -128 : 128;
                    float z = pyramid < 2 ? 205 : 55;
                    var b = BoundsOf(t.gameObject);
                    t.position += new Vector3(x - b.center.x, 0, z - b.center.z);
                    pyramid++;
                }
                else
                {
                    var old = t.position;
                    float s = Mathf.Repeat((old.z - 8) / 252f, 1f) * DesertLoopCourse.Length;
                    float offset = old.x - DesertCourse.CenterX(old.z);
                    if (Mathf.Abs(offset) < 14) offset = Mathf.Sign(offset == 0 ? 1 : offset) * 14;
                    t.position = DesertLoopCourse.At(s) + DesertLoopCourse.Right(s) * offset;
                    Vector3 direction = DesertLoopCourse.Right(s) * Mathf.Sign(offset);
                    for (int k = 0; k < 70 && !RoadClear(BoundsOf(t.gameObject)); k++) t.position += direction * 3;
                }
                GroundObject(t);
                t.position += Vector3.up * altitude;
            }
            foreach (var name in new[] { "Desert track | visible S road", "Desert course | broad S curves", "FINISH | temple of the sun" })
            {
                var old = GameObject.Find(name);
                if (old) { Undo.RecordObject(old, "Retire old S road"); old.SetActive(false); }
            }
            var root = new GameObject("Desert | grade separated figure eight");
            Undo.RegisterCreatedObjectUndo(root, "Build eight course");
            root.transform.SetParent(world);
            var sand = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Maps/DesertCarpet/PackedTrackSand.mat");
            var stone = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Maps/DesertCarpet/SphinxStationStone.mat");
            var blue = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Maps/DesertCarpet/SphinxStationLapis.mat");
            MeshObject("Eight road deck", Ribbon(0), sand, stone, root.transform);
            MeshObject("Eight left parapet", Ribbon(-1), stone, stone, root.transform);
            MeshObject("Eight right parapet", Ribbon(1), stone, stone, root.transform);

            var ground = GameObject.Find("Sand road and sculpted dunes");
            var oldMesh = ground.GetComponent<MeshFilter>().sharedMesh;
            var terrain = Object.Instantiate(oldMesh);
            terrain.name = "Eight dunes and underpass valley";
            var vertices = terrain.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i].y = DesertLoopCourse.Ground(vertices[i].x, vertices[i].z);
            terrain.vertices = vertices; terrain.RecalculateNormals(); terrain.RecalculateBounds();
            AssetDatabase.CreateAsset(terrain, Art + "EightDunes.asset");
            Undo.RecordObject(ground.GetComponent<MeshFilter>(), "Eight terrain");
            ground.GetComponent<MeshFilter>().sharedMesh = terrain;
            Undo.RecordObject(ground.GetComponent<MeshCollider>(), "Eight terrain collision");
            ground.GetComponent<MeshCollider>().sharedMesh = terrain;

            for (float s = 15; s < DesertLoopCourse.Length; s += 25)
            {
                var p = DesertLoopCourse.At(s);
                var forward = DesertLoopCourse.Tangent(s);
                var right = DesertLoopCourse.Right(s);
                var mesh = new Mesh { name = "Eight forward arrow" };
                bool plaza = Mathf.Abs(s - DesertLoopCourse.SphinxDistance) < 16;
                var v = new List<Vector3>(); var indices = new List<int>();
                foreach (float offset in plaza ? new[] { -10f, 10f } : new[] { 0f })
                {
                    var q = p + right * offset + Vector3.up * 0.075f;
                    int n = v.Count;
                    v.Add(q - forward * 0.8f - right * 0.8f); v.Add(q + forward * 1.8f); v.Add(q - forward * 0.8f + right * 0.8f);
                    indices.AddRange(new[] { n, n + 1, n + 2 });
                }
                mesh.vertices = v.ToArray(); mesh.triangles = indices.ToArray(); mesh.RecalculateNormals();
                AssetDatabase.CreateAsset(mesh, Art + "Arrow" + Mathf.RoundToInt(s) + ".asset");
                var marker = new GameObject("Eight route arrow"); marker.transform.SetParent(root.transform);
                marker.AddComponent<MeshFilter>().sharedMesh = mesh; marker.AddComponent<MeshRenderer>().sharedMaterial = blue;
            }
            // Supports stay outside both lanes. The actual crossing remains completely open below.
            for (float s = 0; s < DesertLoopCourse.Length; s += 12)
            {
                var p = DesertLoopCourse.At(s);
                if (p.y < 12 || new Vector2(p.x, p.z - 130).magnitude < 26) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    var q = p + DesertLoopCourse.Right(s) * side * 11;
                    var bounds = new Bounds(q, new Vector3(2, 1, 2));
                    if (!RoadClear(bounds, 0)) continue;
                    float bottom = DesertLoopCourse.Ground(q.x, q.z) - 0.1f;
                    float height = p.y - 1 - bottom;
                    if (height < 1) continue;
                    var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pillar.name = "Bridge sandstone pier"; pillar.transform.SetParent(root.transform);
                    pillar.transform.position = new Vector3(q.x, bottom + height * 0.5f, q.z);
                    pillar.transform.localScale = new Vector3(2, height, 2);
                    pillar.GetComponent<Renderer>().sharedMaterial = stone;
                }
            }
            PlaceSphinx();
            var gate = GameObject.Find("START | valley of the sun");
            if (gate)
            {
                Undo.RecordObject(gate.transform, "Loop start finish gate");
                gate.transform.rotation = Quaternion.LookRotation(DesertLoopCourse.Tangent(0));
                var b = BoundsOf(gate);
                var p = DesertLoopCourse.At(0);
                gate.transform.position += new Vector3(p.x - b.center.x, p.y + 10 - b.min.y, p.z - b.center.z);
                foreach (int side in new[] { -1, 1 })
                {
                    var column = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    column.name = "Eight start gate column"; column.transform.SetParent(root.transform);
                    column.transform.position = p + DesertLoopCourse.Right(0) * side * 10.5f + Vector3.up * 5;
                    column.transform.localScale = new Vector3(2, 5, 2);
                    column.GetComponent<Renderer>().sharedMaterial = stone;
                }
            }
            var carpet = Object.FindAnyObjectByType<DesertCarpetController>();
            Undo.RecordObject(carpet, "Enable eight course");
            Undo.RecordObject(carpet.transform, "Eight course start");
            carpet.figureEight = true;
            carpet.transform.SetPositionAndRotation(DesertLoopCourse.At(0) + Vector3.up * 0.8f,
                Quaternion.LookRotation(DesertLoopCourse.Tangent(0)));
            var cam = Camera.main;
            Undo.RecordObject(cam.transform, "Eight starting camera");
            var f = carpet.transform.forward;
            cam.transform.position = carpet.transform.position - f * 9.5f + Vector3.up * 4.6f;
            cam.transform.LookAt(carpet.transform.position + f * 8 + Vector3.up * 0.6f);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        }

        private static void PlaceSphinx()
        {
            float s = DesertLoopCourse.SphinxDistance;
            var p = DesertLoopCourse.At(s);
            var forward = DesertLoopCourse.Tangent(s);
            var statue = GameObject.Find("Imported Egyptian sphinx");
            Undo.RecordObject(statue.transform, "Sphinx plaza in eight course");
            statue.transform.rotation = Quaternion.LookRotation(-forward) * Quaternion.Euler(-90, 0, 0);
            var b = BoundsOf(statue);
            statue.transform.position += new Vector3(p.x - b.center.x, p.y + 0.7f - b.min.y, p.z - b.center.z);
            var dais = GameObject.Find("Sphinx quiz dais"); var trim = GameObject.Find("Lapis base trim");
            foreach (var g in new[] { dais, trim }) Undo.RecordObject(g.transform, "Sphinx plaza base");
            dais.transform.SetPositionAndRotation(p + Vector3.up * 0.35f, Quaternion.LookRotation(forward));
            trim.transform.SetPositionAndRotation(p + Vector3.up * 0.59f, Quaternion.LookRotation(forward));
            var station = GameObject.Find("Sphinx | quiz encounter");
            foreach (Transform child in station.transform)
                if (child.name.StartsWith("Quiz approach |")) { Undo.RecordObject(child.gameObject, "Retire old quiz markings"); child.gameObject.SetActive(false); }
        }
    }
}
