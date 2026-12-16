using System;
using System.IO;
using Noddsay.Core;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Nodleihi.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Focused regression: one shared settings launcher through menu navigation and an active race.</summary>
    [InitializeOnLoad]
    public static class FrontendSettingsReview
    {
        public const string DirectoryPath = "Artifacts/FrontendSettings";
        public const string Report = DirectoryPath + "/review.txt";
        private const string Key = "Noddsay.FrontendSettingsReview";
        private static bool active, countdownCaptured, splitCaptured, completedCaptured;
        private static int step, tutorial, captureCount, cameraReviewPhase;
        private static Vector3 preparationGearPosition;
        private static double entered;
        private static float openedAt;
        private static NodleihiFlow flow;
        private static FrontendSettingsView settings;
        private static Button settingsLauncher;
        private static GameObject settingsModal;
        private static RaceSession openedRace;
        static FrontendSettingsReview() { EditorApplication.playModeStateChanged += Changed; }
        [MenuItem("noddsay/Product/Review Frontend Settings")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first");
            Directory.CreateDirectory(DirectoryPath); File.WriteAllText(Report, "RUNNING\n");
            EditorSceneManager.OpenScene(Noddsay.Editor.StagePromotion.BootstrapScenePath);
            SessionState.SetBool(Key, true); EditorApplication.EnterPlaymode();
        }
        private static void Assert(bool condition, string text)
        {
            if (!condition) throw new InvalidOperationException(text);
            File.AppendAllText(Report, "PASS " + text + "\n");
        }
        private static void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            {
                SessionState.SetBool(Key, false); active = true; countdownCaptured = splitCaptured = completedCaptured = false; step = tutorial = cameraReviewPhase = 0;
                flow = null; openedRace = null;
                settings = null; settingsLauncher = null; settingsModal = null;
                entered = EditorApplication.timeSinceStartup; EditorApplication.update += Tick;
            }
            if (change == PlayModeStateChange.ExitingPlayMode && active) Finish("Play interrupted");
        }
        private static void Next() { step++; entered = EditorApplication.timeSinceStartup; }
        private static void Click(NodleihiPage page, string name) => flow.Find<Button>(page, name).onClick.Invoke();
        public static void Capture(string name)
        {
            Directory.CreateDirectory(DirectoryPath);
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(DirectoryPath + "/" + name + ".png"), 2);
        }
        private static void Tick()
        {
            if (!active || EditorApplication.isCompiling) return;
            try
            {
                if (EditorApplication.timeSinceStartup - entered > 90) throw new TimeoutException("step " + step);
                if (!flow) flow = Object.FindAnyObjectByType<NodleihiFlow>();
                if (!flow || EditorApplication.timeSinceStartup - entered < .7) return;
                if (flow.GetComponent<NodleihiOpeningVideo>() is { IsPlaying: true }) return;
                switch (step)
                {
                    case 0:
                        AppBootstrap.Instance.InputMode = MotionInputMode.Keyboard;
                        flow.tutorialPresentation.settings = Object.Instantiate(flow.tutorialPresentation.settings);
                        flow.tutorialPresentation.settings.secondsPerStep = 60;
                        Assert(flow.Current == NodleihiPage.Title && flow.frontendSettings, "Bootstrap loads shared settings");
                        var titleSound = flow.TryFind<Button>(NodleihiPage.Title, "Sound");
                        Assert(!titleSound || !titleSound.gameObject.activeSelf, "title has no sound shortcut");
                        settings = flow.frontendSettings;
                        settingsLauncher = flow.frontendSettings.launcher;
                        settingsModal = flow.optionsPanel;
                        Capture("title"); Next(); break;
                    case 1:
                        flow.frontendSettings.Open();
                        Assert(flow.optionsPanel.activeSelf, "settings opens above title");
                        CheckSettingsSkin();
                        bool sound = AudioListener.volume > 0;
                        var settingsView = flow.frontendSettings;
                        Assert(settingsView.volume && settingsView.volumeValue && settingsView.volume.gameObject.activeInHierarchy, "settings shows the volume slider");
                        var handleSize = settingsView.volume.handleRect.rect.size;
                        Assert(Mathf.Abs(handleSize.x - 32) < 1 && Mathf.Abs(handleSize.y - 32) < 1, "volume handle is a 32 px circle");
                        float level = settingsView.volume.value;
                        settingsView.volume.value = 1;
                        settingsView.soundOff.onClick.Invoke(); Assert(AudioListener.volume == 0, "sound OFF works");
                        CheckSoundSelection(settingsView.soundOff);
                        settingsView.soundOn.onClick.Invoke(); Assert(AudioListener.volume == 1, "sound ON works");
                        CheckSoundSelection(settingsView.soundOn);
                        settingsView.volume.value = .5f;
                        Assert(Mathf.Approximately(AudioListener.volume, .5f) && settingsView.volumeValue.text == "50%", "volume slider sets the level");
                        settingsView.soundOff.onClick.Invoke();
                        Assert(AudioListener.volume == 0 && Mathf.Approximately(settingsView.volume.value, .5f), "OFF keeps the volume level");
                        settingsView.volume.value = .8f;
                        Assert(Mathf.Approximately(AudioListener.volume, .8f) && !settingsView.soundOn.interactable, "raising the volume turns sound on");
                        settingsView.volume.value = level <= 0 ? 1 : level;
                        if (!sound) settingsView.soundOff.onClick.Invoke();
                        Capture("settings"); Next(); break;
                    case 2:
                        flow.frontendSettings.Close(); Click(NodleihiPage.Title, "Start");
                        Assert(flow.Current == NodleihiPage.Character && flow.frontendSettings.launcher.gameObject.activeSelf, "settings survives character navigation");
                        Next(); break;
                    case 3:
                        foreach (int choice in new[] { 1, 0, 3, 5 }) Click(NodleihiPage.Character, "Card" + choice);
                        Click(NodleihiPage.Character, "Map");
                        flow.TickCharacterMapTransition(2);
                        Assert(flow.Current == NodleihiPage.Map && flow.frontendSettings.launcher.gameObject.activeSelf, "settings survives map navigation");
                        var map = flow.pages[(int)NodleihiPage.Map].GetComponent<Noddsay.Nodleihi.MapSelection.MapSelectionPresentation>();
                        if (map) { map.cards[0].onClick.Invoke(); map.Tick(2); }
                        else Click(NodleihiPage.Map, "River");
                        Next(); break;
                    case 4:
                        if (flow.Current == NodleihiPage.Map)
                        {
                            var begin = flow.Find<Button>(NodleihiPage.Map, "Begin");
                            if (begin.interactable) begin.onClick.Invoke();
                            return;
                        }
                        Assert(flow.Current == NodleihiPage.Tutorial && !flow.frontendSettings.launcher.gameObject.activeSelf,
                            "settings hidden during tutorial " + (tutorial + 1));
                        Assert(flow.tutorialPresentation.next.interactable, "tutorial needs no player validation");
                        Capture("tutorial-" + tutorial);
                        Next(); break;
                    case 5:
                        if (!flow.Find<Button>(NodleihiPage.Tutorial, "Next").interactable) return;
                        Click(NodleihiPage.Tutorial, "Next"); tutorial++;
                        if (tutorial < NodleihiFlow.MotionCodes.Length) { step = 4; entered = EditorApplication.timeSinceStartup; }
                        else Next();
                        break;
                    case 6:
                        if (!flow.StageReady) return;
                        if (!ReviewPreparation()) return;
                        Assert(flow.Current == NodleihiPage.Camera && flow.frontendSettings.launcher.gameObject.activeSelf,
                            "settings available during camera preparation");
                        Assert(!flow.Find<Button>(NodleihiPage.Camera, "Back").gameObject.activeSelf,
                            "tutorial shortcut no longer floats beside the moving cameras");
                        Assert(settings.tutorial && settings.tutorialRow && settings.tutorialRow.activeSelf,
                            "tutorial is bound inside preparation settings");
                        CheckCameraChrome();
                        preparationGearPosition = settings.launcher.transform.position;
                        Click(NodleihiPage.Camera, "CheckPractice"); Next(); break;
                    case 7:
                        // Camera readiness now starts the countdown automatically; its fallback start button stays hidden.
                        if (!flow.RaceRunning)
                        {
                            var cameraPanel = flow.Find<RectTransform>(NodleihiPage.Camera, "TeamCamera0");
                            if (!completedCaptured && cameraPanel.GetComponent<CanvasGroup>().alpha == 1
                                && cameraPanel.Find("Team border").GetComponent<CanvasGroup>().alpha == 1)
                            { Capture("camera-complete"); completedCaptured = true; }
                            if (!splitCaptured && flow.CameraDockProgress > .45f && flow.CameraDockProgress < .8f)
                            {
                                CheckPreviewAspect(); Capture("camera-hidden-intro"); splitCaptured = true;
                                Assert(cameraPanel.GetComponent<CanvasGroup>().alpha == 0,
                                    "completed camera preview is hidden during the intro without sliding");
                                Assert((settings.launcher.transform.position - preparationGearPosition).sqrMagnitude < .01f,
                                    "settings stays fixed during the start presentation");
                            }
                            if (!countdownCaptured && flow.raceStartSignal && flow.raceStartSignal.Remaining == 2)
                            { Capture("countdown-hud"); countdownCaptured = true; }
                            return;
                        }
                        CheckCameraChrome();
                        CheckPreviewAspect();
                        Assert(flow.Current == NodleihiPage.Race && flow.CameraDocked, "camera preparation automatically starts race");
                        Assert(flow.frontendSettings == settings
                            && flow.frontendSettings.launcher == settingsLauncher
                            && flow.optionsPanel == settingsModal,
                            "race reuses the menu's settings component, launcher and modal");
                        Assert(flow.frontendSettings.launcher.gameObject.activeInHierarchy, "shared gear is visible during race");
                        var launcher = (RectTransform)flow.frontendSettings.launcher.transform;
                        Assert(Mathf.Approximately(launcher.rect.width, launcher.rect.height), "race gear keeps the circular button layout");
                        var progress = flow.frontendSettings.raceProgress;
                        Assert(launcher.anchorMin == Vector2.one && launcher.anchorMax == Vector2.one
                            && launcher.pivot == Vector2.one && launcher.anchoredPosition == -settings.layoutSettings.menuInset
                            && (launcher.position - preparationGearPosition).sqrMagnitude < .01f,
                            "race settings stays at the same top-right position as the menu and preparation");
                        foreach (var view in flow.pages[(int)NodleihiPage.Race].GetComponentsInChildren<RaceComboView>())
                            Assert(!view.caption.gameObject.activeSelf && !view.transform.Find("CaptionPlate").gameObject.activeSelf
                                && view.valueLabel.text == "SYNC", "SYNC replaces the counter without a caption panel");
                        foreach (var view in flow.pages[(int)NodleihiPage.Race].GetComponentsInChildren<RaceSosView>())
                            Assert(view.transform.Find("WarningIcon").GetComponent<Image>().sprite == view.style.sosWarningSprite,
                                "SOS uses the shared warning sprite");
                        flow.Stage.KeyboardSource.Input.Stroke(1); flow.Stage.KeyboardSource.Input.Stroke(2);
                        Next(); break;
                    case 8:
                        // The common race HUD reveals rank only after accepted input.
                        if (!flow.Race.HasAppliedStroke)
                        {
                            flow.Stage.KeyboardSource.Input.Stroke(1); flow.Stage.KeyboardSource.Input.Stroke(2);
                            return;
                        }
                        var rank = (RectTransform)flow.Find<RaceRankView>(NodleihiPage.Race, "Rank1").transform;
                        var gear = (RectTransform)flow.frontendSettings.launcher.transform;
                        var rankCorners = new Vector3[4]; var gearCorners = new Vector3[4];
                        rank.GetWorldCorners(rankCorners); gear.GetWorldCorners(gearCorners);
                        Assert(rank.gameObject.activeInHierarchy && rankCorners[2].x < gearCorners[0].x,
                            "right rank leaves room for the fixed top-right settings button");
                        Capture("race-gear"); Next(); break;
                    case 9:
                        openedRace = flow.Race; openedAt = openedRace.Elapsed;
                        captureCount = Resources.FindObjectsOfTypeAll<WebCamTexture>().Length;
                        flow.frontendSettings.launcher.onClick.Invoke();
                        Assert(flow.optionsPanel.activeInHierarchy, "race gear opens the existing settings modal");
                        Assert(flow.optionsPanel.transform.GetSiblingIndex() == flow.optionsPanel.transform.parent.childCount - 1,
                            "settings modal renders above the race HUD");
                        Next(); break;
                    case 10:
                        Assert(flow.Race == openedRace && flow.RaceRunning && openedRace.Elapsed > openedAt,
                            "opening settings preserves the live race and its running clock");
                        Assert(Resources.FindObjectsOfTypeAll<WebCamTexture>().Length == captureCount,
                            "opening settings does not create a separate camera capture");
                        Capture("race-settings"); Next(); break;
                    case 11:
                        flow.frontendSettings.close.onClick.Invoke();
                        Assert(!flow.optionsPanel.activeSelf && flow.Race == openedRace && flow.RaceRunning,
                            "closing settings returns to the same running race");
                        Assert(flow.frontendSettings.launcher.gameObject.activeInHierarchy, "gear remains available after closing settings");
                        Next(); break;
                    case 12:
                        settings.Open();
                        Assert(settings.home.interactable, "return-to-title is available during a race");
                        Assert(UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject == settings.close.gameObject,
                            "opening settings focuses close, never game exit");
                        Capture("game-actions"); Next(); break;
                    case 13:
                        settings.home.onClick.Invoke();
                        Assert(flow.Current == NodleihiPage.Title && !flow.RaceRunning && !flow.StageReady && !settings.modal.activeSelf,
                            "return-to-title uses normal navigation to stop the race, release the stage and close settings");
                        Assert(!settings.home.interactable, "return-to-title is disabled on the title page");
                        Finish(null); break;

                }
            }
            catch (Exception error) { Finish(error.ToString()); }
        }
        private static void CheckSettingsSkin()
        {
            Canvas.ForceUpdateCanvases();
            var board = settings.modal.transform.Find("SettingsBoard");
            Assert(board.Find("Face").GetComponent<Image>().sprite.name == "Claim reward popup" && !board.Find("Wood"),
                "settings uses the character/map Hyper Casual panel without wooden chrome");
            var row = settings.quit.transform.parent;
            Assert(row == settings.home.transform.parent && row.GetComponent<HorizontalLayoutGroup>() && row.Find("GameLabel"),
                "game exit and return-to-title share a labelled game row");
            Assert(board.GetComponent<VerticalLayoutGroup>() && board.GetComponent<ContentSizeFitter>(),
                "settings sections use standard layout groups and content sizing");
            var cameraSection = board.Find("CameraSection");
            Assert(cameraSection.GetChild(0).name == "CameraLabel" && cameraSection.GetChild(1).name == "DeviceRow",
                "camera section keeps its heading above the device controls after repeated setup");
            Assert(Mathf.Abs(settings.quit.transform.position.y - settings.home.transform.position.y) < .1f,
                "game actions align side by side");
            foreach (var button in new[] { settings.close, settings.soundOn, settings.soundOff, settings.previousCamera, settings.nextCamera, settings.quit, settings.home, settings.tutorial })
            {
                var feedback = button.GetComponent<MapSelection.MapButtonFeedback>();
                Assert(feedback && feedback.face is Image image && image.sprite
                    && AssetDatabase.GetAssetPath(image.sprite).StartsWith("Assets/Hyper_Casual_UI/"),
                    button.name + " uses the shared UI pack");
            }
        }
        private static void CheckSoundSelection(Button selected)
        {
            var feedback = selected.GetComponent<MapSelection.MapButtonFeedback>();
            feedback.Tick(0);
            Assert(!selected.interactable && ((Image)feedback.face).sprite == feedback.normalSprite
                && ((Image)feedback.face).material == feedback.face.defaultMaterial,
                "selected sound option uses the gold pack state");
        }
        private static bool ReviewPreparation()
        {
            switch (cameraReviewPhase)
            {
                case 0:
                    var launcher = (RectTransform)settings.launcher.transform;
                    Assert(launcher.anchorMin == Vector2.one && launcher.anchorMax == Vector2.one
                        && launcher.anchoredPosition == -settings.layoutSettings.menuInset,
                        "preparation settings stays at the top-right edge");
                    var shade = flow.Find<RectTransform>(NodleihiPage.Camera, "Recognition shade");
                    Assert(shade.anchorMin == Vector2.zero && shade.anchorMax == Vector2.one
                        && shade.sizeDelta == Vector2.zero && shade.GetComponent<Graphic>().color.a > .5f,
                        "recognition dimming covers the whole screen behind the opaque cameras");
                    CheckPreviewAspect(); Capture("camera-preparation"); break;
                case 1:
                    settings.Open(); Capture("camera-settings"); break;
                case 2:
                    settings.tutorial.onClick.Invoke();
                    Assert(flow.Current == NodleihiPage.Tutorial && !settings.modal.activeSelf,
                        "settings tutorial action follows the existing tutorial route and closes the modal");
                    Click(NodleihiPage.Tutorial, "Skip"); break;
                case 3:
                    Click(NodleihiPage.Camera, "Ready0"); Click(NodleihiPage.Camera, "Ready2"); break;
                case 4:
                    for (int player = 0; player < 4; player++)
                        Assert(flow.Find<RectTransform>(NodleihiPage.Camera, "Ready" + player).Find("Token").gameObject.activeSelf == (player == 0 || player == 2),
                            "check token matches recognized player " + (player + 1));
                    Capture("camera-partial-ready"); break;
                case 5:
                    flow.Stage.KeyboardSource.Input.SetTracking(1, TrackingState.Lost); break;
                case 6:
                    Assert(flow.Find<RectTransform>(NodleihiPage.Camera, "Ready0").Find("Token").gameObject.activeSelf && !flow.RaceRunning,
                        "completed player keeps the check token after tracking loss while unverified players still block start");
                    flow.Stage.KeyboardSource.Input.SetTracking(1, TrackingState.Tracked); break;
                default: return true;
            }
            cameraReviewPhase++; entered = EditorApplication.timeSinceStartup;
            return false;
        }
        private static void CheckPreviewAspect()
        {
            var texture = flow.Stage.Feed.Current;
            float aspect = texture ? texture.width / (float)texture.height : flow.cameraUiSettings.fallbackAspect;
            var page = flow.Current == NodleihiPage.Race ? NodleihiPage.Race : NodleihiPage.Camera;
            for (int team = 0; team < 2; team++)
            {
                var card = flow.Find<RectTransform>(page, (page == NodleihiPage.Race ? "RaceCamera" : "TeamCamera") + team);
                var raw = card.Find("Feed").GetComponent<RawImage>();
                Assert(Mathf.Abs(raw.rectTransform.rect.width / raw.rectTransform.rect.height - aspect * .5f) < .001f,
                    "team " + team + " keeps the source half-frame aspect on " + page);
                if (texture) Assert(raw.uvRect == VisionCameraFeed.ToUv(CameraPreviewLayout.Region(team), flow.Stage.Feed.IsMirrored),
                    "team " + team + " keeps its complete, constant texture region");
            }
        }
        private static void CheckCameraChrome()
        {
            for (int team = 0; team < 2; team++)
            {
                var preparation = flow.Find<RectTransform>(NodleihiPage.Camera, "TeamCamera" + team);
                var race = flow.Find<RectTransform>(NodleihiPage.Race, "RaceCamera" + team);
                Assert(preparation.GetComponent<Mask>() && !preparation.GetComponent<Mask>().showMaskGraphic
                    && preparation.GetComponent<CameraPreviewShape>().enabled && !preparation.Find("Face").gameObject.activeSelf,
                    "camera preparation clips video to the rounded mask without old chrome");
                var shape = preparation.GetComponent<CameraPreviewShape>();
                Assert(shape.roundLeft == (team == 0) && shape.roundRight == (team == 1),
                    "joined preparation preview rounds only the outer corners");
                var raceShape = race.GetComponent<CameraPreviewShape>();
                Assert(race.GetComponent<Mask>() && raceShape.roundLeft && raceShape.roundRight,
                    "race preview rounds all four corners");
                var well = preparation.Find("Camera well").GetComponent<Graphic>();
                Assert(well.color == race.Find("Camera well").GetComponent<Graphic>().color && well.color.a == 1,
                    "preparation and race camera surfaces are fully opaque");
                if (flow.CameraDocked)
                {
                    Assert(preparation.GetComponent<CanvasGroup>().alpha == 0 && race.GetComponent<CanvasGroup>().alpha == 1,
                        "hidden central preview switches directly to opaque race previews");
                    Assert(race.localScale == Vector3.one, "race preview uses its own aspect-correct geometry");
                }
            }
        }
        private static void Finish(string error)
        {
            active = false; EditorApplication.update -= Tick;
            File.AppendAllText(Report, error == null ? "SUCCESS\n" : "FAIL " + error + "\n");
            Debug.Log("[FrontendSettingsReview] " + (error ?? "SUCCESS"));
            EditorApplication.isPlaying = false;
        }
    }
}
