using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Noddsay.Nodleihi.UI;

namespace Noddsay.Nodleihi.Editor
{
    public static class NodleihiResultInstaller
    {
        [MenuItem("noddsay/Nodleihi/Apply Winner Celebration")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) throw new System.InvalidOperationException("Stop Play Mode first.");
            var trophy = NodleihiVictoryTrophyBuilder.EnsurePrefab();
            string path = NodleihiSandboxBuilder.Prefabs + "/NodleihiUIRoot.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var flow = root.GetComponent<NodleihiFlow>();
                UnpackResult(flow);
                flow.sharedVictoryTrophy = trophy;
                ConfigureSmileShutter(flow);
                flow.RebuildResultScreen();
                ResultScreenPalette.Configure(flow);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                var copy = Object.Instantiate(flow.pages[(int)NodleihiPage.Result]);
                try
                {
                    copy.name = "Result";
                    if (PrefabUtility.IsPartOfPrefabInstance(copy)) PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    PrefabUtility.SaveAsPrefabAsset(copy, NodleihiSandboxBuilder.Prefabs + "/Screens/07_Result.prefab");
                }
                finally { Object.DestroyImmediate(copy); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            foreach (var flow in Object.FindObjectsByType<NodleihiFlow>(FindObjectsInactive.Include))
            {
                if (flow.gameObject.scene.path != NodleihiSandboxBuilder.ScenePath) continue;
                Undo.RegisterFullObjectHierarchyUndo(flow.gameObject, "Rebuild winner screen");
                UnpackResult(flow);
                flow.sharedVictoryTrophy = trophy;
                ConfigureSmileShutter(flow);
                flow.RebuildResultScreen();
                ResultScreenPalette.Configure(flow);
                EditorSceneManager.MarkSceneDirty(flow.gameObject.scene);
                EditorSceneManager.SaveScene(flow.gameObject.scene);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Nodleihi] Winner boat celebration applied to final screen only.");
        }
        public static void ConfigureSmileShutter(NodleihiFlow flow)
        {
            const string path="Assets/_Project/Settings/UI/SmileShutter.asset";
            var settings=AssetDatabase.LoadAssetAtPath<SmileShutterSettings>(path);
            if(!settings){settings=ScriptableObject.CreateInstance<SmileShutterSettings>();AssetDatabase.CreateAsset(settings,path);}
            var recorder=flow.GetComponent<SmileShutterRecorder>();if(!recorder)recorder=flow.gameObject.AddComponent<SmileShutterRecorder>();
            recorder.settings=settings;flow.smileShutter=recorder;EditorUtility.SetDirty(flow);EditorUtility.SetDirty(recorder);
            const string presentationPath=ResultScreenPalette.SettingsPath;
            var presentation=AssetDatabase.LoadAssetAtPath<ResultPresentationSettings>(presentationPath);
            if(!presentation){presentation=ScriptableObject.CreateInstance<ResultPresentationSettings>();AssetDatabase.CreateAsset(presentation,presentationPath);}
            flow.resultPresentation=presentation;
            const string imagePath="Assets/_Project/Art/UI/Nodleihi/Result/riverbank-result-v1.png";
            var importer=AssetImporter.GetAtPath(imagePath) as TextureImporter;
            if(importer!=null&&importer.textureType!=TextureImporterType.Sprite)
            {importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Single;importer.maxTextureSize=2048;importer.mipmapEnabled=false;importer.SaveAndReimport();}
            presentation.riverbankBackground=AssetDatabase.LoadAssetAtPath<Sprite>(imagePath);EditorUtility.SetDirty(presentation);
        }
        private static void UnpackResult(NodleihiFlow flow)
        {
            var page = flow.pages[(int)NodleihiPage.Result];
            if (PrefabUtility.IsAnyPrefabInstanceRoot(page))
                PrefabUtility.UnpackPrefabInstance(page, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var stages = page.GetComponents<NodleihiVictoryStage>();
            for (int i = 1; i < stages.Length; i++) Object.DestroyImmediate(stages[i]);
        }
    }
}
