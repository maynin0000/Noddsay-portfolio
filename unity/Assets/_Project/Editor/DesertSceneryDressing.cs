using System.Collections.Generic;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    public static class DesertSceneryDressing
    {
        private static readonly List<Bounds> Landmarks = new List<Bounds>();
        private const string Synty = "Assets/Synty/PolygonNatureBiomes/PNB_Tropical_Jungle/Prefabs/";

        public static GameObject Apply()
        {
            if (GameObject.Find("Desert dressing | layered oasis borders") != null)
                throw new System.InvalidOperationException("Dressing already exists; preserve scene edits.");
            Landmarks.Clear();
            var sceneTransforms = Object.FindObjectsByType<Transform>();
            foreach (var t in sceneTransforms)
                if (t.name.StartsWith("Village | House") || t.name == "Guardian sphinx"
                    || t.name == "Great stepped pyramid" || t.name == "Ancient sandstone column"
                    || t.name == "Inscribed obelisk")
                {
                    var area = DesertImportedProps.BoundsOf(t.gameObject);
                    area.Expand(1.5f);
                    Landmarks.Add(area);
                }
            foreach (var t in sceneTransforms)
            {
                bool cactus = t.name.StartsWith("Desert asset | SM_") && t.name.ToLower().Contains("cactus");
                if (!cactus && t.name != "Village | Palm") continue;
                Undo.RecordObject(t, "Enlarge desert vegetation");
                Vector3 position = t.position, scale = t.localScale;
                float oldHeight = DesertImportedProps.BoundsOf(t.gameObject).size.y;
                float height = cactus ? Mathf.Clamp(oldHeight * 1.8f, 4.5f, 11f) : 12f;
                t.localScale *= height / oldHeight;
                if (!Fit(t.gameObject, position)) { t.localScale = scale; t.position = position; }
            }

            var root = new GameObject("Desert dressing | layered oasis borders");
            root.transform.SetParent(GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform);
            var random = new System.Random(311103);
            for (int i = 0; i < 23; i++) foreach (float side in new[] { -1f, 1f })
            {
                float z = 4 + i * 11.5f;
                float x = DesertCourse.CenterX(z);
                CreateProp(true, new Vector3(x + side * 15, 0, z), 7.5f + (float)random.NextDouble() * 3f, root.transform);
                for (int j = 0; j < 2; j++)
                {
                    float sz = z + 2.5f + j * 2.7f;
                    CreateProp(true, new Vector3(DesertCourse.CenterX(sz) + side * (18 + j * 3), 0, sz),
                        3.2f + (float)random.NextDouble() * 2.3f, root.transform);
                    float rz = z - 2 + j * 4;
                    CreateProp(false, new Vector3(DesertCourse.CenterX(rz) + side * (12 + j * 5), 0, rz),
                        1.2f + (float)random.NextDouble() * 1.6f, root.transform);
                }
                for (int j = 0; j < 3; j++)
                {
                    float sz = z - 2 + j * 2.4f;
                    CreatePlant("SM_Env_Bush_Palm_0" + (j % 2 + 1),
                        new Vector3(DesertCourse.CenterX(sz) + side * (11.5f + j * 2.5f), 0, sz),
                        1.1f + (float)random.NextDouble() * 1.1f, root.transform);
                }
                if (i % 2 == 0)
                    CreatePlant(i % 4 == 0 ? "SM_Env_Tree_Palm_01" : "SM_Env_Tree_Palm_03",
                        new Vector3(x + side * 18, 0, z + 1.5f), 11 + (float)random.NextDouble() * 3, root.transform);
            }
            EditorSceneManager.MarkSceneDirty(root.scene);
            EditorSceneManager.SaveScene(root.scene);
            return root;
        }

        private static void CreateProp(bool cactus, Vector3 position, float height, Transform parent)
        {
            var g = DesertImportedProps.Create(cactus, position, height, parent);
            if (!Fit(g, position)) Object.DestroyImmediate(g);
        }

        private static void CreatePlant(string asset, Vector3 position, float height, Transform parent)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Synty + asset + ".prefab");
            var g = (GameObject)PrefabUtility.InstantiatePrefab(source);
            g.name = "Oasis layer | " + asset;
            g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(position, Quaternion.Euler(0, position.z * 13, 0));
            g.transform.localScale *= height / DesertImportedProps.BoundsOf(g).size.y;
            foreach (var c in g.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            if (!Fit(g, position)) Object.DestroyImmediate(g);
        }

        private static bool Fit(GameObject g, Vector3 desired)
        {
            float side = Mathf.Sign(desired.x - DesertCourse.CenterX(desired.z));
            float offset = Mathf.Abs(desired.x - DesertCourse.CenterX(desired.z));
            for (int attempt = 0; attempt < 9; attempt++)
            {
                float z = desired.z + (attempt < 5 ? (attempt % 2 == 0 ? 1 : -1) * ((attempt + 1) / 2) * 5 : 0);
                float x = DesertCourse.CenterX(z) + side * (offset + (attempt >= 5 ? (attempt - 4) * 5 : 0));
                g.transform.position = new Vector3(x, 0, z);
                Bounds b = DesertImportedProps.BoundsOf(g);
                float correction = 0;
                for (float sz = b.min.z; sz <= b.max.z + 0.5f; sz += 0.5f)
                {
                    float edge = DesertCourse.CenterX(sz) + side * (DesertCourse.HalfWidth + 1.5f);
                    correction = Mathf.Max(correction, side > 0 ? edge - b.min.x : b.max.x - edge);
                }
                g.transform.position += Vector3.right * side * correction;
                b = DesertImportedProps.BoundsOf(g);
                float height = b.size.y;
                float y = DesertCourse.Ground(b.center.x, b.center.z);
                g.transform.position += Vector3.up * (y - b.min.y - height * 0.04f);
                b = DesertImportedProps.BoundsOf(g);
                bool clear = true;
                foreach (var landmark in Landmarks) if (landmark.Intersects(b)) { clear = false; break; }
                if (clear) return true;
            }
            return false;
        }
    }
}
