using System;
using Noddsay.Nodleihi.UI;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Nodleihi.Editor
{
    public static class RacePhotoInstaller
    {
        public const string SettingsPath = "Assets/_Project/Settings/UI/RacePhotos.asset";
        private const string RootPath = "Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab";
        [MenuItem("noddsay/UI/Apply Player Webcam Photos")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            var root = PrefabUtility.LoadPrefabContents(RootPath);
            try { Configure(root.GetComponent<NodleihiFlow>()); PrefabUtility.SaveAsPrefabAsset(root, RootPath); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        public static void Configure(NodleihiFlow flow)
        {
            var settings = AssetDatabase.LoadAssetAtPath<RacePhotoSettings>(SettingsPath);
            if (!settings) { settings = ScriptableObject.CreateInstance<RacePhotoSettings>(); AssetDatabase.CreateAsset(settings, SettingsPath); }
            flow.photoSettings = settings; EditorUtility.SetDirty(flow);
        }
    }
}
