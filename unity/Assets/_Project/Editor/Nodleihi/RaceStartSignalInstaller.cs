using System;
using Noddsay.Nodleihi.UI;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Updates only the shared start signal; preserves hand-edited screens and stage content.</summary>
    public static class RaceStartSignalInstaller
    {
        public const string StylePath = "Assets/_Project/Settings/UI/RaceStartSignal.asset";
        public const string WidgetPath = "Assets/_Project/Prefabs/UI/Nodleihi/Widgets/RaceStartSignal.prefab";
        private const string RootPath = "Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab";

        [MenuItem("noddsay/UI/Apply Race Start Signal")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play before editing the prefab.");
            var root = PrefabUtility.LoadPrefabContents(RootPath);
            try
            {
                Configure(root.GetComponent<NodleihiFlow>());
                PrefabUtility.SaveAsPrefabAsset(root, RootPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void Configure(NodleihiFlow flow)
        {
            var style = AssetDatabase.LoadAssetAtPath<RaceStartSignalStyle>(StylePath);
            if (!style)
            {
                style = ScriptableObject.CreateInstance<RaceStartSignalStyle>();
                AssetDatabase.CreateAsset(style, StylePath);
            }
            var view = flow.raceStartSignal;
            if (!view)
            {
                var node = Center(flow.canvasRoot, "RaceStartSignal", Vector2.zero);
                node.anchorMin = Vector2.zero; node.anchorMax = Vector2.one;
                node.offsetMin = node.offsetMax = Vector2.zero;
                view = node.gameObject.AddComponent<RaceStartSignalView>();
                var passThrough = node.gameObject.AddComponent<CanvasGroup>();
                passThrough.blocksRaycasts = passThrough.interactable = false;
                view.housing = Center(node, "TrafficLight", style.housingSize);
                view.housingGroup = view.housing.gameObject.AddComponent<CanvasGroup>();
                view.signal = view.housing.gameObject.AddComponent<RaceStartSignalGraphic>();
                var start = Center(node, "Start", new Vector2(700, 200));
                view.startGroup = start.gameObject.AddComponent<CanvasGroup>();
                view.startLabel = start.gameObject.AddComponent<TextMeshProUGUI>();
            }
            view.style = style;
            view.signal.raycastTarget = false;
            view.startLabel.font = flow.titleFont;
            view.startLabel.alignment = TextAlignmentOptions.Center;
            view.startLabel.textWrappingMode = TextWrappingModes.NoWrap;
            view.startLabel.overflowMode = TextOverflowModes.Overflow;
            view.startLabel.raycastTarget = false;
            view.housingGroup.blocksRaycasts = view.startGroup.blocksRaycasts = false;
            view.housingGroup.interactable = view.startGroup.interactable = false;
            view.ApplyStyle();
            view.Hide();
            flow.raceStartSignal = view;
            // Preserve the old TMP state for diagnostics and legacy prefabs, but render the new widget.
            var legacy = flow.Find<TMP_Text>(NodleihiPage.Camera, "Countdown");
            if (legacy) legacy.enabled = false;
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Prefabs/UI/Nodleihi/Widgets"))
                AssetDatabase.CreateFolder("Assets/_Project/Prefabs/UI/Nodleihi", "Widgets");
            PrefabUtility.SaveAsPrefabAsset(view.gameObject, WidgetPath);
            EditorUtility.SetDirty(view); EditorUtility.SetDirty(flow);
        }

        private static RectTransform Center(Transform parent, string name, Vector2 size)
        {
            var node = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            node.gameObject.layer = 5;
            node.SetParent(parent, false);
            node.anchorMin = node.anchorMax = node.pivot = new Vector2(.5f, .5f);
            node.sizeDelta = size;
            return node;
        }
    }
}
