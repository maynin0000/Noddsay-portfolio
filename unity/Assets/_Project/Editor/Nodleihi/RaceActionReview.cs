using System;
using System.IO;
using System.Linq;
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
    /// <summary>Focused regression: accepted input → combo → actual boost, shared HUD and camera dividers.</summary>
    [InitializeOnLoad]
    public static class RaceActionReview
    {
        public const string DirectoryPath = "Artifacts/RaceActions";
        public const string Report = DirectoryPath + "/review.txt";
        private const string Key = "Noddsay.RaceActionReview";
        private static bool active, soloStrokeSent, soloCaptured, soloReviewed, countdownCaptured;
        private static int step, tutorial, pairs;
        private static double entered;
        private static float nextStroke, boostAt;
        private static NodleihiFlow flow;
        static RaceActionReview() { EditorApplication.playModeStateChanged += Changed; }
        [MenuItem("noddsay/Product/Review Combo HUD")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first");
            Directory.CreateDirectory(DirectoryPath); File.WriteAllText(Report, "RUNNING\n");
            CheckCore();
            EditorSceneManager.OpenScene(Noddsay.Editor.StagePromotion.BootstrapScenePath);
            SessionState.SetBool(Key, true); EditorApplication.EnterPlaymode();
        }
        private static void Assert(bool condition, string text)
        {
            if (!condition) throw new InvalidOperationException(text);
            File.AppendAllText(Report, "PASS " + text + "\n");
        }
        private static void CheckCore()
        {
            var combo = new RowingCombo(10, .25f);
            for (int i = 0; i < 9; i++) { combo.Accept(0, true, i); Assert(!combo.Accept(1, true, i + .1f), "no early MAX " + i); }
            Assert(combo.Count == 9, "one-use pairs build nine steps");
            combo.Accept(0, true, 10); combo.Tick(10.3f);
            Assert(combo.Count == 9, "missed partner preserves earned charge");
            combo.Tick(20); Assert(combo.Count == 9, "idle time never drains earned charge");
            for (int i = 0; i < 5; i++)
                Assert(!combo.Accept(0, true, 21 + i * .1f), "same rower cannot pair with self " + i);
            combo.Tick(22); Assert(combo.Count == 9, "repeated single-rower strokes and timeout preserve charge");
            combo.Accept(0, true, 23);
            Assert(!combo.Accept(1, true, 23.3f) && combo.Count == 9, "opposite stroke outside pairing window neither charges nor drains");
            combo.ClearPending();
            combo.Accept(0, true, 25); combo.Accept(1, false, 25.1f);
            Assert(combo.Count == 9, "reverse stroke preserves charge");
            Assert(!combo.Accept(1, true, 25.2f) && combo.Count == 9, "reverse stroke clears stale pending pair");
            combo.ClearPending();
            combo.Accept(0, true, 26); combo.ClearPending();
            Assert(!combo.Accept(1, true, 26.1f) && combo.Count == 9, "tracking interruption preserves charge and discards pending pair");
            combo.ClearPending();
            combo.Accept(0, true, 27);
            Assert(combo.Accept(1, true, 27.125f) && combo.Count == 10, "fresh valid pair reaches MAX after missed pairs");
            combo.Reset();
            for (int i = 0; i < 10; i++)
            {
                combo.Accept(0, true, i); bool max = combo.Accept(1, true, i + .125f);
                Assert(max == (i == 9) && combo.Count == i + 1, "MAX threshold " + (i + 1));
            }
            combo.Reset(); Assert(combo.Count == 0, "new race starts empty");
            combo.Accept(0, true, 12); combo.Reset();
            Assert(!combo.Accept(1, true, 12.1f) && combo.Count == 0, "reset clears pending pair as well as charge");
            var latest = new RowingCombo(10, .25f);
            latest.Accept(0, true, 1); latest.Accept(0, true, 1.2f); latest.Accept(1, true, 1.4f);
            Assert(latest.Count == 1, "partner pairs with the latest forward stroke from repeated rower");
        }
        private static void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            {
                SessionState.SetBool(Key, false); active = true; soloStrokeSent = soloCaptured = soloReviewed = countdownCaptured = false; step = tutorial = pairs = 0;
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
                        Assert(flow.Current == NodleihiPage.Title, "Bootstrap loads title");
                        Click(NodleihiPage.Title, "Start"); Next(); break;
                    case 1:
                        if (flow.Current == NodleihiPage.Character) { Next(); break; }
                        if (flow.Current != NodleihiPage.Login) return;
                        var practice = flow.TryFind<Button>(NodleihiPage.Login, "PracticeLogin");
                        if (!practice || !practice.gameObject.activeInHierarchy) return;
                        Click(NodleihiPage.Login, "PracticeLogin"); Next(); break;
                    case 2:
                        if (flow.Current != NodleihiPage.Character) return;
                        Next(); break;
                    case 3:
                        foreach (int choice in new[] { 1, 0, 3, 5 }) Click(NodleihiPage.Character, "Card" + choice);
                        Click(NodleihiPage.Character, "Map");
                        flow.TickCharacterMapTransition(2);
                        Assert(flow.Current == NodleihiPage.Map, "map navigation succeeds");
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
                        if (!flow.StageReady) return;
                        Assert(flow.tutorialPresentation.next.interactable, "tutorial advances without player gestures");
                        Next(); break;
                    case 5:
                        if (!flow.Find<Button>(NodleihiPage.Tutorial, "Next").interactable) return;
                        Click(NodleihiPage.Tutorial, "Next"); tutorial++;
                        if (tutorial < NodleihiFlow.MotionCodes.Length) { step = 4; entered = EditorApplication.timeSinceStartup; } else Next();
                        break;
                    case 6:
                        Assert(flow.Current == NodleihiPage.Camera, "four tutorials reach camera check");
                        Assert(flow.pages[(int)NodleihiPage.Camera].GetComponentsInChildren<CameraPlayerDivider>().Length == 2, "two camera dividers visible before docking");
                        Click(NodleihiPage.Camera, "CheckPractice"); Next(); break;
                    case 7:
                        if (!flow.RaceRunning)
                        {
                            if (!countdownCaptured && flow.raceStartSignal && flow.raceStartSignal.Remaining == 2)
                            { Capture("countdown-hud"); countdownCaptured = true; }
                            return;
                        }
                        Assert(flow.CameraDocked, "camera cards dock before race");
                        Next(); break;
                    case 8:
                        if (!flow.RaceRunning) return;
                        Assert(flow.Current == NodleihiPage.Race, "countdown starts race");
                        foreach (var graphic in flow.pages[(int)NodleihiPage.Race].GetComponentsInChildren<MaskableGraphic>())
                            if (graphic is RaceActionGraphic || graphic is CameraPlayerDivider)
                            {
                                Assert(graphic.GetComponent<CanvasRenderer>(), graphic.name + " has a renderer");
                                var mesh = graphic.canvasRenderer.GetMesh();
                                Assert(mesh && mesh.vertexCount > 0, graphic.name + " produced visible geometry");
                            }
                        Assert(flow.pages[(int)NodleihiPage.Race].GetComponentsInChildren<RaceComboView>().Length == 2, "both combo widgets remain visible");
                        nextStroke = Time.time; Next(); break;
                    case 9:
                        if (Time.time < nextStroke) return;
                        var input = flow.Stage.KeyboardSource.Input;
                        if (pairs == 7 && !soloReviewed)
                        {
                            if (!soloStrokeSent)
                            {
                                int previous = flow.Stage.Boat(0).LeftStrokes;
                                input.Stroke(1);
                                if (flow.Stage.Boat(0).LeftStrokes == previous) return;
                                soloStrokeSent = true;
                                nextStroke = Time.time + flow.rules.ComboPairWindowSeconds + .3f;
                                return;
                            }
                            if (!soloCaptured)
                            {
                                Assert(flow.Race.ComboCount(0) == 7, "seven charges remain after an accepted solo stroke and partner timeout");
                                Assert(flow.Find<RaceComboView>(NodleihiPage.Race, "Gauge0").valueLabel.text == "SYNC", "HUD shows SYNC while seven charges are retained after solo rowing");
                                Capture("combo-seven-maintained");
                                soloCaptured = true; nextStroke = Time.time + .2f; return;
                            }
                            // Solo rowing turns the physical raft. Start the speed check on a fresh route
                            // so a bank collision cannot masquerade as a failed MAX acceleration.
                            flow.Race.Hold(); Assert(flow.Race.Begin(), "restart after solo-rowing retention check");
                            pairs = 0; soloReviewed = true; nextStroke = Time.time + .5f; return;
                        }
                        int before = flow.Stage.Boat(0).LeftStrokes;
                        input.Stroke(1); input.Stroke(2);
                        if (flow.Stage.Boat(0).LeftStrokes == before) return;
                        pairs++; nextStroke = Time.time + .4f;
                        if (pairs == 7) Capture("combo-seven");
                        if (pairs < flow.rules.ComboCapacity) return;
                        Assert(flow.Stage.Boat(0).IsComboBoostActive, "ten accepted pairs trigger MAX through router and driver");
                        Assert(flow.Race.ComboCount(0) == 0 && flow.Race.ComboCount(1) == 0, "charged team consumed; other team untouched");
                        boostAt = Time.time; Next(); break;
                    case 10:
                        Assert(flow.Stage.Boat(0).Speed > 7.5f, "MAX accelerates physical raft above normal speed");
                        Assert(flow.Find<RaceComboView>(NodleihiPage.Race, "Gauge0").ring.GlowVisibility > .9f, "MAX fades in rainbow aura for the boosted team");
                        Assert(flow.Find<RaceComboView>(NodleihiPage.Race, "Gauge0").valueLabel.text == "MAX", "fully charged SYNC switches to MAX during boost");
                        Assert(flow.Find<RaceComboView>(NodleihiPage.Race, "Gauge1").ring.GlowVisibility == 0, "other team's gauge stays unlit");
                        Capture("combo-max"); Next(); break;
                    case 11:
                        var gauge = flow.Find<RaceComboView>(NodleihiPage.Race, "Gauge0");
                        if (Time.time < boostAt + flow.rules.ComboBoostDurationSeconds + gauge.style.maxGlowFadeSeconds + .2f) return;
                        Assert(!flow.Stage.Boat(0).IsComboBoostActive, "MAX expires at configured duration");
                        Assert(gauge.ring.GlowVisibility == 0, "aura fades out after the physical boost expires");
                        flow.Race.Hold();
                        Assert(flow.Race.ComboCount(0) == 0 && !flow.Stage.Boat(0).IsComboBoostActive, "restart clears combo and boost");
                        Finish(null); break;
                }
            }
            catch (Exception error) { Finish(error.ToString()); }
        }
        private static void Finish(string error)
        {
            active = false; EditorApplication.update -= Tick;
            File.AppendAllText(Report, error == null ? "SUCCESS\n" : "FAIL " + error + "\n");
            Debug.Log("[RaceActionReview] " + (error ?? "SUCCESS"));
            EditorApplication.isPlaying = false;
        }
    }
}
