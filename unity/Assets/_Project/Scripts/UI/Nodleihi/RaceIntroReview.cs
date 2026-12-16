#if RACE_INTRO_REVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Noddsay.Core;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Nodleihi.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi
{
    /// <summary>Opt-in review player: real Bootstrap/Frontend/stage, fake gestures, actual rendered frames.</summary>
    public sealed class RaceIntroReview : MonoBehaviour
    {
        private NodleihiFlow flow;
        private readonly List<string> checks = new List<string>();
        private readonly List<string> timestamps = new List<string>();
        private string output;
        private bool recording, failed;
        private float captureStart;
        private int frame;
        private RaceStageRoot Stage => flow.Stage;
        private FakeMotionSource Fake => Stage.KeyboardSource;
        private string Count => flow.Find<TMP_Text>(NodleihiPage.Camera, "Countdown").text;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!Environment.GetCommandLineArgs().Contains("--race-intro-review")
                && !File.Exists(Path.Combine(Application.dataPath, "../run-intro-review.flag"))) return;
            var go = new GameObject("Race intro review (test player only)");
            DontDestroyOnLoad(go); go.AddComponent<RaceIntroReview>();
        }

        private void Awake()
        {
            output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Artifacts/Camera155"));
            Directory.CreateDirectory(Path.Combine(output, "frames"));
            Application.runInBackground = true;
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            Application.logMessageReceived += OnLog;
        }
        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
            { failed = true; checks.Add("ERROR " + message); }
        }
        private void Check(bool condition, string description)
        {
            checks.Add((condition ? "PASS " : "FAIL ") + description);
            if (!condition) { failed = true; Finish(); throw new InvalidOperationException(description); }
        }
        private IEnumerator Until(Func<bool> predicate, string description, float timeout = 60)
        {
            float start = Time.realtimeSinceStartup;
            while (!predicate() && Time.realtimeSinceStartup - start < timeout) yield return null;
            Check(predicate(), description);
        }
        private void Confirm() => flow.Find<Button>(NodleihiPage.Camera, "CheckPractice").onClick.Invoke();
        private void Held(string label)
        {
            Check(Stage.Race.State == RaceState.Holding && Stage.Race.Elapsed == 0 && !Stage.Driver.StrokesEnabled
                && Stage.Boat(0).Body.isKinematic && Stage.Boat(1).Body.isKinematic, label + ": both boats and clock held");
        }
        private void Front(string label)
        {
            Check(flow.RaceIntro.Phase == RaceIntroPhase.WaitingForRecognition && Stage.Camera(0).enabled
                && !Stage.Camera(1).enabled && Stage.Camera(0).rect == new Rect(0, 0, 1, 1), label + ": one full-screen front camera");
            Check(Count == "", label + ": no stale countdown");
            Held(label);
        }
        private IEnumerator ContinueAfterLossAt(RaceIntroPhase phase)
        {
            Confirm();
            yield return Until(() => flow.RaceIntro.Phase == phase, "reached " + phase);
            Held(phase.ToString());
            if (phase != RaceIntroPhase.Ready) Check(Count == "", "no countdown during " + phase);
            Fake.Input.SetTracking(2, TrackingState.Lost);
            yield return null; yield return null;
            Check(flow.RaceIntro.Phase != RaceIntroPhase.WaitingForRecognition,
                "completed verification survives tracking loss during " + phase);
            flow.Navigate(NodleihiPage.Tutorial);
            Check(!flow.StageReady && !flow.Stage, "tutorial releases the stage and input after " + phase);
            flow.Navigate(NodleihiPage.Camera);
            yield return Until(() => flow.StageReady, "camera preparation reloads after " + phase);
            Front("new preparation resets verification after " + phase);
            Fake.Input.SetTracking(2, TrackingState.Tracked);
            yield return null;
        }
        private IEnumerator Start()
        {
            StartCoroutine(Watchdog());
            yield return Until(() => (flow = FindFirstObjectByType<NodleihiFlow>()) != null, "Frontend loaded");
            yield return Until(() => !(flow.GetComponent<NodleihiOpeningVideo>() is { IsPlaying: true }), "opening finishes before frontend interaction");
            yield return null;
            AppBootstrap.Instance.InputMode = MotionInputMode.Keyboard;
            Check(flow.frontendSettings && flow.frontendSettings.launcher.gameObject.activeInHierarchy, "shared settings available on title");
            flow.Find<Button>(NodleihiPage.Title, "Start").onClick.Invoke();
            yield return Until(() => flow.Current == NodleihiPage.Character && flow.IsOffline, "account-free start reaches character selection");
            foreach (int index in Enumerable.Range(0, flow.characters.Length).Where(i => flow.characters[i] && flow.characters[i].rowerPrefab).Take(4))
            { flow.SelectCharacter(index); }
            flow.Find<Button>(NodleihiPage.Character, "Map").onClick.Invoke();
            flow.TickCharacterMapTransition(2);
            flow.Find<Button>(NodleihiPage.Map, "Begin").onClick.Invoke();
            yield return Until(() => flow.Current == NodleihiPage.Tutorial, "tutorial is shown before camera preparation");
            Check(!flow.StageReady && !flow.river.IsLoaded && !flow.river.IsLoading, "tutorial does not activate a stage or camera");
            for (int step = 0; step < NodleihiFlow.MotionCodes.Length; step++) flow.NextTutorial();
            yield return Until(() => flow.StageReady, "selected stage loads for camera recognition");
            Check(flow.raceIntroSettings && flow.RaceIntro, "serialized intro profile connected");
            Check(flow.frontendSettings.launcher.gameObject.activeSelf, "shared settings available during recognition and intro");
            Check(flow.pages[(int)NodleihiPage.Camera].GetComponentsInChildren<CameraPlayerDivider>(true).Length == Stage.TeamCount,
                "develop camera player dividers retained alongside intro");
            Front("initial recognition");
            CheckRelativeFraming();
            Check(FindObjectsByType<AudioListener>().Count(a => a.isActiveAndEnabled) == 1, "one AudioListener");
            yield return ContinueAfterLossAt(RaceIntroPhase.Orbiting);
            yield return ContinueAfterLossAt(RaceIntroPhase.Splitting);
            yield return ContinueAfterLossAt(RaceIntroPhase.Ready);

            Confirm();
            yield return Until(() => Count == "3", "automatic countdown after split");
            flow.Navigate(NodleihiPage.Tutorial);
            Check(flow.RaceIntro.Phase == RaceIntroPhase.Inactive && !flow.StageReady && !flow.Stage, "back navigation releases camera preparation");
            flow.Navigate(NodleihiPage.Camera);
            yield return Until(() => flow.StageReady, "camera preparation reloads after leaving the countdown");
            yield return new WaitForSecondsRealtime(flow.rules.CountdownSeconds + .2f);
            Front("re-entry cancels old countdown coroutine");

            // Successful take for the user: recognition -> orbit -> split -> countdown -> gameplay.
            recording = true; captureStart = Time.realtimeSinceStartup;
            StartCoroutine(Capture());
            yield return new WaitForSecondsRealtime(2);
            for (int player = 1; player <= 4; player++)
            {
                Fake.Input.DetectGesture(player, MotionCode.CircleO);
                yield return new WaitForSecondsRealtime(.45f);
            }
            yield return Until(() => flow.RaceIntro.Phase == RaceIntroPhase.Splitting, "recorded rear-centre arrival");
            Check(Count == "" && Stage.Camera(0).rect.width == .5f && Stage.Camera(1).rect.x == .5f, "split begins before countdown");
            yield return Until(() => Count == "3", "countdown 3"); Held("countdown 3");
            yield return Until(() => Count == "2", "countdown 2"); Held("countdown 2");
            yield return Until(() => Count == "1", "countdown 1"); Held("countdown 1");
            yield return Until(() => flow.RaceRunning, "race begins automatically");
            Check(Stage.Camera(0).rect.width == .5f && Stage.Camera(1).rect.x == .5f, "gameplay preserves split");
            Check(Stage.Follow(0).enabled && Stage.Follow(1).enabled && Stage.Driver.StrokesEnabled, "chase cameras and input handed back");
            Check(flow.pages[(int)NodleihiPage.Race].GetComponentsInChildren<RaceComboView>(true).Length == Stage.TeamCount,
                "develop combo HUD retained on both teams after intro");
            Vector3 before0 = Stage.Boat(0).transform.position, before1 = Stage.Boat(1).transform.position;
            for (int beat = 0; beat < 6; beat++)
            {
                for (int player = 1; player <= 4; player++) Fake.Input.Stroke(player);
                yield return new WaitForSecondsRealtime(.4f);
            }
            Check(Vector3.Distance(before0, Stage.Boat(0).transform.position) > .1f && Vector3.Distance(before1, Stage.Boat(1).transform.position) > .1f, "both boats move after start");
            recording = false;
            yield return null;
            flow.Navigate(NodleihiPage.Character);
            yield return Until(() => !flow.river.IsLoaded && !flow.river.IsLoading, "stage unloads on exit");
            Finish();
        }
        private void CheckRelativeFraming()
        {
            var boats = new[] { Stage.Boat(0).transform, Stage.Boat(1).transform };
            var poses = boats.Select(b => new Pose(b.position, b.rotation)).ToArray();
            Vector3 cameraPosition = Stage.Camera(0).transform.position;
            var rotation = Quaternion.Euler(0, 67, 0);
            var translation = new Vector3(31, 7, -19);
            try
            {
                for (int i = 0; i < boats.Length; i++)
                    boats[i].SetPositionAndRotation(rotation * poses[i].position + translation, rotation * poses[i].rotation);
                flow.RaceIntro.Begin(Stage, flow.raceIntroSettings);
                Check(Vector3.Distance(Stage.Camera(0).transform.position, rotation * cameraPosition + translation) < .01f,
                    "front framing follows translated and rotated boats (no world-coordinate dependency)");
            }
            finally
            {
                for (int i = 0; i < boats.Length; i++) boats[i].SetPositionAndRotation(poses[i].position, poses[i].rotation);
                flow.RaceIntro.Begin(Stage, flow.raceIntroSettings);
            }
            foreach (float seconds in new[] { flow.raceIntroSettings.closeInSeconds, flow.raceIntroSettings.greetingSeconds,
                flow.raceIntroSettings.teamMoveSeconds, flow.raceIntroSettings.greetingSeconds, flow.raceIntroSettings.pullBackSeconds, flow.raceIntroSettings.orbitSeconds })
                flow.RaceIntro.Tick(true, seconds+.001f);
            Vector3 centre = (boats[0].position + boats[1].position) * .5f;
            Vector3 left = Stage.Camera(0).WorldToViewportPoint(centre), right = Stage.Camera(1).WorldToViewportPoint(centre);
            Check(Mathf.Abs(left.x * .5f - (right.x * .5f + .5f)) < .001f && Mathf.Abs(left.y - right.y) < .001f,
                "first split frame preserves one continuous projection across the seam");
            flow.RaceIntro.Tick(false, 0);
        }
        private IEnumerator Capture()
        {
            while (recording)
            {
                yield return new WaitForEndOfFrame();
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (!shot) { failed = true; checks.Add("FAIL render surface unavailable for capture"); Finish(); yield break; }
                string name = "frame-" + (frame++).ToString("D05") + ".jpg";
                File.WriteAllBytes(Path.Combine(output, "frames", name), shot.EncodeToJPG(90));
                Destroy(shot);
                timestamps.Add(name + "\t" + (Time.realtimeSinceStartup - captureStart).ToString("F6", CultureInfo.InvariantCulture));
            }
            File.WriteAllLines(Path.Combine(output, "frames.tsv"), timestamps);
        }
        private IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(180);
            failed = true; checks.Add("FAIL review timed out"); recording = false; Finish();
        }
        private void Finish()
        {
            File.WriteAllLines(Path.Combine(output, "review.txt"), new[] { failed ? "FAIL" : "PASS", "Real development player; simulated gestures; no webcam or account request." }.Concat(checks));
            Application.Quit(failed ? 1 : 0);
        }
        private void OnDestroy() => Application.logMessageReceived -= OnLog;
    }
}
#endif
