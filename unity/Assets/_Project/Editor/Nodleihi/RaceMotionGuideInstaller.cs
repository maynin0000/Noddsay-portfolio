using System;
using Noddsay.Nodleihi.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Adds the shared gameplay prompt only; preserves the existing hand-edited flow and maps.</summary>
    public static class RaceMotionGuideInstaller
    {
        public const string StylePath = "Assets/_Project/Settings/UI/MotionGuide.asset";
        public const string CatalogPath = "Assets/_Project/Settings/UI/MotionGuideCatalog.asset";
        public const string WidgetPath = "Assets/_Project/Prefabs/UI/Nodleihi/Widgets/RaceMotionGuide.prefab";
        private const string RootPath = "Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab";

        [MenuItem("noddsay/UI/Apply Team Motion Guides")]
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
            var style = AssetDatabase.LoadAssetAtPath<MotionGuideStyle>(StylePath);
            if (!style)
            {
                style = ScriptableObject.CreateInstance<MotionGuideStyle>();
                AssetDatabase.CreateAsset(style, StylePath);
            }
            var catalog = AssetDatabase.LoadAssetAtPath<MotionGuideCatalog>(CatalogPath);
            if (!catalog)
            {
                catalog = ScriptableObject.CreateInstance<MotionGuideCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            NodleihiUi.Font = flow.bodyFont; NodleihiUi.Heading = flow.titleFont;
            var overlay = flow.raceMotionGuide;
            if (!overlay)
            {
                var root = Center(flow.pages[(int)NodleihiPage.Race].transform, "TeamMotionGuides", Vector2.zero);
                root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
                root.offsetMin = root.offsetMax = Vector2.zero;
                PassThrough(root.gameObject);
                overlay = root.gameObject.AddComponent<RaceMotionGuideOverlay>();
                for (int team = 0; team < overlay.teams.Length; team++)
                    overlay.teams[team] = CreateTeam(root, team, style);
            }
            overlay.catalog = catalog;
            foreach (var view in overlay.teams)
            {
                view.style = style;
                view.GetComponent<RectTransform>().sizeDelta = style.panelSize;
                var r = view.GetComponent<RectTransform>();
                r.anchorMin = r.anchorMax = new Vector2(r.anchorMin.x, style.centerHeight);
                view.backdrop.rectTransform.sizeDelta = style.panelSize + new Vector2(90, 50);
                Layout(view.heading.rectTransform, style, 0, 0, 390, 38);
                Layout(view.instruction.rectTransform, style, 0, 38, 390, 42);
                Layout(view.pairFigure.rectTransform, style, 22, 84, 346, 174);
                view.pairAnimation = EnsureAnimation(view.pairFigure.rectTransform);
                if (view.soloAnimations == null || view.soloAnimations.Length != view.soloFigures.Length)
                    view.soloAnimations = new MotionGuideSpritePlayer[view.soloFigures.Length];
                OutlineText(view.heading, style); OutlineText(view.instruction, style);
                for (int side = 0; side < 2; side++)
                {
                    Layout(view.soloFigures[side].rectTransform, style, 195 * side + 25, 84, 145, 174);
                    view.soloAnimations[side] = EnsureAnimation(view.soloFigures[side].rectTransform);
                    Layout(view.playerLabels[side].rectTransform, style, 195 * side, 264, 195, 38);
                    OutlineText(view.playerLabels[side], style);
                }
                view.HideImmediate();
                foreach (var graphic in view.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            }
            flow.raceMotionGuide = overlay;
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Prefabs/UI/Nodleihi/Widgets"))
                AssetDatabase.CreateFolder("Assets/_Project/Prefabs/UI/Nodleihi", "Widgets");
            PrefabUtility.SaveAsPrefabAsset(overlay.gameObject, WidgetPath);
            EditorUtility.SetDirty(flow); EditorUtility.SetDirty(overlay);
        }

        private static MotionGuideTeamView CreateTeam(Transform parent, int team, MotionGuideStyle style)
        {
            var root = Center(parent, "Team" + (team + 1), style.panelSize);
            root.anchorMin = root.anchorMax = new Vector2((team + .5f) / 2f, style.centerHeight);
            var view = root.gameObject.AddComponent<MotionGuideTeamView>();
            view.style = style; view.visibility = PassThrough(root.gameObject);
            var shadow = Center(root, "SoftBackdrop", style.panelSize + new Vector2(90, 50));
            view.backdrop = shadow.gameObject.AddComponent<MotionGuideBackdropGraphic>();
            view.backdrop.color = style.shadow;
            float w = style.panelSize.x;
            view.heading = NodleihiUi.Text(root, "MotionName", "", 0, 0, w, 38, 29, style.text, true);
            view.instruction = NodleihiUi.Text(root, "Instruction", "", 0, 38, w, 42, 18, style.text);
            for (int side = 0; side < 2; side++)
            {
                view.soloFigures[side] = NodleihiUi.Node(root, "PlayerFigure" + side, w * side / 2 + 25, 84, w / 2 - 50, 174)
                    .gameObject.AddComponent<MotionGuidePoseGraphic>();
                view.playerLabels[side] = NodleihiUi.Text(root, "PlayerState" + side, "", w * side / 2, 264, w / 2, 38, 16, style.text, true);
            }
            view.pairFigure = NodleihiUi.Node(root, "PairFigure", 22, 84, w - 44, 174).gameObject.AddComponent<MotionGuidePoseGraphic>();
            view.pairFigure.paired = true;
            view.HideImmediate();
            return view;
        }

        private static CanvasGroup PassThrough(GameObject node)
        {
            var group = node.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            return group;
        }
        private static MotionGuideSpritePlayer EnsureAnimation(RectTransform parent)
        {
            var player = parent.GetComponentInChildren<MotionGuideSpritePlayer>(true);
            if (player) return player;
            var r = Center(parent, "BalloonAnimation", Vector2.zero);
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            var image = r.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false; image.enabled = false;
            var fit = r.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = 1;
            player = r.gameObject.AddComponent<MotionGuideSpritePlayer>(); player.image = image;
            return player;
        }
        private static void Layout(RectTransform r, MotionGuideStyle style, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x / 390 * style.panelSize.x, -y / 304 * style.panelSize.y);
            r.sizeDelta = new Vector2(w / 390 * style.panelSize.x, h / 304 * style.panelSize.y);
        }
        private static void OutlineText(TMP_Text text, MotionGuideStyle style)
        {
            foreach (var shadow in text.GetComponents<Shadow>())
                UnityEngine.Object.DestroyImmediate(shadow);
            // TMP builds its own mesh; a uGUI Outline component does not outline these glyphs.
            // Use a dedicated SDF preset, leaving the shared game's font material unchanged.
            string path = "Assets/_Project/Settings/UI/MotionGuide_" + text.font.name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(text.font.material) { name = "MotionGuide_" + text.font.name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_OutlineColor", style.textOutline);
            material.SetFloat("_OutlineWidth", style.textOutlineWidth);
            material.EnableKeyword("OUTLINE_ON");
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            text.fontSharedMaterial = material;
            text.UpdateMeshPadding();
        }
        private static RectTransform Center(Transform parent, string name, Vector2 size)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.gameObject.layer = 5; r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f); r.sizeDelta = size;
            return r;
        }
    }
}
