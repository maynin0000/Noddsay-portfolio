using System.IO;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    public static class DesertVillagePolish
    {
        private const string Source = "Assets/PolyRonin/Desert Village/Prefabs/";
        private const string Art = "Assets/_Project/Art/Maps/DesertCarpet";
        private static Material villageMaterial;

        public static GameObject BuildVillage()
        {
            if (GameObject.Find("Desert village | settlements beside the road") != null)
                throw new System.InvalidOperationException("Village already placed; preserve scene edits.");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source + "House1.prefab")
                .GetComponentInChildren<Renderer>().sharedMaterial;
            villageMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Desert Village URP" };
            villageMaterial.SetTexture("_BaseMap", source.mainTexture);
            villageMaterial.SetColor("_BaseColor", source.color);
            villageMaterial.SetFloat("_Smoothness", 0.12f);
            AssetDatabase.CreateAsset(villageMaterial, Art + "/DesertVillage_URP.mat");
            var root = new GameObject("Desert village | settlements beside the road");
            root.transform.SetParent(GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform);
            int index = 0;
            foreach (float section in new[] { 27f, 123f, 224f })
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    for (int j = 0; j < 2; j++)
                    {
                        float z = section + j * 13;
                        if (section == 27f && j == 1) z = side < 0 ? 10f : 14f;
                        float x = DesertCourse.CenterX(z) + side * (23 + j * 4);
                        if (section == 123f && side > 0 && j == 1) x += 10f;
                        var house = Place("House" + (index++ % 6 + 1), new Vector3(x, 0, z),
                            4.3f + j * 1.1f, side < 0 ? 80 : -85, root.transform);
                        SeparateProps(house);
                        Place("Jar" + (index % 3 + 1), new Vector3(x - side * 4.5f, 0, z - 3), 0.9f, 0, root.transform);
                    }
                    float palmZ = section + 5;
                    Place("Palm", new Vector3(DesertCourse.CenterX(palmZ) + side * 15, 0, palmZ), 6f, section, root.transform);
                }
            }
            var ruin = Place("House5-Broken", new Vector3(DesertCourse.CenterX(174) - 27, 0, 174), 4, 30, root.transform);
            SeparateProps(ruin);
            AssetDatabase.SaveAssets();
            return root;
        }

        private static GameObject Place(string prefab, Vector3 position, float height, float yaw, Transform parent)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Source + prefab + ".prefab"));
            Undo.RegisterCreatedObjectUndo(instance, "Place desert village asset");
            instance.name = "Village | " + prefab;
            instance.transform.SetParent(parent);
            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
            {
                var materials = r.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = villageMaterial;
                r.sharedMaterials = materials;
            }
            var bounds = DesertImportedProps.BoundsOf(instance);
            instance.transform.localScale *= height / Mathf.Max(0.01f, bounds.size.y);
            bounds = DesertImportedProps.BoundsOf(instance);
            float side = Mathf.Sign(position.x - DesertCourse.CenterX(position.z));
            float shift = 0;
            for (float z = bounds.min.z; z <= bounds.max.z + 0.5f; z += 0.5f)
            {
                float edge = DesertCourse.CenterX(z) + side * (DesertCourse.HalfWidth + 3f);
                shift = Mathf.Max(shift, side > 0 ? edge - bounds.min.x : bounds.max.x - edge);
            }
            instance.transform.position += Vector3.right * side * shift;
            bounds = DesertImportedProps.BoundsOf(instance);
            float ground = float.PositiveInfinity;
            foreach (float x in new[] { bounds.min.x, bounds.center.x, bounds.max.x })
                foreach (float z in new[] { bounds.min.z, bounds.center.z, bounds.max.z })
                    ground = Mathf.Min(ground, DesertCourse.Ground(x, z));
            instance.transform.position += Vector3.up * (ground - bounds.min.y - 0.06f);
            foreach (var c in instance.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            return instance;
        }

        public static void SeparateProps(GameObject house)
        {
            Bounds area = DesertImportedProps.BoundsOf(house);
            area.Expand(1.4f);
            foreach (var t in Object.FindObjectsByType<Transform>())
            {
                if (!t.name.StartsWith("Desert asset | ")) continue;
                Bounds prop = DesertImportedProps.BoundsOf(t.gameObject);
                if (!area.Intersects(prop)) continue;
                Undo.RecordObject(t, "Give village scenery clearance");
                float side = Mathf.Sign(t.position.x - DesertCourse.CenterX(t.position.z));
                float move = side > 0 ? area.max.x - prop.min.x + 0.5f : area.min.x - prop.max.x - 0.5f;
                t.position += Vector3.right * move;
                var updated = DesertImportedProps.BoundsOf(t.gameObject);
                t.position += Vector3.up * (DesertCourse.Ground(updated.center.x, updated.center.z) - updated.min.y - 0.1f);
            }
        }

        public static void ImproveSand()
        {
            const int size = 1024;
            var albedo = new Texture2D(size, size, TextureFormat.RGB24, false);
            var normal = new Texture2D(size, size, TextureFormat.RGB24, false, true);
            var heights = new float[size * size];
            var colors = new Color[size * size];
            var normals = new Color[size * size];
            var random = new System.Random(3261103);
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float warp = Mathf.Sin(u * Mathf.PI * 2) * 2.5f + Mathf.Sin((u + v) * Mathf.PI * 4) * 0.6f;
                float ripple = Mathf.Sin(v * Mathf.PI * 32 + warp);
                float grain = (float)random.NextDouble() - 0.5f;
                float patch = Mathf.PerlinNoise(u * 7 + 4, v * 7 + 4) - 0.5f;
                heights[y * size + x] = ripple * 0.055f + grain * 0.045f;
                float value = 1f + patch * 0.09f + grain * 0.055f + ripple * 0.012f;
                colors[y * size + x] = new Color(0.82f * value, 0.67f * value, 0.44f * value);
            }
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float dx = heights[y * size + (x + size - 1) % size] - heights[y * size + (x + 1) % size];
                float dy = heights[(y + size - 1) % size * size + x] - heights[(y + 1) % size * size + x];
                Vector3 n = new Vector3(dx * 5f, dy * 5f, 1).normalized;
                normals[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f);
            }
            albedo.SetPixels(colors); albedo.Apply(); normal.SetPixels(normals); normal.Apply();
            string colorPath = Art + "/SandGrain_Albedo.png", normalPath = Art + "/SandGrain_Normal.png";
            File.WriteAllBytes(colorPath, albedo.EncodeToPNG()); File.WriteAllBytes(normalPath, normal.EncodeToPNG());
            Object.DestroyImmediate(albedo); Object.DestroyImmediate(normal);
            AssetDatabase.ImportAsset(colorPath); AssetDatabase.ImportAsset(normalPath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(normalPath);
            importer.textureType = TextureImporterType.NormalMap; importer.SaveAndReimport();
            var material = AssetDatabase.LoadAssetAtPath<Material>(Art + "/Golden ripple sand.mat");
            Undo.RecordObject(material, "Natural sand material");
            material.SetColor("_BaseColor", new Color(0.94f, 0.94f, 0.94f));
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath));
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            material.SetFloat("_BumpScale", 0.4f); material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_Smoothness", 0.08f); material.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(material); AssetDatabase.SaveAssets();
        }
    }
}
