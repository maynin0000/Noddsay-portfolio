using System;
using System.IO;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Restores the approved Blender assets without regenerating superseded designs.</summary>
    public static class ItemAssetBuilder
    {
        public const string PrefabFolder = "Assets/_Project/Prefabs/Items";
        /// <summary>Visual scale of the 2.35 m mystery box export (2.1 m shown): boxes 3 m apart in a gate clear each other while spinning.</summary>
        public const float MysteryBoxVisualScale = .9f;
        public const string MaterialFolder = "Assets/_Project/Art/Materials/Items";
        public const string SpriteFolder = "Assets/_Project/Art/UI/Items";
        public static readonly string[] ModelNames = { "MysteryItemBox", "WingsPickup", "SirenPickup", "LightningArrowPickup" };
        private static readonly string[] IconNames = { "item-wings", "item-siren", "item-lightning-arrow" };

        [MenuItem("noddsay/Items/Rebuild Item Asset Library")]
        public static void BuildAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode before rebuilding items.");
            if (!ItemBlenderBridge.HasNativeLibrary)
                throw new InvalidOperationException("The final item manifest or FBX library is missing. Restore SourceArt/Items and run tools/Items/promote_final_items.py.");
            EnsureFolder(PrefabFolder); EnsureFolder(MaterialFolder); EnsureFolder(SpriteFolder);
            EnsureNativePrefabRoots();
            ItemBlenderBridge.ApplyImportedModels();
            ItemPickupVfxBuilder.BindPickupEffect();
            ConfigureIcons(); AssetDatabase.SaveAssets(); VerifyAssets();
            Debug.Log("REFERENCE_ITEMS_READY: four approved Blender models restored from their saved FBX library.");
        }

        private static void EnsureNativePrefabRoots()
        {
            foreach (string name in ModelNames)
            {
                string path = PrefabFolder + "/" + name + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) continue;
                // Bootstrap only absent roots. Existing gameplay components and settings
                // are retained when the native library is rebuilt or reimported.
                var root = new GameObject(name);
                try
                {
                    new GameObject("Visual").transform.SetParent(root.transform, false);
                    if (name == "MysteryItemBox")
                    {
                        var trigger = root.AddComponent<SphereCollider>();
                        trigger.isTrigger = true; trigger.radius = ItemPickupBox.TriggerRadius;
                        root.AddComponent<ItemPickupBox>();
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { Object.DestroyImmediate(root); }
            }
        }

        private static void ConfigureIcons()
        {
            foreach (string name in IconNames)
            {
                string path = SpriteFolder + "/" + name + ".png";
                if (!File.Exists(path)) throw new InvalidOperationException("Missing icon: " + path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                if (importer.textureType == TextureImporterType.Sprite && importer.alphaIsTransparency) continue;
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 512; importer.alphaIsTransparency = true; importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed; importer.SaveAndReimport();
            }
        }

        [MenuItem("noddsay/Items/Validate Item Asset Library")]
        public static void VerifyAssets()
        {
            foreach (string name in ModelNames)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/" + name + ".prefab");
                if (prefab == null || prefab.GetComponentsInChildren<MeshFilter>().Length == 0) throw new InvalidOperationException("Invalid model: " + name);
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>())
                    if (mf.sharedMesh == null || mf.sharedMesh.vertexCount == 0 || !EditorUtility.IsPersistent(mf.sharedMesh)) throw new InvalidOperationException("Mesh is not saved: " + name);
            }
            foreach (string name in IconNames)
                if (AssetDatabase.LoadAssetAtPath<Sprite>(SpriteFolder + "/" + name + ".png") == null) throw new InvalidOperationException("Invalid sprite: " + name);
            Material glow = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Ref_LemonGlow.mat");
            Material glass = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Ref_ClearAquaGlass.mat");
            if (glow == null || !glow.IsKeywordEnabled("_EMISSION")) throw new InvalidOperationException("Item glow was disabled during material import.");
            if (glass == null || glass.GetFloat("_Surface") != 1f || glass.GetFloat("_ZWrite") != 0f)
                throw new InvalidOperationException("Item glass is not configured as transparent.");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent); AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
