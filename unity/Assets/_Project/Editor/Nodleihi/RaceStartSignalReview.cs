using System;
using System.IO;
using System.Linq;
using Noddsay.Core;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Nodleihi.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>
    /// Bootstrap regression for the shared race-start signal. Real frontend, cameras, race and boats;
    /// only gestures/tracking are simulated through the existing keyboard motion source.
    /// </summary>
    [InitializeOnLoad]
    public static class RaceStartSignalReview
    {
        public const string DirectoryPath = "Artifacts/RaceStartSignal";
        public const string Report = DirectoryPath + "/review.txt";
        private const string Key = "Noddsay.RaceStartSignalReview";
        private static bool active, raceObserved, introTrackingLost;
        private static int step, tutorial, observedVisual;
        private static double entered, visualEntered, raceObservedAt;
        private static float raceStartElapsed;
        private static RaceIntroPhase observedIntro;
        private static Vector3 greetingHand;
        private static double greetingAt;
        private static int wavedTeams;
        private static NodleihiFlow flow;
        private static RaceStartSignalView signal;
        private static RaceStageRoot Stage => flow.Stage;
        private static FakeMotionSource Fake => Stage.KeyboardSource;

        static RaceStartSignalReview() { EditorApplication.playModeStateChanged += Changed; }

        [MenuItem("noddsay/Product/Review Race Start Signal")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new InvalidOperationException("Save or discard the open scene first.");
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(Report, "RUNNING\nScope: Bootstrap flow with simulated motion; no real webcam validation.\n");
            EditorSceneManager.OpenScene(Noddsay.Editor.StagePromotion.BootstrapScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        private static void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            {
                SessionState.SetBool(Key, false);
                active = true; raceObserved = introTrackingLost = false; step = tutorial = 0; observedVisual = int.MinValue; flow = null; signal = null;
                entered = EditorApplication.timeSinceStartup;
                observedIntro = RaceIntroPhase.Inactive; wavedTeams = 0;
                EditorApplication.update -= Tick;
                EditorApplication.update += Tick;
                Application.logMessageReceived += OnLog;
            }
            if (change == PlayModeStateChange.ExitingPlayMode && active) Finish("Play interrupted.");
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            // The optional Unity AI Assistant relay can exhaust localhost ports during repeated Play.
            // Its infrastructure error is unrelated to either the game or the rendered signal.
            if (message.StartsWith("connection.state_change", StringComparison.Ordinal)) return;
            if (active && (type == LogType.Error || type == LogType.Exception || type == LogType.Assert))
                Finish(type + ": " + message + "\n" + stack);
        }

        private static void Assert(bool condition, string text)
        {
            if (!condition) throw new InvalidOperationException(text);
            File.AppendAllText(Report, "PASS " + text + "\n");
        }

        private static void Next() { step++; entered = EditorApplication.timeSinceStartup; }

        private static void Click(NodleihiPage page, string name)
        {
            var button = flow.Find<Button>(page, name);
            Assert(button.gameObject.activeInHierarchy && button.interactable, page + "/" + name + " available");
            button.onClick.Invoke();
        }

        private static void Held(string label)
        {
            Assert(Stage.Race.State == RaceState.Holding && Stage.Race.Elapsed == 0 && !Stage.Driver.StrokesEnabled
                && Stage.Boat(0).Body.isKinematic && Stage.Boat(1).Body.isKinematic,
                label + ": both boats, rowing input and race clock remain held");
        }

        private static void CheckStep(int remaining)
        {
            Assert(flow.Current == NodleihiPage.Camera && signal.IsVisible && !signal.IsShowingStart
                && signal.Remaining == remaining, "visible traffic-light countdown " + remaining);
            Assert(flow.RaceIntro.IsReady && flow.CameraDocked, "countdown " + remaining + " follows completed camera split");
            Assert(signal.signal.LitCount == 4 - remaining, "countdown " + remaining + " lights exactly " + (4 - remaining) + " lamps");
            Assert(flow.Find<TMP_Text>(NodleihiPage.Camera, "Countdown").text == remaining.ToString(),
                "countdown " + remaining + " agrees with the authoritative flow");
            Held("countdown " + remaining);
        }

        private static void Capture(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(DirectoryPath + "/" + name + ".png"), 2);
            File.AppendAllText(Report, "CAPTURE " + name + ".png\n");
        }

        private static bool VisualSettled(int phase, float delay)
        {
            if (observedVisual != phase)
            {
                observedVisual = phase; visualEntered = EditorApplication.timeSinceStartup;
                return false;
            }
            // Capture after the entrance animation has had rendered frames, not on its zero-alpha first frame.
            return EditorApplication.timeSinceStartup - visualEntered >= delay;
        }

        private static void Tick()
        {
            if (!active || EditorApplication.isCompiling) return;
            try
            {
                double elapsed = EditorApplication.timeSinceStartup - entered;
                if (elapsed > 90) throw new TimeoutException("step " + step);
                if (!flow) flow = Object.FindFirstObjectByType<NodleihiFlow>();
                if (!flow || !flow.isActiveAndEnabled) return;
                if (flow.GetComponent<NodleihiOpeningVideo>() is { IsPlaying: true }) return;
                switch (step)
                {
                    case 0:
                        if (elapsed < .3) return;
                        AppBootstrap.Instance.InputMode = MotionInputMode.Keyboard;
                        Assert(flow.Current == NodleihiPage.Title, "Bootstrap starts on title");
                        signal = flow.raceStartSignal;
                        Assert(signal && !signal.IsVisible, "shared start signal is assigned and hidden on title");
                        Assert(signal.style && signal.signal && signal.housingGroup && signal.startGroup && signal.startLabel,
                            "start signal presentation references are assigned");
                        Assert(flow.GetComponentsInChildren<RaceStartSignalView>(true).Length == 1, "one shared start signal");
                        var passThrough = signal.GetComponent<CanvasGroup>();
                        Assert(passThrough && !passThrough.blocksRaycasts && !passThrough.interactable
                            && !signal.housingGroup.blocksRaycasts && !signal.startGroup.blocksRaycasts
                            && !signal.signal.raycastTarget && !signal.startLabel.raycastTarget,
                            "full-screen signal overlay passes pointer input to the existing UI");
                        Assert(!flow.Find<TMP_Text>(NodleihiPage.Camera, "Countdown").enabled,
                            "legacy countdown renderer is hidden to prevent duplicate numbers");
                        Click(NodleihiPage.Title, "Start");
                        Next(); break;
                    case 1:
                        Assert(flow.Current == NodleihiPage.Character && flow.IsOffline, "account-free character selection");
                        int[] choices = Enumerable.Range(0, flow.characters.Length)
                            .Where(i => flow.characters[i] && flow.characters[i].rowerPrefab).Take(4).ToArray();
                        Assert(choices.Length == 4, "four valid unique rower definitions");
                        foreach (int choice in choices)
                        {
                            Click(NodleihiPage.Character, "Card" + choice);
                        }
                        Click(NodleihiPage.Character, "Map");
                        flow.TickCharacterMapTransition(2);
                        Click(NodleihiPage.Map, "River");
                        var mapPresentation=flow.pages[(int)NodleihiPage.Map].GetComponent<Noddsay.Nodleihi.MapSelection.MapSelectionPresentation>();
                        if(mapPresentation)mapPresentation.Tick(2);
                        Click(NodleihiPage.Map, "Begin");
                        Next(); break;
                    case 2:
                        if (!flow.StageReady) return;
                        Assert(flow.Current == NodleihiPage.Tutorial, "tutorial " + (tutorial + 1) + " entered");
                        Assert(Fake && Stage.IsKeyboardInput, "existing fake motion source drives preparation");
                        Assert(!signal.IsVisible, "start signal stays hidden during tutorial " + (tutorial + 1));
                        Assert(flow.tutorialPresentation.next.interactable, "tutorial advances without player gestures");
                        Next(); break;
                    case 3:
                        if (!flow.Find<Button>(NodleihiPage.Tutorial, "Next").interactable) return;
                        Click(NodleihiPage.Tutorial, "Next");
                        tutorial++;
                        if (tutorial < NodleihiFlow.MotionCodes.Length) { step = 2; entered = EditorApplication.timeSinceStartup; }
                        else Next();
                        break;
                    case 4:
                        Assert(flow.Current == NodleihiPage.Camera && !signal.IsVisible, "recognition opens without a stale signal");
                        Held("recognition");
                        Click(NodleihiPage.Camera, "CheckPractice");
                        Next(); break;
                    case 5:
                        if (!introTrackingLost && flow.RaceIntro.Phase != RaceIntroPhase.WaitingForRecognition)
                        {
                            Fake.Input.SetTracking(2, TrackingState.Lost);
                            introTrackingLost = true;
                        }
                        ObserveGreeting();
                        if (!signal.IsVisible || signal.Remaining != 3) return;
                        Assert(introTrackingLost && !flow.Router.IsRecognized(flow.Router.Player(1)),
                            "completed verification advances through the entire intro despite tracking loss");
                        Assert(wavedTeams == 3, "both team close-ups visibly wave before the orbit and countdown");
                        CheckStep(3);
                        Next(); break;
                    case 6:
                        if (signal.Remaining != 2) return;
                        CheckStep(2);
                        Assert(!flow.Router.IsRecognized(flow.Router.Player(1)),
                            "countdown advances without another gesture or restored tracking");
                        Next(); break;
                    case 7:
                        Fake.Input.SetTracking(2, TrackingState.Tracked);
                        Next(); break;
                    case 8:
                        flow.Navigate(NodleihiPage.Tutorial);
                        Assert(!signal.IsVisible, "back navigation clears the signal immediately");
                        Assert(Stage.Follow(0).enabled && Stage.Follow(1).enabled, "back navigation returns camera ownership");
                        flow.Navigate(NodleihiPage.Camera);
                        Next(); break;
                    case 9:
                        if (elapsed < flow.rules.CountdownSeconds + .25f) return;
                        Assert(flow.Current == NodleihiPage.Camera && !signal.IsVisible && !flow.RaceRunning,
                            "camera re-entry does not resume the cancelled countdown");
                        Held("camera re-entry");
                        Click(NodleihiPage.Camera, "CheckPractice");
                        Next(); break;
                    case 10:
                        if (!signal.IsVisible || signal.Remaining != 3) return;
                        if (!VisualSettled(3, signal.style.enterSeconds + .04f)) return;
                        CheckStep(3); Capture("countdown-3");
                        for (int player = 1; player <= 4; player++) Fake.Input.SetTracking(player, TrackingState.Lost);
                        Next(); break;
                    case 11:
                        if (signal.Remaining != 2) return;
                        CheckStep(2); Next(); break;
                    case 12:
                        if (signal.Remaining != 1) return;
                        if (!VisualSettled(1, .1f)) return;
                        CheckStep(1); Capture("countdown-1"); Next(); break;
                    case 13:
                        if (!flow.RaceRunning) return;
                        if (!raceObserved)
                        {
                            raceObserved = true; raceObservedAt = EditorApplication.timeSinceStartup;
                            raceStartElapsed = Stage.Race.Elapsed;
                            return;
                        }
                        if (EditorApplication.timeSinceStartup - raceObservedAt < Mathf.Max(.35f, signal.style.exitSeconds + .1f)) return;
                        Assert(flow.Current == NodleihiPage.Race && Stage.Race.State == RaceState.Racing,
                            "countdown begins the actual race");
                        Assert(flow.Router.Players.All(player => !flow.Router.IsRecognized(player)),
                            "race starts from completed checks with no further gestures even when all players lose tracking");
                        Assert(flow.raceStartSignal == signal && signal.IsVisible && signal.IsShowingStart,
                            "the shared START presentation survives Camera-to-Race navigation");
                        Assert(!signal.housing.gameObject.activeSelf && signal.housingGroup.alpha == 0,
                            "traffic-light housing disappears before START is displayed");
                        Assert(!Stage.Boat(0).Body.isKinematic && !Stage.Boat(1).Body.isKinematic && Stage.Driver.StrokesEnabled,
                            "both boats and rowing input are released on START");
                        Assert(Stage.Camera(0).rect.width == .5f && Stage.Camera(1).rect.x == .5f,
                            "START preserves the two-team split");
                        Capture("start"); Next(); break;
                    case 14:
                        if (signal.IsVisible) return;
                        Assert(!signal.IsShowingStart && flow.Current == NodleihiPage.Race && flow.RaceRunning,
                            "START dismisses while gameplay continues");
                        Assert(Stage.Race.Elapsed > raceStartElapsed, "race clock advances during the START presentation");
                        Finish(null); break;
                }
            }
            catch (Exception error) { Finish(error.ToString()); }
        }

        private static void ObserveGreeting()
        {
            var phase = flow.RaceIntro.Phase;
            if (phase != RaceIntroPhase.Team1Greeting && phase != RaceIntroPhase.Team2Greeting) return;
            int team = phase == RaceIntroPhase.Team1Greeting ? 0 : 1;
            var crew = Stage.Boat(team).GetComponent<RaftCrew>();
            var rider = crew.Seat(0);
            var animator = rider.GetComponentInChildren<Animator>();
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (observedIntro != phase)
            {
                observedIntro = phase; greetingAt = EditorApplication.timeSinceStartup; greetingHand = hand.position;
                return;
            }
            if (EditorApplication.timeSinceStartup-greetingAt < .45 || (wavedTeams & (1<<team)) != 0) return;
            Held(phase.ToString());
            Assert(rider.IsIntroGreeting && crew.Seat(1).IsIntroGreeting, "both seated characters greet in team " + (team+1));
            Assert(Vector3.Distance(greetingHand,hand.position) > .01f, "team " + (team+1) + " hands animate side to side");
            var camera = Stage.Camera(0);
            for (int seat=0;seat<2;seat++)
            {
                var face=camera.WorldToViewportPoint(crew.Seat(seat).FaceFocus);
                Assert(face.z>0 && face.x>.1f && face.x<.9f && face.y>.12f && face.y<.9f, "team "+(team+1)+" face "+seat+" stays inside the close-up frame");
            }
            Assert(!signal.IsVisible && flow.CameraDockProgress==0, "greeting precedes docking and the traffic lights");
            Capture("team"+(team+1)+"-greeting"); wavedTeams |= 1<<team;
        }

        private static void Finish(string error)
        {
            if (!active) return;
            active = false;
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            File.AppendAllText(Report, error == null ? "SUCCESS\n" : "FAIL " + error + "\n");
            Debug.Log("[RaceStartSignalReview] " + (error ?? "SUCCESS"));
            EditorApplication.isPlaying = false;
        }
    }
}
