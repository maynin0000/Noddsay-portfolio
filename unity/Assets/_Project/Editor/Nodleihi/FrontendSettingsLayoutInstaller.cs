using System.Linq;
using Noddsay.Nodleihi.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Authors standard uGUI layout groups. Runtime only toggles the optional help row.</summary>
    public static class FrontendSettingsLayoutInstaller
    {
        public const string SettingsPath = "Assets/_Project/Settings/UI/FrontendSettingsLayout.asset";

        public static void Configure(NodleihiFlow flow)
        {
            var view = flow.frontendSettings;
            var settings = AssetDatabase.LoadAssetAtPath<FrontendSettingsLayoutSettings>(SettingsPath);
            if (!settings)
            {
                settings = ScriptableObject.CreateInstance<FrontendSettingsLayoutSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            if (settings.panelWidth <= 0 || settings.rowHeight <= 0 || settings.closeSize <= 0
                || settings.gameButtonWidth <= 0 || settings.soundButtonWidth <= 0)
                throw new System.InvalidOperationException("Frontend Settings Layout requires positive panel, row and button sizes.");
            view.layoutSettings = settings;
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssetIfDirty(settings);
            var board = (RectTransform)view.modal.transform.Find("SettingsBoard");
            board.anchorMin = board.anchorMax = board.pivot = new Vector2(.5f, .5f);
            board.anchoredPosition = Vector2.zero;
            board.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, settings.panelWidth);
            var column = Ensure<VerticalLayoutGroup>(board);
            column.padding = new RectOffset(settings.paddingLeft, settings.paddingRight, settings.paddingTop, settings.paddingBottom);
            column.spacing = settings.sectionSpacing;
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandWidth = true; column.childForceExpandHeight = false;
            column.childAlignment = TextAnchor.UpperCenter;
            var fitter = Ensure<ContentSizeFitter>(board);
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            foreach (Transform child in board)
                if (child.name == "Face" || child.name.StartsWith("Wood") || child.name == "Rope and grain")
                    Ensure<LayoutElement>(child).ignoreLayout = true;

            var title = Find(board, "Title");
            var subtitle = Find(board, "Subtitle");
            var soundLabel = Find(board, "SoundLabel");
            var cameraLabel = Find(board, "CameraLabel");
            var device = Find(board, "DeviceWell");
            var header = Section(board, "HeaderSection", settings.headingSpacing);
            Reparent(title, header); Fixed(title, -1, settings.titleHeight);
            Reparent(subtitle, header); Fixed(subtitle, -1, settings.subtitleHeight);

            var sound = Row(board, "SoundSection", settings);
            Reparent(soundLabel, sound); Flexible(soundLabel, settings.rowHeight);
            Reparent(view.soundOn.transform, sound); Fixed(view.soundOn.transform, settings.soundButtonWidth, settings.rowHeight);
            Reparent(view.soundOff.transform, sound); Fixed(view.soundOff.transform, settings.soundButtonWidth, settings.rowHeight);

            // Master volume row under ON/OFF (S15P31A206-292): label, slider, percentage.
            var volumeRow = Row(board, "VolumeSection", settings);
            var volumeLabel = Label(board, volumeRow, "VolumeLabel", "소리 크기", soundLabel.GetComponent<TMP_Text>());
            Fixed(volumeLabel.transform, settings.volumeLabelWidth, settings.rowHeight);
            if (!view.volume) view.volume = VolumeSlider(volumeRow);
            SizeVolumeHandle(view.volume);
            Reparent(view.volume.transform, volumeRow); Flexible(view.volume.transform, settings.rowHeight);
            view.volumeValue = Label(board, volumeRow, "VolumeValue", "100%", soundLabel.GetComponent<TMP_Text>());
            view.volumeValue.alignment = TextAlignmentOptions.MidlineRight;
            Fixed(view.volumeValue.transform, settings.volumeValueWidth, settings.rowHeight);

            var camera = Section(board, "CameraSection", settings.cameraSpacing);
            Reparent(cameraLabel, camera); Fixed(cameraLabel, -1, settings.cameraHeadingHeight);
            var devices = Row(camera, "DeviceRow", settings);
            Reparent(view.previousCamera.transform, devices); Fixed(view.previousCamera.transform, settings.cameraArrowWidth, settings.rowHeight);
            Reparent(device, devices); Flexible(device, settings.rowHeight);
            Reparent(view.nextCamera.transform, devices); Fixed(view.nextCamera.transform, settings.cameraArrowWidth, settings.rowHeight);
            view.cameraName.transform.SetParent(device, false);
            var textRect = view.cameraName.rectTransform;
            textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.one * settings.textInset; textRect.offsetMax = -Vector2.one * settings.textInset;
            Reparent(view.cameraHint.transform, camera); Fixed(view.cameraHint.transform, -1, settings.cameraHintHeight);
            cameraLabel.SetAsFirstSibling(); devices.SetAsLastSibling(); view.cameraHint.transform.SetAsLastSibling();

            var help = Row(board, "HelpSection", settings);
            var helpLabel = Label(board, help, "HelpLabel", "도움말", soundLabel.GetComponent<TMP_Text>());
            Flexible(helpLabel.transform, settings.rowHeight);
            if (!view.tutorial) view.tutorial = NodleihiUi.Button(help, "Tutorial", "튜토리얼", 0, 0, settings.tutorialButtonWidth, settings.rowHeight);
            Reparent(view.tutorial.transform, help); Fixed(view.tutorial.transform, settings.tutorialButtonWidth, settings.rowHeight);
            view.tutorial.gameObject.SetActive(true);
            view.tutorialRow = help.gameObject;

            var game = Row(board, "GameSection", settings);
            var gameLabel = Label(board, game, "GameLabel", "게임", soundLabel.GetComponent<TMP_Text>());
            Flexible(gameLabel.transform, settings.rowHeight);
            Reparent(view.quit.transform, game); Fixed(view.quit.transform, settings.gameButtonWidth, settings.rowHeight);
            if (!view.home) view.home = NodleihiUi.Button(game, "ReturnHome", "시작화면으로", 0, 0, settings.gameButtonWidth, settings.rowHeight);
            Reparent(view.home.transform, game); Fixed(view.home.transform, settings.gameButtonWidth, settings.rowHeight);
            header.SetAsLastSibling(); sound.SetAsLastSibling(); volumeRow.SetAsLastSibling(); camera.SetAsLastSibling(); help.SetAsLastSibling(); game.SetAsLastSibling();
            help.gameObject.SetActive(false);

            var close = (RectTransform)view.close.transform;
            Ensure<LayoutElement>(close).ignoreLayout = true;
            close.SetParent(board, false); close.SetAsLastSibling();
            close.anchorMin = close.anchorMax = close.pivot = Vector2.one;
            close.anchoredPosition = -settings.closeInset;
            close.sizeDelta = Vector2.one * settings.closeSize;
            flow.pages[(int)NodleihiPage.Camera].transform.Find("Back").gameObject.SetActive(false);
            LayoutRebuilder.ForceRebuildLayoutImmediate(board);
            EditorUtility.SetDirty(view);
        }

        // Standard uGUI slider: track, gold fill and a round handle in the settings palette.
        private static Slider VolumeSlider(Transform parent)
        {
            var root = Node(parent, "VolumeSlider");
            var track = NodleihiUi.Panel(root, "Track", 0, 0, 0, 0, NodleihiUi.Hex("EBD6AE"), 7);
            Band(track.rectTransform, 14, 0);
            var fillArea = Node(root, "Fill Area");
            Band(fillArea, 14, 0);
            var fill = NodleihiUi.Panel(fillArea, "Fill", 0, 0, 0, 0, new Color(1, .83f, .25f), 7);
            var fillRect = fill.rectTransform;
            fillRect.anchorMin = Vector2.zero; fillRect.anchorMax = new Vector2(1, 1); fillRect.pivot = new Vector2(.5f, .5f);
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            var handleArea = Node(root, "Handle Slide Area");
            var handle = NodleihiUi.Panel(handleArea, "Handle", 0, 0, 0, 0, Color.white, 16);
            handle.bottomColor = NodleihiUi.Hex("E1ECEB"); handle.raycastTarget = true;
            var handleRect = handle.rectTransform;
            track.raycastTarget = true; // clicking the track jumps the handle there
            var slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fillRect; slider.handleRect = handleRect; slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight; slider.minValue = 0; slider.maxValue = 1; slider.wholeNumbers = false;
            slider.SetValueWithoutNotify(1);
            var colors = slider.colors;
            colors.highlightedColor = NodleihiUi.Hex("FFF4C2"); colors.pressedColor = NodleihiUi.Hex("F1DEBA"); colors.selectedColor = NodleihiUi.Hex("FFF4C2");
            slider.colors = colors;
            return slider;
        }
        // Slider owns the handle anchors and stretches them over the slide area's height, so the area itself is a
        // 32 px band (inset by the handle radius) and the handle only adds width. Applied on every run so re-Apply fixes it.
        private static void SizeVolumeHandle(Slider slider)
        {
            var handle = slider.handleRect;
            Band((RectTransform)handle.parent, 32, 16);
            handle.pivot = new Vector2(.5f, .5f);
            handle.sizeDelta = new Vector2(32, 0);
            handle.anchoredPosition = Vector2.zero;
        }
        // Stretches horizontally (inset on both sides) and centres a band of the given height (0 = full height).
        private static void Band(RectTransform rect, float height, float inset)
        {
            rect.anchorMin = new Vector2(0, height > 0 ? .5f : 0); rect.anchorMax = new Vector2(1, height > 0 ? .5f : 1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = new Vector2(inset, height > 0 ? -height / 2 : 0);
            rect.offsetMax = new Vector2(-inset, height > 0 ? height / 2 : 0);
        }

        private static RectTransform Section(Transform parent, string name, float spacing)
        {
            var rect = Node(parent, name);
            var group = Ensure<VerticalLayoutGroup>(rect);
            group.spacing = spacing;
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = true; group.childForceExpandHeight = false;
            group.childAlignment = TextAnchor.MiddleCenter;
            return rect;
        }

        private static RectTransform Row(Transform parent, string name, FrontendSettingsLayoutSettings settings)
        {
            var rect = Node(parent, name);
            var group = Ensure<HorizontalLayoutGroup>(rect);
            group.spacing = settings.buttonGap;
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = group.childForceExpandHeight = false;
            group.childAlignment = TextAnchor.MiddleLeft;
            Fixed(rect, -1, settings.rowHeight);
            return rect;
        }

        private static TMP_Text Label(Transform board, Transform parent, string name, string text, TMP_Text template)
        {
            var existing = Find(board, name);
            var label = existing ? existing.GetComponent<TMP_Text>() : Object.Instantiate(template, parent);
            label.name = name; label.text = text; label.alignment = TextAlignmentOptions.MidlineLeft;
            Reparent(label.transform, parent);
            return label;
        }
        private static void Fixed(Transform node, float width, float height)
        {
            var element = Ensure<LayoutElement>(node);
            element.ignoreLayout = false;
            element.minWidth = element.preferredWidth = width;
            element.minHeight = element.preferredHeight = height;
            element.flexibleWidth = element.flexibleHeight = 0;
        }
        private static void Flexible(Transform node, float height)
        {
            Fixed(node, 0, height); node.GetComponent<LayoutElement>().flexibleWidth = 1;
        }
        private static void Reparent(Transform node, Transform parent) { node.SetParent(parent, false); node.SetAsLastSibling(); }
        private static RectTransform Find(Transform root, string name) => root.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(rect => rect.name == name);
        private static RectTransform Node(Transform parent, string name)
            => parent.Find(name) as RectTransform ?? NodleihiUi.Node(parent, name, 0, 0, 0, 0);
        private static T Ensure<T>(Transform node) where T : Component
        {
            var component = node.GetComponent<T>();
            return component ? component : node.gameObject.AddComponent<T>();
        }
    }
}
