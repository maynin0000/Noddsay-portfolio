using System;
using Noddsay.Gameplay;
using Noddsay.Nodleihi.UI;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Nodleihi.Editor
{
    public static class RaceWrongWayInstaller
    {
        public const string SettingsPath = "Assets/_Project/Settings/UI/RaceWrongWay.asset";
        private const string RootPath = "Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab";
        [MenuItem("noddsay/UI/Apply Wrong Way Signs")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            var root = PrefabUtility.LoadPrefabContents(RootPath);
            try { Configure(root.GetComponent<NodleihiFlow>()); PrefabUtility.SaveAsPrefabAsset(root, RootPath); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        public static void Configure(NodleihiFlow flow)
        {
            var settings = AssetDatabase.LoadAssetAtPath<RaceWrongWaySettings>(SettingsPath);
            if (!settings) { settings = ScriptableObject.CreateInstance<RaceWrongWaySettings>(); AssetDatabase.CreateAsset(settings, SettingsPath); }
            if (flow.raceWrongWay)
            {
                flow.raceWrongWay.monitor.settings = settings;
                foreach (var sign in flow.raceWrongWay.signs)
                    if (sign && !sign.GetComponent<CanvasRenderer>()) sign.gameObject.AddComponent<CanvasRenderer>();
                return;
            }
            var root = new GameObject("WrongWayWarnings", typeof(RectTransform));
            root.layer = 5; root.transform.SetParent(flow.pages[(int)NodleihiPage.Race].transform, false);
            var r = root.GetComponent<RectTransform>(); r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            var hud = root.AddComponent<RaceWrongWayHud>(); hud.monitor = root.AddComponent<RaceWrongWayMonitor>(); hud.monitor.settings = settings;
            for (int t = 0; t < hud.signs.Length; t++)
            {
                var node = new GameObject("Team" + (t + 1) + "WrongWay", typeof(RectTransform), typeof(CanvasRenderer)); node.layer = 5; node.transform.SetParent(r, false);
                var rect = node.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f); rect.sizeDelta = settings.signSize;
                var sign = node.AddComponent<WrongWaySignGraphic>(); sign.raycastTarget = false; sign.face = settings.red; sign.rim = settings.border;
                var group = node.AddComponent<CanvasGroup>(); group.interactable = group.blocksRaycasts = false; group.alpha = 0;
                hud.signs[t] = rect; hud.groups[t] = group;
            }
            flow.raceWrongWay = hud; EditorUtility.SetDirty(flow);
        }
    }
}
