using System;
using System.Collections.Generic;
using System.IO;
using Noddsay.Nodleihi;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Exercise the real Bootstrap opening, including playback while game time is paused.</summary>
    [InitializeOnLoad]
    public static class OpeningVideoReview
    {
        private const string Key = "Nodleihi.OpeningReview";
        private const string Output = "output/opening-review/";
        private static NodleihiFlow flow;
        private static NodleihiOpeningVideo opening;
        private static double started, transitionAt;
        private static bool first, last, middle, zoomed, finishing, aligned;
        private static bool skip;
        private static string Report => Output + (skip ? "skip-checks.txt" : "checks.txt");
        static OpeningVideoReview() { EditorApplication.playModeStateChanged += Changed; }
        [MenuItem("noddsay/Nodleihi/Review Opening Video")]
        public static void Run()
        { Run(false); }
        [MenuItem("noddsay/Nodleihi/Review Opening Skip")]
        public static void RunSkip() { Run(true); }
        private static void Run(bool skipMovie)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            Directory.CreateDirectory(Output);
            skip = skipMovie; SessionState.SetBool(Key + ".Skip", skip);
            File.WriteAllText(Report, "RUNNING\n");
            SessionState.SetBool(Key, true); EditorApplication.EnterPlaymode();
        }
        private static void Changed(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            {
                flow = null; opening = null; first = last = middle = zoomed = finishing = aligned = false;
                started = EditorApplication.timeSinceStartup; transitionAt = 0;
                Time.timeScale = 0; EditorApplication.update += Tick;
            }
            if (state == PlayModeStateChange.ExitingPlayMode)
            { EditorApplication.update -= Tick; Time.timeScale = 1; SessionState.SetBool(Key, false); }
        }
        private static void Check(bool success, string message)
        {
            File.AppendAllText(Report, (success ? "PASS " : "FAIL ") + message + "\n");
            if (!success) throw new InvalidOperationException(message);
        }
        private static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup - started > 40) throw new TimeoutException("Opening did not finish.");
                if (!flow) flow = UnityEngine.Object.FindAnyObjectByType<NodleihiFlow>();
                if (!flow) return;
                if (!opening) opening = flow.GetComponent<NodleihiOpeningVideo>();
                if (!opening || !opening.HasPlayed) return;
                skip = SessionState.GetBool(Key + ".Skip", false);
                var player = opening.GetComponent<VideoPlayer>();
                if (!first && (skip || player.frame > 15))
                {
                    Check(opening.IsPlaying && opening.overlay.activeSelf, "Opening is the first visible screen.");
                    Check(!flow.canvasRoot.GetComponent<CanvasGroup>().interactable, "Menu input blocked during movie.");
                    Check(opening.skipButton.IsInteractable(), "Skip stays clickable while menu input is blocked.");
                    if (!skip) Check(player.audioOutputMode == VideoAudioOutputMode.Direct && player.audioTrackCount > 0, "Original audio track enabled.");
                    Check(!flow.pages[0].GetComponent<NodleihiTitleVideo>().IsPlaying, "Title loop waits for handoff.");
                    first = true;
                    if (skip) ClickSkip();
                    else ScreenCapture.CaptureScreenshot(Output + "01-opening.png");
                }
                if (!last && player.time > 9.5)
                { ScreenCapture.CaptureScreenshot(Output + "02-final-frame.png"); last = true; }
                if (opening.IsTransitioning && transitionAt == 0) transitionAt = EditorApplication.timeSinceStartup;
                double elapsed = transitionAt == 0 ? 0 : EditorApplication.timeSinceStartup - transitionAt;
                if (!middle && elapsed > (skip ? .33 : .55))
                {
                    if (!skip)
                    {
                        Check(!opening.whiteReveal.gameObject.activeSelf && opening.surface.enabled, "Default logo animation retains the video background without white or clouds.");
                        Check(opening.surface.material.GetFloat("_EraseLogo") == 1, "Only the baked corner logo is removed beneath the moving logo.");
                    }
                    else Check(opening.whiteReveal.gameObject.activeSelf && !opening.movingLogo.gameObject.activeSelf, "Only Skip uses the cloud transition, without the default logo animation.");
                    ScreenCapture.CaptureScreenshot(Output + (skip ? "skip-white-spread.png" : "03-logo-moving.png")); middle = true;
                }
                bool revealStarted = skip
                    ? opening.IsTransitioning && !opening.surface.enabled && opening.whiteReveal.gameObject.activeSelf
                    : elapsed > opening.zoomDuration + .04;
                if (!zoomed && revealStarted)
                { ScreenCapture.CaptureScreenshot(Output + (skip ? "skip-title-reveal.png" : "04-logo-arrived.png")); zoomed = true; }
                if (!skip && !aligned && opening.IsPlaying && opening.overlayGroup.alpha < .999f)
                {
                    var parent = (RectTransform)opening.movingLogo.transform.parent;
                    Vector2 scale = parent.rect.size / new Vector2(1280, 720);
                    Vector2 target = new Vector2(opening.titleLogo.center.x * scale.x, -opening.titleLogo.center.y * scale.y);
                    Check(Vector2.Distance(opening.movingLogo.rectTransform.anchoredPosition, target) < .5f &&
                        Vector2.Distance(opening.movingLogo.rectTransform.sizeDelta, opening.titleLogo.size * scale) < .5f,
                        "Opening logo matches the title logo position and size before the dissolve.");
                    aligned = true;
                }
                if (opening.IsPlaying || finishing) return;
                finishing = true;
                Check(first && (skip || last) && middle && zoomed, skip ? "Skip completes white spread and reveal." : "Decoded movie reaches its end, then animates logo.");
                if (!skip) Check(aligned, "Exact logo alignment verified during the handoff.");
                Check(Time.timeScale == 0 && !opening.overlay.activeSelf, "Handoff completes using unscaled time and removes overlay.");
                Check(flow.canvasRoot.GetComponent<CanvasGroup>().interactable, "Menu input restored.");
                Check(flow.pages[0].GetComponent<NodleihiTitleVideo>().enabled, "Existing rowing title loop restored.");
                ScreenCapture.CaptureScreenshot(Output + "05-game-start.png");
                flow.Find<Button>(NodleihiPage.Title, "Start").onClick.Invoke();
                Check(flow.Current == NodleihiPage.Character, "Game Start opens character selection.");
                flow.Navigate(NodleihiPage.Title); opening.Play();
                Check(!opening.IsPlaying && !opening.overlay.activeSelf, "Returning home does not replay the opening.");
                Time.timeScale = 1;
                File.AppendAllText(Report, "COMPLETE\n");
                EditorApplication.update -= Tick; SessionState.SetBool(Key, false);
            }
            catch (Exception e)
            {
                File.AppendAllText(Report, "FAIL " + e + "\n");
                Time.timeScale = 1; EditorApplication.update -= Tick; SessionState.SetBool(Key, false);
                Debug.LogException(e);
            }
        }

        private static void ClickSkip()
        {
            Canvas.ForceUpdateCanvases();
            var button = (RectTransform)opening.skipButton.transform;
            var eventSystem = EventSystem.current;
            var pointer = new PointerEventData(eventSystem)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, button.TransformPoint(button.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            eventSystem.RaycastAll(pointer, hits);
            Check(hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(button), "Pointer raycast reaches Skip as soon as the opening appears.");
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }
    }
}
