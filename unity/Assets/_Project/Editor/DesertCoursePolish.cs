using System.Collections.Generic;
using System.IO;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    public static class DesertCoursePolish
    {
        private static float OldCenter(float z) => Mathf.Sin(z / 38f) * 10f + Mathf.Sin(z / 85f) * 12f;
        private static float OldGround(float x, float z)
        {
            float edge = Mathf.SmoothStep(0, 1, (Mathf.Abs(x - OldCenter(z)) - 9) / 18);
            return DesertCourse.Height(z) + edge * ((Mathf.Sin(x * 0.035f + z * 0.025f) + 1) * 3
                + Mathf.PerlinNoise(x * 0.027f + 10, z * 0.022f + 10) * 7);
        }

        public static void Apply()
        {
            if (GameObject.Find("Desert course | broad S curves") != null)
                throw new System.InvalidOperationException("Curved course already applied.");
            var world = GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform;
            var objects = new List<Transform>();
            foreach (Transform child in world)
            {
                if (child.name == "Sand road and sculpted dunes" || child.name == "Distant sand horizon"
                    || child.name == "Distant soft cloud") continue;
                if (child.name.StartsWith("Desert village |") || child.name.StartsWith("Desert dressing |")
                    || child.name.StartsWith("START |") || child.name.StartsWith("FINISH |"))
                { foreach (Transform part in child) objects.Add(part); }
                else objects.Add(child);
            }
            var cacti = new List<GameObject>();
            foreach (var t in objects)
            {
                Undo.RecordObject(t, "Follow new desert curves");
                Vector3 p = t.position;
                float oldY = OldGround(p.x, p.z);
                p.x += DesertCourse.CenterX(p.z) - OldCenter(p.z);
                p.y += DesertCourse.Ground(p.x, p.z) - oldY;
                t.position = p;
                if (t.name.StartsWith("Desert asset | SM_") && t.name.ToLower().Contains("cactus")) cacti.Add(t.gameObject);
                if (t.GetComponentsInChildren<Renderer>(true).Length == 0) continue;
                Bounds b = DesertImportedProps.BoundsOf(t.gameObject);
                if (t.name == "Great stepped pyramid" || t.name == "Guardian sphinx" || t.name.StartsWith("Village | House"))
                {
                    float side = Mathf.Sign(p.x - DesertCourse.CenterX(p.z)), shift = 0;
                    for (float z = b.min.z; z <= b.max.z + 1; z += 1)
                    {
                        float edge = DesertCourse.CenterX(z) + side * 13;
                        shift = Mathf.Max(shift, side > 0 ? edge - b.min.x : b.max.x - edge);
                    }
                    t.position += Vector3.right * side * shift;
                    b = DesertImportedProps.BoundsOf(t.gameObject);
                    t.position += Vector3.up * (DesertCourse.Ground(b.center.x, b.center.z) - b.min.y - 0.15f);
                }
            }
            cacti.Sort((a, b) => a.transform.position.z.CompareTo(b.transform.position.z));
            for (int i = 0; i < cacti.Count; i++)
            {
                Undo.RecordObject(cacti[i], "Thin cactus clusters");
                bool keep = (i + 1) * 70 / cacti.Count > i * 70 / cacti.Count;
                cacti[i].SetActive(keep);
            }
            ClearRoadShoulders();
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Maps/DesertCarpet/DesertDunes.asset");
            Undo.RecordObject(mesh, "Sculpt broad desert curves");
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i].y = DesertCourse.Ground(vertices[i].x, vertices[i].z);
            mesh.vertices = vertices; mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
            var ground = GameObject.Find("Sand road and sculpted dunes").GetComponent<MeshCollider>();
            ground.sharedMesh = null; ground.sharedMesh = mesh;
            var carpet = Object.FindAnyObjectByType<DesertCarpetController>();
            carpet.transform.position = DesertCourse.Center(8) + Vector3.up * 0.8f;
            if (!carpet.GetComponent<DesertMiniMap>()) Undo.AddComponent<DesertMiniMap>(carpet.gameObject);
            var marker = new GameObject("Desert course | broad S curves"); marker.transform.SetParent(world);
            Undo.RegisterCreatedObjectUndo(marker, "Mark curved course migration");
            var map = DesertMiniMap.CreateMap(512, 1256);
            File.WriteAllBytes("output/desert/desert-course-map.png", map.EncodeToPNG()); Object.DestroyImmediate(map);
            EditorSceneManager.MarkSceneDirty(world.gameObject.scene);
            EditorSceneManager.SaveScene(world.gameObject.scene); AssetDatabase.SaveAssets();
            Debug.Log("DESERT_CURVES_READY cactus=70 minimap=true");
        }

        public static void ClearRoadShoulders()
        {
            foreach (var t in Object.FindObjectsByType<Transform>())
            {
                if (!t.name.StartsWith("Desert asset |") && !t.name.StartsWith("Oasis layer |")
                    && !t.name.StartsWith("Village |")) continue;
                Bounds bounds = DesertImportedProps.BoundsOf(t.gameObject);
                float side = Mathf.Sign(t.position.x - DesertCourse.CenterX(t.position.z));
                float margin = t.name.StartsWith("Village |") ? 3 : 1.5f, shift = 0;
                for (float z = bounds.min.z; z <= bounds.max.z + 0.5f; z += 0.5f)
                {
                    float edge = DesertCourse.CenterX(z) + side * (9 + margin);
                    shift = Mathf.Max(shift, side > 0 ? edge - bounds.min.x : bounds.max.x - edge);
                }
                if (shift <= 0) continue;
                Undo.RecordObject(t, "Clear curved road shoulders");
                float oldY = DesertCourse.Ground(bounds.center.x, bounds.center.z);
                t.position += Vector3.right * side * shift;
                Bounds next = DesertImportedProps.BoundsOf(t.gameObject);
                t.position += Vector3.up * (DesertCourse.Ground(next.center.x, next.center.z) - oldY);
            }
            foreach (var t in Object.FindObjectsByType<Transform>())
                if (t.name.StartsWith("Village | House")) DesertVillagePolish.SeparateProps(t.gameObject);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        }
    }
}
