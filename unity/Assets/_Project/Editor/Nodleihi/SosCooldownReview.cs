using System;
using System.IO;
using System.Linq;
using Noddsay.Core;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Nodleihi.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Real-time integration review of the shared HUD, boat cooldown and requested X gesture.</summary>
    [InitializeOnLoad]
    public static class SosCooldownReview
    {
        public const string DirectoryPath = "Artifacts/SosCooldown";
        public const string Report = DirectoryPath + "/review.txt";
        private const string Key = "Noddsay.SosCooldownReview";
        private static bool active, constraintsSaved, sawBlinkHidden, sawBlinkVisible, resumedRowing;
        private static int step;
        private static double entered;
        private static float firstDeadline, nextStroke, nextSecondStroke, activatedAt, resumedAt;
        private static Vector3 recoveryPosition;
        private static RigidbodyConstraints recoveryConstraints;
        private static Renderer[] recoveryRenderers;
        private static RigidbodyConstraints originalConstraints;
        private static NodleihiFlow flow;
        private static KeyboardRowingBoat first, second;
        private static RaceSosView firstView, secondView;

        static SosCooldownReview() => EditorApplication.playModeStateChanged += Changed;

        [MenuItem("noddsay/Product/Review SOS Cooldown")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save scene changes before the review.");
            var stage = AssetDatabase.FindAssets("t:StageCatalog")
                .Select(g => AssetDatabase.LoadAssetAtPath<StageCatalog>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(c => c && c.Stages != null).SelectMany(c => c.Stages)
                .FirstOrDefault(d => d && !string.IsNullOrEmpty(d.scenePath));
            if (!stage) throw new InvalidOperationException("Register a playable stage first.");
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(Report, "RUNNING " + DateTime.UtcNow.ToString("O") + "\nStage: " + stage.scenePath + "\n");
            SessionState.SetBool(Key, true);
            try { StagePlaytestLauncher.RunScene(stage.scenePath); }
            catch { SessionState.EraseBool(Key); throw; }
        }

        private static void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            {
                SessionState.EraseBool(Key); active = true; constraintsSaved = false; step = 0;
                flow = null; first = second = null; firstView = secondView = null;
                sawBlinkHidden = sawBlinkVisible = resumedRowing = false;
                entered = EditorApplication.timeSinceStartup; EditorApplication.update += Tick;
            }
            if (change == PlayModeStateChange.ExitingPlayMode && active) Finish("Play interrupted.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            File.AppendAllText(Report, "PASS " + message + "\n");
        }
        private static void Next() { step++; entered = EditorApplication.timeSinceStartup; }
        private static void Capture(string name) => ScreenCapture.CaptureScreenshot(Path.GetFullPath(DirectoryPath + "/" + name + ".png"), 2);

        private static void MoveSecondAhead()
        {
            // Separate the two legitimate reset locations for screenshots using ordinary accepted rowing input.
            if (second.RouteDistance > first.RouteDistance + 18 || Time.time < nextSecondStroke) return;
            flow.Stage.KeyboardSource.Input.Stroke(3); flow.Stage.KeyboardSource.Input.Stroke(4);
            nextSecondStroke = Time.time + .6f;
        }

        private static void KeepFirstRowing()
        {
            if (Time.time < nextStroke) return;
            flow.Stage.KeyboardSource.Input.Stroke(1); flow.Stage.KeyboardSource.Input.Stroke(2);
            nextStroke = Time.time + .6f;
        }

        private static string FixtureState() => first && flow && flow.Stage
            ? $" afloat={first.IsAfloat} airborne={first.IsAirborne} speed={first.Speed:F3} " +
              $"canEscape={first.CanEscape} strokes={first.LeftStrokes}/{first.RightStrokes} " +
              $"round={flow.Stage.Router.Round} source={flow.Stage.Router.HasSource} " +
              $"passing={(flow.Stage.Passage && flow.Stage.Passage.IsPassing(0))} position={first.Body.position}"
            : " (stage not ready)";

        private static void CheckView(RaceSosView view, KeyboardRowingBoat boat)
        {
            Assert(view.button.interactable == boat.CanEscape, "HUD availability follows boat: " + view.name);
            Assert(view.graphic.CoolingDown == (boat.EscapeCooldownRemaining > 0), "HUD shade follows cooldown: " + view.name);
            Assert(Mathf.Abs(view.graphic.RecoveryProgress - boat.EscapeReadyFraction) < .025f,
                "HUD recovery follows authoritative progress: " + view.name);
            int seconds = Mathf.CeilToInt(boat.EscapeCooldownRemaining);
            string expected = seconds > 0 ? string.Format(view.style.sosSecondsFormat, seconds) : view.style.sosLabel;
            // An Editor update can precede the frame that updates the label at a second boundary.
            string previous = string.Format(view.style.sosSecondsFormat, seconds + 1);
            Assert(view.label.text == expected || (seconds > 0 && view.label.text == previous), "HUD remaining seconds: " + view.name);
            Assert(seconds == 0 || (view.hint.gameObject.activeSelf && view.hint.text == view.style.sosCooldownCaption),
                "cooldown caption explicitly labels reuse, not a movement lock: " + view.name);
        }

        private static void Tick()
        {
            if (!active || EditorApplication.isCompiling) return;
            try
            {
                if (EditorApplication.timeSinceStartup - entered > 90) throw new TimeoutException("SOS review step " + step + FixtureState());
                if (!flow) flow = Object.FindAnyObjectByType<NodleihiFlow>();
                if (first && first.IsEscapeHeld && recoveryRenderers != null && (step == 1 || step == 2))
                {
                    bool hidden = recoveryRenderers.Any(r => r && r.forceRenderingOff);
                    sawBlinkHidden |= hidden; sawBlinkVisible |= !hidden;
                }
                if (!flow || EditorApplication.timeSinceStartup - entered < .35) return;
                switch (step)
                {
                    case 0:
                        if (!flow.RaceRunning || flow.Current != NodleihiPage.Race) return;
                        first = flow.Stage.Boat(0); second = flow.Stage.Boat(1);
                        firstView = flow.Find<RaceSosView>(NodleihiPage.Race, "Sos0");
                        secondView = flow.Find<RaceSosView>(NodleihiPage.Race, "Sos1");
                        Assert(firstView && secondView, "both shared SOS views exist");
                        Assert(Mathf.Approximately(first.EscapeCooldownDuration, 20) && Mathf.Approximately(second.EscapeCooldownDuration, 20), "both boats use the shared 20-second rule");
                        Assert(first.CanEscape && second.CanEscape, "both teams start ready");
                        first.SetCrocodileHeld(true);
                        Assert(!first.CanEscape && !first.TryEscape() && !flow.Race.RequestEscape(0), "crocodile hold blocks HUD, direct and session SOS gates");
                        Assert(first.EmergencyEscapes == 0 && first.EscapeCooldownRemaining == 0, "rejected crocodile escape leaves cooldown untouched");
                        first.SetCrocodileHeld(false);
                        CheckView(firstView, first); CheckView(secondView, second);
                        recoveryConstraints = first.Body.constraints;
                        recoveryRenderers = first.GetComponentsInChildren<Renderer>();
                        activatedAt = Time.time;
                        firstView.button.onClick.Invoke();
                        Assert(first.EmergencyEscapes == 1 && first.IsEscapeHeld, "HUD SOS activates the physical escape and hold once");
                        Assert(Mathf.Abs(first.EscapeHoldRemaining - 3) < .05f, "physical hold starts at three seconds, not twenty");
                        recoveryPosition = first.Body.position;
                        var centre = TropicalRiverCourse.CenterAtDistance(TropicalRiverCourse.Project(recoveryPosition).Distance);
                        Assert(Vector3.ProjectOnPlane(recoveryPosition - centre, Vector3.up).magnitude < .1f,
                            "SOS places the raft at the river centre immediately");
                        Assert(!first.TryStroke(KeyboardRowingBoat.OarSide.Left), "rowing is blocked only during the recovery hold");
                        Assert(Mathf.Abs(first.EscapeCooldownRemaining - 20) < .05f, "cooldown starts immediately, including the escape hold");
                        firstDeadline = Time.time + first.EscapeCooldownRemaining;
                        nextSecondStroke = Time.time;
                        Assert(second.EscapeCooldownRemaining == 0 && second.CanEscape, "other team remains available");
                        Next(); break;
                    case 1:
                        CheckView(firstView, first);
                        Assert(flow.Find<TMPro.TMP_Text>(NodleihiPage.Race, "Callout0").text.Contains("복귀 중"),
                            "physical three-second recovery has its own HUD notice");
                        Capture("sos-three-second-recovery");
                        firstView.button.onClick.Invoke(); // Deliberately bypass Button.interactable to exercise its callback gate.
                        Assert(!flow.Race.RequestEscape(0) && !first.TryEscape(), "session and direct attempts are rejected while cooling");
                        var source = flow.Stage.KeyboardSource;
                        source.SimulatedGesture = MotionCode.EscapeX;
                        source.SimulateGesture(1); source.SimulateGesture(2);
                        Assert(first.EmergencyEscapes == 1, "repeated UI and X attempts cannot escape again");
                        Assert(Mathf.Abs(Time.time + first.EscapeCooldownRemaining - firstDeadline) < .025f, "rejected attempts do not restart the cooldown");
                        Next(); break;
                    case 2:
                        MoveSecondAhead();
                        if (first.IsEscapeHeld) return;
                        // Observe a physics update restoring the constraints, then use the real input route.
                        if (first.Body.constraints != recoveryConstraints && Time.time - activatedAt < 3.5f) return;
                        Assert(Time.time - activatedAt >= 3 && Time.time - activatedAt < 3.5f, "physical hold ends at three seconds");
                        Assert(sawBlinkHidden && sawBlinkVisible, "raft visibly blinks during the recovery hold");
                        Assert(recoveryRenderers.All(r => !r || !r.forceRenderingOff), "raft is visible again after the hold");
                        Assert(first.Body.constraints == recoveryConstraints, "SOS releases its movement constraints after three seconds");
                        int strokes = first.LeftStrokes + first.RightStrokes;
                        KeepFirstRowing();
                        Assert(first.LeftStrokes + first.RightStrokes == strokes + 2, "both players can row through the input router after three seconds");
                        resumedAt = Time.time;
                        Assert(!first.CanEscape && first.EscapeCooldownRemaining > 15, "rowing resumes while SOS reuse remains on cooldown");
                        File.AppendAllText(Report, $"TIMING resumed={resumedAt-activatedAt:F3}s cooldown={first.EscapeCooldownRemaining:F3}s\n");
                        CheckView(firstView, first); Next(); break;
                    case 3:
                        MoveSecondAhead();
                        KeepFirstRowing();
                        if (!resumedRowing && Time.time - resumedAt >= 1f)
                        {
                            Assert(Vector3.ProjectOnPlane(first.Body.position-recoveryPosition, Vector3.up).magnitude > .15f,
                                "accepted rowing physically moves the raft while SOS recharges");
                            Assert(!flow.Find<TMPro.TMP_Text>(NodleihiPage.Race, "Callout0").text.Contains("복귀 중"),
                                "recovery notice clears without waiting for SOS recharge");
                            resumedRowing = true;
                            Capture("sos-rowing-during-recharge");
                        }
                        if (first.EscapeCooldownRemaining > 10) return;
                        Assert(first.EscapeCooldownRemaining > 8, "real time reaches mid cooldown");
                        CheckView(firstView, first);
                        Assert(firstView.graphic.RecoveryProgress > .49f && firstView.graphic.RecoveryProgress < .61f, "half of the recovery ring is filled");
                        secondView.button.onClick.Invoke();
                        Assert(second.EmergencyEscapes == 1 && second.EscapeCooldownRemaining > 19, "second team starts its own timer independently");
                        Capture("sos-mid-cooldown"); Next(); break;
                    case 4:
                        KeepFirstRowing();
                        if (first.EscapeCooldownRemaining > 0) return;
                        Next(); break; // Allow a rendered frame for ready text and the ready glint.
                    case 5:
                        Assert(first.CanEscape && !first.IsEscapeHeld, "SOS becomes ready after 20 seconds, not 23");
                        Assert(Time.time - firstDeadline < 1.5f, "recovery occurred at the original activation deadline");
                        CheckView(firstView, first); CheckView(secondView, second);
                        Assert(second.EscapeCooldownRemaining > 6 && !second.CanEscape, "first team ready while second team is still cooling");
                        Capture("sos-ready"); Next(); break;
                    case 6:
                        firstView.button.onClick.Invoke();
                        Assert(first.EmergencyEscapes == 2 && first.EscapeCooldownRemaining > 19, "recharged HUD SOS is usable again");
                        flow.Race.Hold();
                        Assert(first.EscapeCooldownRemaining == 0 && second.EscapeCooldownRemaining == 0, "restart clears both cooldowns");
                        Assert(flow.Race.Begin(), "race restarts through the existing session");
                        Next(); break;
                    case 7:
                        CheckView(firstView, first); CheckView(secondView, second);
                        first.Body.position += Vector3.up * 5;
                        Next(); break;
                    case 8:
                        Assert(first.IsAirborne && !first.CanEscape, "airborne physical state disables SOS");
                        Assert(!first.TryEscape() && !flow.Race.RequestEscape(0), "airborne escape attempts fail");
                        Assert(first.EmergencyEscapes == 0 && first.EscapeCooldownRemaining == 0, "failed attempts never charge the cooldown");
                        flow.Race.Hold(); Assert(flow.Race.Begin(), "restart after airborne check");
                        Next(); break;
                    case 9:
                        // Authored spawn height can be above the water: settle before blocking horizontal movement.
                        if (!first.IsAfloat || first.IsAirborne) return;
                        originalConstraints = first.Body.constraints; constraintsSaved = true;
                        first.Body.linearVelocity = Vector3.zero; first.Body.angularVelocity = Vector3.zero;
                        first.Body.constraints |= RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ
                            | RigidbodyConstraints.FreezeRotation;
                        Assert(first.IsAfloat && first.CanEscape, "blocked-raft fixture remains afloat and eligible for SOS");
                        nextStroke = Time.time; Next(); break;
                    case 10:
                        // A blocked physical raft, not a fake clock, shows the X reminder; the X itself needs no request (S15P31A206-220).
                        if (Time.time >= nextStroke && !flow.Race.IsEscapePromptActive(0))
                        {
                            flow.Stage.KeyboardSource.Input.Stroke(1);
                            flow.Stage.KeyboardSource.Input.Stroke(2);
                            nextStroke = Time.time + .5f;
                        }
                        if (!flow.Race.IsEscapePromptActive(0)) return;
                        flow.Stage.KeyboardSource.SimulatedGesture = MotionCode.EscapeX;
                        flow.Stage.KeyboardSource.SimulateGesture(1);
                        Assert(first.EmergencyEscapes == 0, "one rower's X alone does not escape");
                        flow.Stage.KeyboardSource.SimulateGesture(2);
                        Assert(first.EmergencyEscapes == 1 && first.EscapeCooldownRemaining > 19, "both rowers' X starts the same cooldown");
                        firstDeadline = Time.time + first.EscapeCooldownRemaining;
                        Next(); break;
                    case 11:
                        flow.Stage.KeyboardSource.SimulateGesture(1); flow.Stage.KeyboardSource.SimulateGesture(2);
                        Assert(!flow.Race.IsEscapePromptActive(0) && first.EmergencyEscapes == 1, "gesture cannot retrigger during its cooldown");
                        Assert(Mathf.Abs(Time.time + first.EscapeCooldownRemaining - firstDeadline) < .025f, "repeated X leaves the original deadline unchanged");
                        CheckView(firstView, first);
                        flow.Race.Hold(); RestoreConstraints();
                        Assert(first.EscapeCooldownRemaining == 0, "restart also clears a gesture-triggered cooldown");
                        Finish(null); break;
                }
            }
            catch (Exception error) { Finish(error.ToString()); }
        }

        private static void RestoreConstraints()
        {
            if (constraintsSaved && first) { first.Restart(); first.Body.constraints = originalConstraints; }
            constraintsSaved = false;
        }
        private static void Finish(string error)
        {
            active = false; EditorApplication.update -= Tick; RestoreConstraints();
            File.AppendAllText(Report, error == null ? "SUCCESS\n" : "FAIL " + error + "\n");
            Debug.Log("[SosCooldownReview] " + (error ?? "SUCCESS"));
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
        }
    }
}
