using Noddsay.Nodleihi.UI;
using Noddsay.Nodleihi.MapSelection;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static Noddsay.Nodleihi.UI.NodleihiUi;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Author editable shared settings once, without rebuilding other screens.</summary>
    public static class FrontendSettingsInstaller
    {
        private const string RootPath = "Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab";
        [MenuItem("noddsay/UI/Apply Frontend Settings")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Stop Play before editing the prefab.");
            var root = PrefabUtility.LoadPrefabContents(RootPath);
            try { Configure(root.GetComponent<NodleihiFlow>()); PrefabUtility.SaveAsPrefabAsset(root, RootPath); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        public static void Configure(NodleihiFlow flow)
        {
            NodleihiUi.Font = flow.bodyFont; Heading = flow.titleFont;
            foreach (var page in flow.pages)
                foreach (var button in page.GetComponentsInChildren<Button>(true))
                    if (button.name == "Sound" || button.name == "Settings") button.gameObject.SetActive(false);
            if (flow.frontendSettings)
            {
                ConfigureLauncher(flow, flow.frontendSettings);
                var subtitle = flow.frontendSettings.modal.transform.Find("SettingsBoard/Subtitle");
                if (subtitle) subtitle.GetComponent<TMP_Text>().text = "게임 환경을 설정하세요";
                FrontendSettingsLayoutInstaller.Configure(flow);
                FrontendSettingsSkin.Apply(flow.frontendSettings);
                return;
            }
            var view = flow.gameObject.AddComponent<FrontendSettingsView>();
            flow.frontendSettings = view;
            ConfigureLauncher(flow, view);
            view.modal = flow.optionsPanel;
            var modal = flow.optionsPanel.transform;
            for (int i = modal.childCount - 1; i >= 0; i--) Object.DestroyImmediate(modal.GetChild(i).gameObject);
            Panel(modal, "Shade", 0, 0, 1280, 720, new Color(.02f, .08f, .13f, .72f), 0).raycastTarget = true;
            var board = Board(modal, "SettingsBoard", 330, 125, 620, 470);
            Text(board, "Title", "설정", 60, 25, 500, 52, 36, Navy, true);
            Text(board, "Subtitle", "게임 환경을 설정하세요", 50, 76, 520, 30, 18);
            view.close = Button(board, "Dismiss", "×", 546, 24, 50, 50);
            Panel(board, "SoundRow", 32, 126, 556, 85, Hex("F1DEBA"), 14);
            Text(board, "SoundLabel", "소리", 52, 141, 180, 52, 25, Navy, true, TextAlignmentOptions.MidlineLeft);
            view.soundOn = Button(board, "SoundOn", "ON", 315, 140, 120, 56, true);
            view.soundOff = Button(board, "SoundOff", "OFF", 447, 140, 120, 56);
            var colors = view.soundOn.colors; colors.disabledColor = Color.white; view.soundOn.colors = colors; view.soundOff.colors = colors;
            Text(board, "CameraLabel", "카메라 선택", 52, 229, 400, 35, 24, Navy, true, TextAlignmentOptions.MidlineLeft);
            Panel(board, "DeviceWell", 106, 278, 408, 58, Hex("EBD6AE"), 12);
            view.previousCamera = Button(board, "PreviousCamera", "‹", 48, 278, 54, 58);
            view.nextCamera = Button(board, "NextCamera", "›", 518, 278, 54, 58);
            view.cameraName = Text(board, "CameraName", "카메라 확인 중…", 114, 286, 392, 42, 21, Navy, true);
            view.cameraHint = Text(board, "CameraHint", "웹캠 · 노트북 내장카메라", 40, 342, 540, 30, 14);
            view.quit = Button(board, "QuitGame", "게임 종료", 170, 391, 280, 58);
            view.quit.GetComponentInChildren<TMP_Text>().color = Hex("B82D24");
            FrontendSettingsLayoutInstaller.Configure(flow);
            FrontendSettingsSkin.Apply(view);
            view.SetPage(NodleihiPage.Title);
            EditorUtility.SetDirty(flow); EditorUtility.SetDirty(view);
        }

        private static void ConfigureLauncher(NodleihiFlow flow, FrontendSettingsView view)
        {
            if (view.launcher)
            {
                StyleLauncher(view.launcher);
                AnchorLauncher(view);
                ConfigureRaceHeader(flow, view);
                return;
            }
            var root = Node(flow.canvasRoot, "SharedSettings", 1203, 29, 50, 50);
            view.launcher = root.gameObject.AddComponent<Button>();
            StyleLauncher(view.launcher);
            AnchorLauncher(view);
            ConfigureRaceHeader(flow, view);
            var title = flow.pages[(int)NodleihiPage.Title].transform;
            var patchNode = title.Find("CleanVideoCorner") as RectTransform;
            if (!patchNode) patchNode = Node(title, "CleanVideoCorner", 1090, 0, 190, 115);
            var patch = patchNode.GetComponent<TitleCornerPatch>();
            if (!patch) patch = patchNode.gameObject.AddComponent<TitleCornerPatch>();
            patch.texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/UI/Nodleihi/Video/TitleCleanCornerSource.png");
            patch.sourceRegion = new Rect(1090f / 1280, 605f / 720, 190f / 1280, 115f / 720);
            patch.raycastTarget = false; patchNode.SetAsLastSibling();
            EditorUtility.SetDirty(view);
        }

        private static void AnchorLauncher(FrontendSettingsView view)
        {
            var button = (RectTransform)view.launcher.transform;
            button.anchorMin = button.anchorMax = button.pivot = Vector2.one;
            if (view.layoutSettings) button.anchoredPosition = -view.layoutSettings.menuInset;
        }

        private static void StyleLauncher(Button button)
        {
            // Keep the shared Button and its authored hit area so menu/race wiring stays intact.
            var root = (RectTransform)button.transform;
            foreach (string name in new[] { "Shadow", "GoldRim", "CreamRim", "BlueRing", "Face", "Gear" })
            {
                var oldVisual = root.Find(name);
                if (oldVisual) Object.DestroyImmediate(oldVisual.gameObject);
            }
            var oldPanel = root.GetComponent<Noddsay.StartScreen.RoundedPanel>();
            if (oldPanel) Object.DestroyImmediate(oldPanel);
            var hitArea = root.GetComponent<UnityEngine.UI.Image>();
            if (!hitArea) hitArea = root.gameObject.AddComponent<UnityEngine.UI.Image>();
            hitArea.sprite = null;
            hitArea.color = Color.clear;
            hitArea.raycastTarget = true;

            var visual = root.Find("Visual") as RectTransform;
            if (!visual) visual = Node(root, "Visual", 0, 0, root.rect.width, root.rect.height);
            visual.anchorMin = visual.anchorMax = visual.pivot = new Vector2(.5f, .5f);
            visual.anchoredPosition = Vector2.zero;
            visual.sizeDelta = root.rect.size;
            visual.localScale = Vector3.one;
            var faceRect = visual.Find("Face") as RectTransform;
            var faceSize = faceRect && faceRect.rect.width > 0 && faceRect.rect.height > 0
                ? faceRect.rect.size : new Vector2(50, 50);
            if (!faceRect) faceRect = Node(visual, "Face", 0, 0, faceSize.x, faceSize.y);
            faceRect.anchorMin = faceRect.anchorMax = faceRect.pivot = new Vector2(.5f, .5f);
            faceRect.anchoredPosition = Vector2.zero;
            faceRect.sizeDelta = faceSize;
            var face = faceRect.GetComponent<UnityEngine.UI.Image>();
            if (!face) face = faceRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            var gearRect = visual.Find("Gear") as RectTransform;
            var gearSize = gearRect && gearRect.rect.width > 0 && gearRect.rect.height > 0
                ? gearRect.rect.size : new Vector2(32, 32);
            if (!gearRect) gearRect = Node(visual, "Gear", 0, 0, gearSize.x, gearSize.y);
            gearRect.anchorMin = gearRect.anchorMax = gearRect.pivot = new Vector2(.5f, .5f);
            gearRect.anchoredPosition = Vector2.zero;
            gearRect.sizeDelta = gearSize;
            var gear = gearRect.GetComponent<UnityEngine.UI.Image>();
            if (!gear) gear = gearRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            gear.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Hyper_Casual_UI/Sprites/Icons/setting.png");
            gear.color = Color.white;
            gear.preserveAspect = true;
            gear.raycastTarget = false;
            gearRect.SetAsLastSibling();

            var feedback = button.GetComponent<MapButtonFeedback>();
            if (!feedback) feedback = button.gameObject.AddComponent<MapButtonFeedback>();
            feedback.Configure(button, face, null, null, visual);
            feedback.hoverOffset = new Vector2(0, 1);
            feedback.hoverScale = 1.04f;
            feedback.pressedOffset = new Vector2(0, -1);
            feedback.pressedScale = .96f;
            feedback.selectedScale = 1;
            feedback.selectedOffset = Vector2.zero;
            MapSelectionButtonPalette.Apply(button, false, true);
            // Animate only the artwork; the authored root remains the fixed pointer target.
            feedback.face.raycastTarget = false;
            EditorUtility.SetDirty(button);
            EditorUtility.SetDirty(feedback);
        }

        public static void ConfigureRaceHeader(NodleihiFlow flow, FrontendSettingsView view)
        {
            var race = flow.pages[(int)NodleihiPage.Race].transform;
            view.raceProgress = (RectTransform)race.Find("Progress");
            var rank = race.Find("Rank1") as RectTransform;
            if (!rank) return;
            rank.anchorMin = rank.anchorMax = rank.pivot = Vector2.one;
            var launcher = (RectTransform)view.launcher.transform;
            float inset = view.layoutSettings ? view.layoutSettings.menuInset.x + launcher.rect.width + view.layoutSettings.raceProgressGap : 90;
            rank.anchoredPosition = new Vector2(-inset, rank.anchoredPosition.y);
            EditorUtility.SetDirty(view);
        }
    }
}
