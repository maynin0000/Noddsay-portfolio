using System;
using Noddsay.Nodleihi.UI;
using Noddsay.Nodleihi.MapSelection;
using Noddsay.StartScreen;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Authors editable tutorial prefab geometry and serialized presentation references.</summary>
    public static class TutorialPresentationInstaller
    {
        public const string SettingsPath = "Assets/_Project/Settings/UI/TutorialPresentation.asset";
        private const string PagePath = "Assets/_Project/Prefabs/UI/Nodleihi/Screens/04_Tutorial.prefab";
        private const string RootPath = "Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab";

        [MenuItem("noddsay/UI/Apply Tutorial Presentation")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            var page = PrefabUtility.LoadPrefabContents(PagePath);
            try { ConfigurePage(page); PrefabUtility.SaveAsPrefabAsset(page, PagePath); }
            finally { PrefabUtility.UnloadPrefabContents(page); }
            var root = PrefabUtility.LoadPrefabContents(RootPath);
            try { Configure(root.GetComponent<NodleihiFlow>()); PrefabUtility.SaveAsPrefabAsset(root, RootPath); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>Adds only the sphinx step to the saved page, leaving the rest of the authored layout as it is.</summary>
        [MenuItem("noddsay/UI/Apply Sphinx Tutorial Step")]
        public static void ApplySphinxStep()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            var page = PrefabUtility.LoadPrefabContents(PagePath);
            try
            {
                var board = page.transform.Find("VideoBoard");
                ConfigureSphinxStep(board);
                TutorialMotionGuideInstaller.Configure(board);
                PrefabUtility.SaveAsPrefabAsset(page, PagePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
        }

        // Sphinx-quiz maps show this step instead of the crocodile: the same balloon figure twice, O and X side by side.
        // It is cloned from the crocodile step so the figures, fonts and text regions stay identical.
        private static void ConfigureSphinxStep(Transform board)
        {
            // The page nested in NodleihiUIRoot inherits the step from 04_Tutorial.prefab; rebuilding it there would
            // leave removed/added overrides on the root that later page edits no longer reach.
            if (PrefabUtility.IsPartOfPrefabInstance(board)) return;
            Remove(board, NodleihiFlow.SphinxStepName);
            int last = NodleihiFlow.EncounterTutorialStep;
            var source = board.Find("TutorialStep" + last);
            var step = Object.Instantiate(source.gameObject, board, false).transform;
            step.name = NodleihiFlow.SphinxStepName;
            step.SetSiblingIndex(source.GetSiblingIndex() + 1);
            Remove(step, "Video" + last);
            Remove(step, "BalloonAnimation");
            var circle = step.Find("DemoPose" + last).GetComponent<NodleihiPoseGraphic>();
            circle.name = "SphinxPoseO"; circle.motion = 5;
            var cross = Object.Instantiate(circle.gameObject, step, false).GetComponent<NodleihiPoseGraphic>();
            cross.name = "SphinxPoseX"; cross.motion = 1;
            cross.transform.SetSiblingIndex(circle.transform.GetSiblingIndex() + 1);
            // Each keeps the single-figure size (311 x 300 px); together they fit between the two text columns.
            Region(circle.rectTransform, new Vector2(.207f, 0), new Vector2(.567f, 1));
            Region(cross.rectTransform, new Vector2(.433f, 0), new Vector2(.793f, 1));
            step.Find("Action").GetComponent<TMP_Text>().text = "맞는 말이면\n머리 위로 O";
            step.Find("Tip").GetComponent<TMP_Text>().text = "틀린 말이면\n가슴 앞에 X";
            step.gameObject.SetActive(false);
        }

        public static void Configure(NodleihiFlow flow)
        {
            flow.tutorialPresentation = ConfigurePage(flow.pages[(int)NodleihiPage.Tutorial]);
            EditorUtility.SetDirty(flow);
        }

        private static TutorialPresentationView ConfigurePage(GameObject page)
        {
            var settings = AssetDatabase.LoadAssetAtPath<TutorialPresentationSettings>(SettingsPath);
            if (!settings)
            {
                settings = ScriptableObject.CreateInstance<TutorialPresentationSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            var root = page.transform;
            var sample = root.GetComponentInChildren<TMP_Text>(true);
            NodleihiUi.Font = sample.font; NodleihiUi.Heading = sample.font;
            var view = page.GetComponent<TutorialPresentationView>();
            if (!view) view = page.AddComponent<TutorialPresentationView>();
            view.settings = settings;

            for (int player = 0; player < 4; player++) Remove(root, "Practice" + player);
            foreach (string name in new[] { "Backdrop shade", "HintSurface", "InputMode", "InputModeSurface" }) Remove(root, name);
            var background = (RectTransform)root.Find("Background");
            var oldBackground = background.GetComponent<Graphic>();
            if (oldBackground && !(oldBackground is CharacterSelectionBackdrop)) Object.DestroyImmediate(oldBackground);
            var backdrop = background.GetComponent<CharacterSelectionBackdrop>();
            if (!backdrop) backdrop = background.gameObject.AddComponent<CharacterSelectionBackdrop>();
            backdrop.backgroundTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/UI/Nodleihi/CharacterSelection/MapOverviewFallback.png");
            backdrop.blurShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Project/Art/UI/MapSelection/Effects/MapNavigationBlur.shader");
            backdrop.blurRadius = settings.backgroundBlurRadius;
            backdrop.material = null; backdrop.color = settings.backgroundTint; backdrop.raycastTarget = false;
            var world = page.GetComponent<CharacterSelectionWorld>();
            if (!world) world = page.AddComponent<CharacterSelectionWorld>();
            world.backdrop = backdrop;
            world.worldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/Nodleihi/Screens/03_Map.prefab").GetComponent<MapSelectionPresentation>().worldPrefab;
            Stretch(background); background.SetAsFirstSibling();

            var header = (RectTransform)root.Find("Header");
            StripBoard(header);
            Anchor(header, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -24), new Vector2(800, 58));
            var heading = header.GetComponentInChildren<TMP_Text>(true);
            Stretch(heading.rectTransform); Style(heading, 34, NodleihiUi.Navy);
            heading.text = "동작을 익혀 보세요";

            var badge = (RectTransform)root.Find("StepBadge");
            StripBoard(badge);
            Anchor(badge, Vector2.one, Vector2.one, new Vector2(-28, -28), new Vector2(135, 52));
            var badgeText = badge.GetComponentInChildren<TMP_Text>(true);
            Stretch(badgeText.rectTransform); Style(badgeText, 25, NodleihiUi.Navy);

            var board = (RectTransform)root.Find("VideoBoard");
            StripBoard(board);
            Anchor(board, settings.panelAnchor, new Vector2(.5f, .5f), Vector2.zero, settings.panelSize);
            var faceNode = NodleihiUi.Node(board, "Face", 0, 0, 1, 1); Stretch(faceNode); faceNode.SetAsFirstSibling();
            var face = faceNode.gameObject.AddComponent<Image>();
            face.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Hyper_Casual_UI/Sprites/Panel_Sprites/Claim reward popup.png");
            face.type = Image.Type.Sliced; face.raycastTarget = false;

            var title = board.Find("DemoLabel").GetComponent<TMP_Text>();
            Anchor(title.rectTransform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -24), new Vector2(settings.panelSize.x - 2 * settings.progressInset, 48));
            Style(title, settings.titleSize, NodleihiUi.Navy);
            var hint = root.Find("TutorialHint") ?? board.Find("TutorialHint");
            hint.SetParent(board, false);
            Anchor((RectTransform)hint, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, settings.progressBottom + settings.progressHeight + 16),
                new Vector2(settings.panelSize.x - 2 * settings.progressInset, 38));
            Style(hint.GetComponent<TMP_Text>(), 22, NodleihiUi.Navy);

            for (int step = 0; step < NodleihiFlow.MotionCodes.Length; step++)
            {
                var content = (RectTransform)board.Find("TutorialStep" + step);
                content.anchorMin = settings.contentMin; content.anchorMax = settings.contentMax;
                content.offsetMin = content.offsetMax = Vector2.zero; content.localScale = Vector3.one;
                Stretch((RectTransform)content.Find("Video" + step));
                var pose = content.Find("DemoPose" + step).GetComponent<NodleihiPoseGraphic>();
                pose.balloon = true; pose.animate = true; pose.usePlayerColor = false;
                Region(pose.rectTransform, new Vector2(.32f, 0), new Vector2(.68f, 1));
                var action = content.Find("Action").GetComponent<TMP_Text>();
                var tip = content.Find("Tip").GetComponent<TMP_Text>();
                tip.font = action.font;
                Region(action.rectTransform, new Vector2(0, .15f), new Vector2(.3f, .85f));
                Region(tip.rectTransform, new Vector2(.7f, .15f), new Vector2(1, .85f));
                Style(action, settings.descriptionSize, NodleihiUi.Navy); Style(tip, settings.descriptionSize, NodleihiUi.Navy);
                content.gameObject.SetActive(step == 0);
            }
            ConfigureSphinxStep(board);
            TutorialMotionGuideInstaller.Configure(board);

            // The former footer Next becomes Skip. Step arrows belong to the explanation panel.
            var skip = root.Find("Skip") ?? root.Find("Next");
            skip.name = "Skip"; view.skip = skip.GetComponent<Button>();
            Anchor((RectTransform)skip, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-settings.skipInset.x, settings.skipInset.y), settings.skipSize);
            view.skip.GetComponentInChildren<TMP_Text>(true).text = "스킵";
            FrontendSettingsSkin.Action(view.skip, false);
            view.skip.GetComponentInChildren<TMP_Text>(true).font = heading.font;
            Style(view.skip.GetComponentInChildren<TMP_Text>(true), 23, NodleihiUi.Navy);
            var previous = root.Find("Previous") ?? board.Find("Previous");
            previous.SetParent(board, false); view.previous = previous.GetComponent<Button>();
            view.next = board.Find("Next") ? board.Find("Next").GetComponent<Button>()
                : NodleihiUi.Button(board, "Next", "", 0, 0, settings.arrowSize, settings.arrowSize);
            ConfigureArrow(view.previous, true, settings); ConfigureArrow(view.next, false, settings);
            view.previous.interactable = false;

            var progressRoot = board.Find("Progress") as RectTransform;
            if (!progressRoot) progressRoot = NodleihiUi.Node(board, "Progress", 0, 0, 1, 1);
            Anchor(progressRoot, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, settings.progressBottom),
                new Vector2(settings.panelSize.x - 2 * settings.progressInset, settings.progressHeight));
            var track = ProgressSurface(progressRoot, "Track", new Color(.07f, .22f, .3f, .16f), settings.progressHeight);
            var fill = ProgressSurface(progressRoot, "Fill", NodleihiUi.Hex("23B6C3"), settings.progressHeight);
            view.progress = progressRoot.GetComponent<Slider>();
            if (!view.progress) view.progress = progressRoot.gameObject.AddComponent<Slider>();
            view.progress.fillRect = fill.rectTransform; view.progress.handleRect = null;
            view.progress.targetGraphic = track; view.progress.interactable = false;
            view.progress.transition = Selectable.Transition.None;
            view.progress.navigation = new Navigation { mode = Navigation.Mode.None };
            view.progress.direction = Slider.Direction.LeftToRight; view.progress.minValue = 0; view.progress.maxValue = 1;
            view.progress.SetValueWithoutNotify(0);
            EditorUtility.SetDirty(view);
            return view;
        }

        private static void ConfigureArrow(Button button, bool left, TutorialPresentationSettings settings)
        {
            Anchor((RectTransform)button.transform, new Vector2(left ? 0 : 1, .5f), new Vector2(.5f, .5f),
                new Vector2(left ? settings.arrowInset : -settings.arrowInset, 0), Vector2.one * settings.arrowSize);
            FrontendSettingsSkin.Action(button, false); FrontendSettingsSkin.Arrow(button, left);
        }
        private static RoundedPanel ProgressSurface(Transform parent, string name, Color color, float height)
        {
            var node = parent.Find(name) as RectTransform;
            if (!node) node = NodleihiUi.Node(parent, name, 0, 0, 1, 1);
            Stretch(node);
            var graphic = node.GetComponent<RoundedPanel>();
            if (!graphic) graphic = node.gameObject.AddComponent<RoundedPanel>();
            graphic.color = graphic.bottomColor = color; graphic.radius = height * .5f; graphic.raycastTarget = false;
            return graphic;
        }
        private static void StripBoard(Transform root)
        {
            var old = root.GetComponent<Graphic>(); if (old) Object.DestroyImmediate(old);
            foreach (string name in new[] { "Face", "Wood", "Wood highlight", "Wood peg 0", "Wood peg 1", "Wood peg 2", "Wood peg 3", "Rope and grain" }) Remove(root, name);
        }
        private static void Remove(Transform root, string name) { var child = root.Find(name); if (child) Object.DestroyImmediate(child.gameObject); }
        private static void Style(TMP_Text text, float size, Color color)
        {
            text.fontSize = size; text.color = color;
            var fontName = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(text.font));
            var readable = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/UI/Nodleihi/Fonts/Hud_" + fontName + ".mat");
            text.fontSharedMaterial = readable ? readable : text.font.material;
            text.alignment = TextAlignmentOptions.Center; text.enableAutoSizing = false;
        }
        private static void Anchor(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        { rect.anchorMin = rect.anchorMax = anchor; rect.pivot = pivot; rect.anchoredPosition = position; rect.sizeDelta = size; rect.localScale = Vector3.one; }
        private static void Region(RectTransform rect, Vector2 min, Vector2 max)
        { rect.anchorMin = min; rect.anchorMax = max; rect.offsetMin = rect.offsetMax = Vector2.zero; rect.localScale = Vector3.one; }
        private static void Stretch(RectTransform rect) => Region(rect, Vector2.zero, Vector2.one);
    }
}
