using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using Noddsay.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Noddsay.Editor
{
    /// <summary>Applies the approved library, checks scene bindings, and renders its real Unity prefabs.</summary>
    public static class ItemFinalAssetInstaller
    {
        private const string Cache = "Assets/_Project/Art/Models/Items/Blender/UnityMeshes/";
        private static double renderDeadline;
        private static string reportPath;

        [Serializable] private sealed class ModelReport
        {
            public string name, prefabGuid;
            public int triangles, meshParts;
            public Vector3 size;
            public string[] materials, textures;
        }
        [Serializable] private sealed class Report
        {
            public ModelReport[] models;
            public int routeBoxes, pickupZones, inventoryCapacity;
            public string[] removedUnusedAssets;
            public string unityVersion, preview;
        }

        [MenuItem("noddsay/Items/Apply Final Item Library and Verify %#F8")]
        public static void Apply()
        {
            string manifest = Path.GetFullPath("SourceArt/Items/reference-items-final.import.json");
            if (!File.Exists(manifest)) throw new FileNotFoundException("Publish the approved FBX library first.", manifest);
            var source = JsonUtility.FromJson<ItemBlenderBridge.Bundle>(File.ReadAllText(manifest));
            var roots = new Dictionary<string, string>();
            foreach (string name in ItemAssetBuilder.ModelNames)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ItemAssetBuilder.PrefabFolder + "/" + name + ".prefab");
                if (prefab != null) roots[name] = RootSettings(prefab);
            }
            ItemAssetBuilder.BuildAll();
            ItemGameplayChecks.Run();
            var models = new List<ModelReport>();
            foreach (var item in source.items)
            {
                string path = ItemAssetBuilder.PrefabFolder + "/" + item.name + ".prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (roots.TryGetValue(item.name, out string previous) && previous != RootSettings(prefab))
                    throw new InvalidOperationException("Gameplay root settings changed: " + item.name);
                var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
                if (!new HashSet<string>(filters.Select(f => f.name)).SetEquals(item.parts.Select(p => p.name)))
                    throw new InvalidOperationException("Prefab still contains an older model part: " + item.name);
                var mats = prefab.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).Distinct().ToArray();
                if (mats.Any(m => m == null || m.shader == null || !m.shader.isSupported))
                    throw new InvalidOperationException("Unsupported or missing item material: " + item.name);
                foreach (var surface in source.materials.Where(s => !string.IsNullOrEmpty(s.baseMap) && mats.Any(m => m.name == s.name)))
                {
                    Material material = mats.First(m => m.name == surface.name);
                    if (AssetDatabase.GetAssetPath(material.GetTexture("_BaseMap")) != surface.baseMap)
                        throw new InvalidOperationException("Missing approved UV texture: " + surface.name);
                    foreach (var filter in filters.Where(f => f.GetComponent<Renderer>().sharedMaterials.Contains(material)))
                        if (filter.sharedMesh.uv.Length != filter.sharedMesh.vertexCount)
                            throw new InvalidOperationException("Missing UVs: " + filter.name);
                }
                var bounds = filters[0].sharedMesh.bounds;
                foreach (var filter in filters.Skip(1)) bounds.Encapsulate(filter.sharedMesh.bounds);
                models.Add(new ModelReport
                {
                    name = item.name, prefabGuid = AssetDatabase.AssetPathToGUID(path), meshParts = filters.Length,
                    triangles = filters.Sum(f => f.sharedMesh.triangles.Length / 3), size = bounds.size,
                    materials = mats.Select(m => m.name).OrderBy(n => n).ToArray(),
                    textures = mats.Where(m => m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null)
                        .Select(m => AssetDatabase.GetAssetPath(m.GetTexture("_BaseMap"))).Distinct().ToArray()
                });
            }
            var report = new Report { models = models.ToArray(), unityVersion = Application.unityVersion };
            VerifyCourse(report);
            ItemModelPreview.BuildShowcase();
            report.removedUnusedAssets = RemoveUnusedItemAssets();
            AssetDatabase.SaveAssets();
            report.preview = ItemModelPreview.Render();
            reportPath = Path.GetFullPath("Artifacts/ItemPreview/final-items-unity-report.json");
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            Debug.Log("FINAL_ITEM_LIBRARY_VERIFIED " + reportPath);
        }

        private static string RootSettings(GameObject prefab) => string.Join("\n",
            prefab.GetComponents<Component>().Where(c => !(c is Transform))
                .Select(c => c.GetType().FullName + ":" + EditorJsonUtility.ToJson(c)));

        private static void VerifyCourse(Report report)
        {
            string path = TropicalRiverSandboxBuilder.ScenePath;
            Scene scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var boxes = roots.SelectMany(r => r.GetComponentsInChildren<ItemPickupBox>(true)).ToArray();
                report.routeBoxes = boxes.Length;
                report.pickupZones = roots.Sum(r => r.GetComponentsInChildren<ItemPickupZone>(true).Length);
                if (boxes.Length == 0 || report.pickupZones == 0) throw new InvalidOperationException("Course has no item pickups/zones.");
                string boxPath = ItemAssetBuilder.PrefabFolder + "/MysteryItemBox.prefab";
                foreach (var box in boxes)
                {
                    if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(box.gameObject) != boxPath ||
                        box.GetComponentInParent<ItemPickupZone>() == null || !box.GetComponent<SphereCollider>().isTrigger)
                        throw new InvalidOperationException("Broken route item prefab or trigger: " + box.name);
                    if (box.GetComponentsInChildren<MeshFilter>(true).Any(f => !AssetDatabase.GetAssetPath(f.sharedMesh).StartsWith(Cache)))
                        throw new InvalidOperationException("Route still references an old model: " + box.name);
                }
                var inventories = roots.SelectMany(r => r.GetComponentsInChildren<ItemInventory>(true)).ToArray();
                if (inventories.Length == 0 || inventories.Any(i => i.Capacity != 3))
                    throw new InvalidOperationException("Expected three inventory slots.");
                report.inventoryCapacity = 3;
                if (!roots.Any(r => r.GetComponentsInChildren<ItemRouletteHud>(true).Length > 0))
                    throw new InvalidOperationException("Item roulette HUD is not bound to the course.");
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }

        private static string[] RemoveUnusedItemAssets()
        {
            // Protect references throughout Assets, including scenes and ScriptableObjects.
            const string legacyMeshes = "Assets/_Project/Art/Models/Items/Meshes/";
            string[] candidates = AssetDatabase.GetAllAssetPaths().Where(p =>
                ((p.StartsWith(Cache) || p.StartsWith(legacyMeshes)) && p.EndsWith(".asset")) ||
                (p.StartsWith(ItemAssetBuilder.MaterialFolder + "/") && p.EndsWith(".mat"))).ToArray();
            var candidateSet = new HashSet<string>(candidates);
            string[] owners = AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/") &&
                !candidateSet.Contains(p) && (p.EndsWith(".prefab") || p.EndsWith(".unity") || p.EndsWith(".asset"))).ToArray();
            var referenced = new HashSet<string>(AssetDatabase.GetDependencies(owners, true));
            var removed = new List<string>();
            foreach (string path in candidates)
            {
                if (referenced.Contains(path)) continue;
                if (AssetDatabase.DeleteAsset(path)) removed.Add(path);
            }
            return removed.ToArray();
        }

        // Invoke without -quit: the editor must pump two updates to register new renderers.
        public static void ApplyBatch()
        {
            try
            {
                Apply();
                renderDeadline = EditorApplication.timeSinceStartup + 180;
                EditorApplication.update += FinishBatch;
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        private static void FinishBatch()
        {
            if (ItemModelPreview.IsRendering && EditorApplication.timeSinceStartup < renderDeadline) return;
            EditorApplication.update -= FinishBatch;
            bool success = !ItemModelPreview.IsRendering && string.IsNullOrEmpty(ItemModelPreview.LastRenderError);
            Debug.Log(success ? "FINAL_ITEMS_APPLIED_AND_RENDERED " + reportPath : "FINAL_ITEMS_RENDER_FAILED " + ItemModelPreview.LastRenderError);
            EditorApplication.Exit(success ? 0 : 1);
        }
    }
}
