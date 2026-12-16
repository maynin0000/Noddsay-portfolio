using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Video;

namespace Noddsay.Nodleihi.Editor
{
    public static class NodleihiTitleVideoInstaller
    {
        private const string Art = "Assets/_Project/Art/UI/Nodleihi/Video/";
        internal const string CleanClipPath = Art + "TitleMotionClean.mp4";
        internal const string CleanPosterPath = Art + "TitleMotionCleanPoster.png";
        [MenuItem("noddsay/Nodleihi/Apply Title Video")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) throw new System.InvalidOperationException("Stop Play Mode first.");
            var clip = AssetDatabase.LoadAssetAtPath<VideoClip>(CleanClipPath);
            var poster = AssetDatabase.LoadAssetAtPath<Texture2D>(CleanPosterPath);
            if (!clip || !poster) throw new System.InvalidOperationException("Title video and poster must be imported first.");
            foreach (var path in new[] { NodleihiSandboxBuilder.Prefabs + "/Screens/00_Title.prefab", NodleihiSandboxBuilder.Prefabs + "/NodleihiUIRoot.prefab" })
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var flow = root.GetComponent<NodleihiFlow>();
                    if (flow) ApplyFlow(flow, clip, poster);
                    else NodleihiTitleVideo.ConfigurePage(root, clip, poster);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            foreach (var flow in Object.FindObjectsByType<NodleihiFlow>(FindObjectsInactive.Include))
            {
                if (flow.gameObject.scene.path != NodleihiSandboxBuilder.ScenePath) continue;
                Undo.RegisterFullObjectHierarchyUndo(flow.gameObject, "Apply title video");
                ApplyFlow(flow, clip, poster);
                EditorSceneManager.MarkSceneDirty(flow.gameObject.scene);
                EditorSceneManager.SaveScene(flow.gameObject.scene);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Nodleihi] Title video applied to sandbox and UI prefabs.");
        }
        private static void ApplyFlow(NodleihiFlow flow, VideoClip clip, Texture2D poster)
        {
            flow.titleVideoClip = clip; flow.titleVideoPoster = poster;
            NodleihiTitleVideo.ConfigurePage(flow.pages[(int)NodleihiPage.Title], clip, poster);
            EditorUtility.SetDirty(flow);
        }
    }
}
