using System.Collections.Generic;
using System.IO;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    public static class DesertEightShare
    {
        [MenuItem("noddsay/Sandbox/Export Desert Eight Package")]
        private static void MenuExport()
        {
            string path = EditorUtility.SaveFilePanel("Export desert eight", "", "DesertEightCourse_TeamShare", "unitypackage");
            if (!string.IsNullOrEmpty(path)) Export(path);
        }

        public static void Export(string path)
        {
            var scene = EditorSceneManager.GetActiveScene();
            var controller = Object.FindAnyObjectByType<DesertCarpetController>();
            if (EditorApplication.isPlaying || !scene.path.EndsWith("DesertCarpetSandbox.unity")
                || controller == null || !controller.figureEight)
                throw new System.InvalidOperationException("Open the eight-course desert scene outside Play mode.");
            EditorSceneManager.SaveScene(scene);
            const string prefab = "Assets/_Project/Prefabs/Environment/DesertCarpet/DesertEightEnvironment.prefab";
            PrefabUtility.SaveAsPrefabAsset(GameObject.Find("EGYPT | dunes, pyramids and ancient road"), prefab);
            const string carpetPrefab = "Assets/_Project/Prefabs/Environment/DesertCarpet/DesertAdventureCarpet.prefab";
            PrefabUtility.SaveAsPrefabAsset(controller.gameObject, carpetPrefab);
            AssetDatabase.Refresh();
            var seeds = new[] { scene.path, prefab, carpetPrefab,
                "Assets/_Project/Scripts/Environment/Desert/DesertCourse.cs",
                "Assets/_Project/Scripts/Environment/Desert/DesertLoopCourse.cs",
                "Assets/_Project/Scripts/Gameplay/Desert/DesertCarpetController.cs",
                "Assets/_Project/Scripts/Gameplay/Desert/DesertCarpetRider.cs",
                "Assets/_Project/Scripts/Gameplay/Desert/DesertMiniMap.cs",
                "Assets/_Project/Scripts/Gameplay/Desert/DesertAdventureZones.cs",
                "Assets/_Project/Scripts/Gameplay/RowerPaddleGrip.cs",
                "Assets/_Project/Scripts/Gameplay/PaddleGripAnchor.cs",
                "Assets/_Project/Art/Maps/DesertCarpet/Eight/TeamReadme.txt" };
            var assets = new List<string>();
            foreach (var asset in AssetDatabase.GetDependencies(seeds, true))
                if (asset.StartsWith("Assets/") && File.Exists(asset) && !assets.Contains(asset)) assets.Add(asset);
            assets.Sort();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            AssetDatabase.ExportPackage(assets.ToArray(), path, ExportPackageOptions.Default);
            File.WriteAllLines(Path.ChangeExtension(path, ".assets.txt"), assets);
            File.Copy("Assets/_Project/Art/Maps/DesertCarpet/Eight/TeamReadme.txt", Path.ChangeExtension(path, ".readme.txt"), true);
            Debug.Log("Desert package exported: " + assets.Count + " assets, " + new FileInfo(path).Length + " bytes.");
        }
    }
}
