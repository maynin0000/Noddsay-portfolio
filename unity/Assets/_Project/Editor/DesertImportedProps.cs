using Noddsay.Desert;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Editor
{
    public static class DesertImportedProps
    {
        private const string Source = "Assets/GameReady3D/Stylized_Rocks_and Cactus/Built-in/Prefabs/";
        private const string Materials = "Assets/_Project/Art/Maps/DesertCarpet/ImportedProps";

        public static GameObject Create(bool cactus, Vector3 position, float height, Transform parent)
        {
            int seed = Mathf.Abs(Mathf.RoundToInt(position.z * 3f + position.x * 7f));
            string asset = cactus ? (seed % 2 == 0 ? "SM_cactus" : "SM_Cactus_2") : "SM_Rock_" + (seed % 5 + 1);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Source + asset + ".prefab");
            if (prefab == null) throw new System.InvalidOperationException("Missing imported desert prefab: " + asset);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = "Desert asset | " + asset;
            instance.transform.SetParent(parent, false);
            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0, seed % 360, 0));
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = ConvertMaterial(materials[i]);
                renderer.sharedMaterials = materials;
            }
            Bounds bounds = BoundsOf(instance);
            instance.transform.localScale *= height / Mathf.Max(0.01f, bounds.size.y);
            bounds = BoundsOf(instance);
            float side = Mathf.Sign(position.x - DesertCourse.CenterX(position.z));
            float correction = 0;
            for (float z = bounds.min.z; z <= bounds.max.z + 0.5f; z += 0.5f)
            {
                float edge = DesertCourse.CenterX(z) + side * (DesertCourse.HalfWidth + 1.5f);
                correction = Mathf.Max(correction, side > 0 ? edge - bounds.min.x : bounds.max.x - edge);
            }
            instance.transform.position += Vector3.right * side * correction;
            bounds = BoundsOf(instance);
            float surface = DesertCourse.Ground(bounds.center.x, bounds.center.z);
            instance.transform.position += Vector3.up * (surface - bounds.min.y - height * 0.06f);
            foreach (var collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            return instance;
        }

        public static Bounds BoundsOf(GameObject instance)
        {
            var renderers = instance.GetComponentsInChildren<Renderer>(true);
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static Material ConvertMaterial(Material original)
        {
            string path = Materials + "/" + original.name + "_URP.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            if (!AssetDatabase.IsValidFolder(Materials))
                AssetDatabase.CreateFolder("Assets/_Project/Art/Maps/DesertCarpet", "ImportedProps");
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = original.name + "_URP" };
            material.SetColor("_BaseColor", original.color);
            material.SetTexture("_BaseMap", original.mainTexture);
            material.SetTextureScale("_BaseMap", original.mainTextureScale);
            material.SetTextureOffset("_BaseMap", original.mainTextureOffset);
            material.SetFloat("_Smoothness", 0.22f);
            if (original.HasProperty("_BumpMap") && original.GetTexture("_BumpMap") != null)
            {
                material.SetTexture("_BumpMap", original.GetTexture("_BumpMap"));
                material.EnableKeyword("_NORMALMAP");
            }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
