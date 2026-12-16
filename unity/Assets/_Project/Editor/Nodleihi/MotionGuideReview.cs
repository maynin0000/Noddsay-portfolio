using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.EnvironmentSandbox;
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
    /// <summary>
    /// Shared product HUD inspection through the real request router. The keyboard/preview adapters
    /// substitute for inference only; the final section drives real stage obstacles and SOS rules.
    /// </summary>
    [InitializeOnLoad]
    public static class MotionGuideReview
    {
        public const string DirectoryPath = "Artifacts/MotionGuideReview";
        public const string Report = DirectoryPath + "/review.txt";
        private const string Key = "Noddsay.MotionGuideReview";
        private static bool active, queued, driving, testingSos, sosObserved, bowObserved, crocodileObserved, wasPassing, bowCaptured, sosCaptured;
        private static double started, due, driveStarted, bowSeenAt, crocSeenAt, sosSeenAt, captureAt;
        private static float nextStroke, nextClap;
        private static int strokeIndex, passed, firstRequest, secondRequest;
        private static RigidbodyConstraints previousConstraints;
        private static NodleihiFlow flow;
        private static RaceMotionGuideOverlay overlay;
        private static MotionGuidePreviewProbe preview;
        private static readonly List<int> issued = new List<int>();
        private static readonly Queue<(double wait, Action action)> steps = new Queue<(double, Action)>();
        private static RaceStageRoot Stage => flow.Stage;
        private static FakeMotionSource Fake => Stage.KeyboardSource;
        private static VisionInputRouter Router => Stage.Router;
        private static MotionGuideTeamView View(int team) => overlay.teams[team];

        static MotionGuideReview() { EditorApplication.playModeStateChanged += Changed; }

        [MenuItem("noddsay/Product/Review Team Motion Guides")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(Report, "RUNNING\nScope: keyboard recognition substitute and synthetic shared preview; no physical camera recognition claim.\nREQUEST INJECTION: all 13 MotionCode values through VisionInputRouter.Request (no direct HUD toggles).\nACTUAL GAMEPLAY TRIGGERS: low-log Bow, crocodile CrocClap. EscapeX needs no request: a stuck boat only shows a reminder and both rowers' X escapes. Other codes have no obstacle integration claim.\n");
            SessionState.SetBool(Key, true);
            StagePlaytestLauncher.RunScene("Assets/_Project/Scenes/Stage01_River.unity");
        }

        private static void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            {
                SessionState.EraseBool(Key);
                active = true; queued = driving = testingSos = sosObserved = bowObserved = crocodileObserved = false;
                wasPassing = bowCaptured = sosCaptured = false;
                flow = null; overlay = null; preview = null; passed = strokeIndex = 0; nextStroke = nextClap = 0;
                issued.Clear(); steps.Clear(); started = EditorApplication.timeSinceStartup;
                EditorApplication.update -= Tick; EditorApplication.update += Tick;
            }
            if (change == PlayModeStateChange.ExitingPlayMode && active) Finish("Play interrupted.");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            passed++; File.AppendAllText(Report, "PASS " + message + "\n");
        }
        private static void Add(double wait, Action action) => steps.Enqueue((wait, action));
        private static void Capture(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(DirectoryPath + "/" + name + ".png"), 2);
            File.AppendAllText(Report, "CAPTURE " + name + ".png\n");
        }
        private static int Request(int team, MotionCode code, int slot = 0, int milliseconds = 15000)
        {
            int id = Router.AllocateRequestId();
            Check(Router.Request(new MotionRequest { requestId = id, team = (Team)team, playerSlot = slot,
                motionCodes = new[] { code }, windowMs = milliseconds }), "request accepted " + code + " team=" + team + " slot=" + slot);
            issued.Add(id); return id;
        }
        private static void CancelIssued() { foreach (int id in issued) Router.Cancel(id); issued.Clear(); }
        private static void Prompt(int team, MotionCode code, int pendingMask)
        {
            var view = View(team);
            Check(view.gameObject.activeInHierarchy && view.HasPrompt && view.Motion == code && view.PendingMask == pendingMask
                && view.VisibleAlpha > .1f, "team " + (team + 1) + " displays " + code + " for mask " + pendingMask);
        }
        private static void Hidden(int team) => Check(!View(team).HasPrompt && View(team).VisibleAlpha < .01f, "team " + (team + 1) + " guide hidden");

        private static void BuildChecks()
        {
            overlay = flow.GetComponentInChildren<RaceMotionGuideOverlay>(true);
            Check(overlay && overlay.catalog && overlay.teams.Length == VisionInputRouter.TeamCount, "common gameplay guide references are assigned");
            Check(flow.GetComponentsInChildren<RaceMotionGuideOverlay>(true).Length == 1, "one guide presenter, not one copied HUD per map");
            foreach (var graphic in overlay.GetComponentsInChildren<Graphic>(true))
                Check(!graphic.raycastTarget, "guide graphic passes input: " + graphic.name);
            foreach (var group in overlay.GetComponentsInChildren<CanvasGroup>(true))
                Check(!group.blocksRaycasts && !group.interactable, "guide group passes input: " + group.name);
            Add(.35, () => { Hidden(0); Hidden(1); firstRequest = Request(0, MotionCode.Bow, 1); Request(0, MotionCode.Bow, 2); Request(1, MotionCode.Fusion); });
            Add(.35, () => { Prompt(0, MotionCode.Bow, 3); Prompt(1, MotionCode.Fusion, 3); Capture("two-teams-independent"); });
            Add(.15, () => Fake.SimulateGesture(1));
            Add(.2, () => { Prompt(0, MotionCode.Bow, 2); Check(View(0).CompletedMask == 1, "completed 1P remains acknowledged while 2P is still asked"); Prompt(1, MotionCode.Fusion, 3); Fake.SimulateGesture(2); });
            Add(.35, () => { Hidden(0); Prompt(1, MotionCode.Fusion, 3); CancelIssued(); });
            Add(.25, () => { Request(0, MotionCode.Bow, 1); Request(0, MotionCode.Bow, 2); });
            Add(.3, () => { Prompt(0, MotionCode.Bow, 3); Fake.SimulateGesture(1); });
            Add(.2, () =>
            {
                Prompt(0, MotionCode.Bow, 2);
                Check(View(0).CompletedMask == 1, "prior request group acknowledges 1P");
                CancelIssued(); Request(0, MotionCode.Bow, 2); // Deliberately no intervening LateUpdate.
            });
            Add(.3, () =>
            {
                Prompt(0, MotionCode.Bow, 2);
                Check(View(0).CompletedMask == 0, "same-frame cancel and new same-code request clears stale 1P completion");
                Check(!View(0).soloFigures[0].gameObject.activeSelf, "unrequested 1P has no stale figure after request replacement");
                CancelIssued();
            });

            foreach (MotionCode item in Enum.GetValues(typeof(MotionCode)))
            {
                MotionCode code = item; int team = (int)item % 2;
                Add(.25, () => { Hidden(0); Hidden(1); firstRequest = Request(team, code); });
                Add(.3, () =>
                {
                    Prompt(team, code, 3); Hidden(1 - team);
                    Check(overlay.catalog.TryGet(code, out var entry) && !string.IsNullOrWhiteSpace(entry.title) && !string.IsNullOrWhiteSpace(entry.instruction), "catalog label and instruction: " + code);
                    Check(View(team).pairFigure.gameObject.activeSelf == entry.isPaired, "solo/pair illustration: " + code);
                    Capture("motion-" + code);
                });
                Add(.15, () =>
                {
                    Fake.SimulateGesture(team * 2 + 1);
                    Check(Router.IsRequestPending(firstRequest), "one player's input cannot finish a team request: " + code);
                    Fake.SimulateGesture(team * 2 + 2);
                });
                Add(.3, () => { Hidden(team); CancelIssued(); });
            }

            Add(.2, () => { firstRequest = Request(0, MotionCode.Hula); secondRequest = Request(1, MotionCode.Peek); });
            Add(.3, () => { Check(Fake.Input.DetectGesture(1, MotionCode.Peek) == 0 && Router.IsRequestPending(firstRequest), "wrong motion does not complete request"); Router.Cancel(firstRequest); });
            Add(.3, () => { Hidden(0); Prompt(1, MotionCode.Peek, 3); CancelIssued(); Request(0, MotionCode.Eagle, milliseconds: 100); });
            Add(.4, () => { Hidden(0); Hidden(1); CancelIssued(); Request(0, MotionCode.CircleO); });
            Add(.3, () => { Prompt(0, MotionCode.CircleO, 3); Router.SetRound(RoundState.Ready); });
            Add(.3, () => { Hidden(0); Hidden(1); Router.SetRound(RoundState.Start); CancelIssued(); Request(0, MotionCode.Tada); });
            Add(.3, () =>
            {
                Prompt(0, MotionCode.Tada, 3);
                preview = new GameObject("Motion guide synthetic preview (review only)").AddComponent<MotionGuidePreviewProbe>();
                Router.MotionSourceComponent = preview;
            });
            Add(.35, () => { Hidden(0); Hidden(1); Check(Stage.Feed.Current != null && Stage.Feed.Source == VisionFeedSource.Module, "synthetic camera module shares one preview texture"); CancelIssued(); Request(1, MotionCode.CrocClap); });
            Add(.35, () =>
            {
                Prompt(1, MotionCode.CrocClap, 3);
                Check(flow.pages[(int)NodleihiPage.Race].GetComponentsInChildren<RawImage>().Any(raw => raw.texture == preview.PreviewTexture), "live camera card consumes the shared preview");
                Check(!overlay.transform.IsChildOf(flow.Find<RectTransform>(NodleihiPage.Race, "RaceCamera1")), "motion guidance is outside the camera card hierarchy");
                Capture("shared-camera-preview");
            });
            Add(.15, () => Router.MotionSourceComponent = Fake);
            Add(.35, () =>
            {
                Hidden(0); Hidden(1); CancelIssued();
                if (preview) Object.Destroy(preview.gameObject);
                Stage.Race.Hold(); Check(Stage.Race.Begin(), "fresh race before physical event review");
                previousConstraints = Stage.Boat(0).Body.constraints;
                Stage.Boat(0).Body.constraints |= RigidbodyConstraints.FreezePosition;
                testingSos = true; driveStarted = EditorApplication.timeSinceStartup; nextStroke = 0;
            });
            due = EditorApplication.timeSinceStartup + steps.Peek().wait;
        }

        private static void Tick()
        {
            if (!active || EditorApplication.isCompiling) return;
            try
            {
                double now = EditorApplication.timeSinceStartup;
                if (now - started > 300) throw new TimeoutException("Review exceeded five minutes.");
                if (!flow) flow = Object.FindAnyObjectByType<NodleihiFlow>();
                if (!flow || !flow.StageReady || !flow.RaceRunning || flow.Current != NodleihiPage.Race) return;
                if (!queued) { queued = true; BuildChecks(); return; }
                if (testingSos) { ReviewSos(now); return; }
                if (driving) { DriveObstacles(now); return; }
                if (steps.Count == 0 || now < due) return;
                steps.Dequeue().action();
                if (steps.Count > 0) due = EditorApplication.timeSinceStartup + steps.Peek().wait;
            }
            catch (Exception error) { Finish(error.ToString()); }
        }

        // Escape X needs no request (S15P31A206-220): a stuck boat only gets a reminder, rowing stays live and both rowers' X escapes.
        private static void ReviewSos(double now)
        {
            if (now - driveStarted > 20) throw new TimeoutException("Stuck-boat X reminder was not observed.");
            if (Stage.Race.IsEscapePromptActive(0))
            {
                if (!sosObserved) { sosObserved = true; sosSeenAt = now; return; }
                if (now - sosSeenAt < .35) return;
                var pending = new List<MotionRequest>();
                Router.CopyPendingRequestsTo(pending);
                Check(!pending.Exists(r => r.motionCodes.Contains(MotionCode.EscapeX)), "stuck boat only reminds; escape X owns no request");
                Check(Router.IsPlayerSignalLive(Router.Player(0)) && Router.IsPlayerSignalLive(Router.Player(1)), "stuck reminder never blocks rowing");
                Hidden(0); Hidden(1);
                if (!sosCaptured) { Capture("stuck-x-reminder"); sosCaptured = true; captureAt = now; return; }
                if (now - captureAt < .15) return;
                var boat = Stage.Boat(0);
                boat.Body.constraints = previousConstraints;
                int before = boat.EmergencyEscapes;
                Fake.Input.DetectGesture(1, MotionCode.EscapeX);
                Check(boat.EmergencyEscapes == before, "one rower's X alone does not escape");
                Fake.Input.DetectGesture(2, MotionCode.EscapeX);
                Check(boat.EmergencyEscapes == before + 1 && boat.IsEscapeHeld && !Stage.Race.IsEscapePromptActive(0),
                    "both rowers' X escapes without a request and clears the reminder");
                Stage.Race.Hold(); Check(Stage.Race.Begin(), "fresh race before real obstacle traversal");
                testingSos = false; driving = true; driveStarted = now; nextStroke = nextClap = 0;
                return;
            }
            if (Time.time >= nextStroke)
            { Fake.Input.Stroke(1); Fake.Input.Stroke(2); nextStroke = Time.time + .27f; }
        }

        private static void DriveObstacles(double now)
        {
            if (now - driveStarted > 180) throw new TimeoutException("Real log/crocodile traversal did not finish.");
            var boat = Stage.Boat(0); var passage = Stage.Passage; var croc = Stage.Crocodile;
            if (croc != null && croc.State(0) == CrocodileTeamState.Held)
            {
                if (!crocodileObserved) { crocodileObserved = true; crocSeenAt = now; return; }
                if (now - crocSeenAt < .35) return;
                Prompt(0, MotionCode.CrocClap, 3); Hidden(1);
                if (Time.time >= nextClap)
                {
                    if (croc.Claps(0) == 0) Capture("actual-crocodile-request");
                    for (int side = 0; side < 2; side++)
                        if (croc.PendingRequest(0, side) > 0 && Fake.SimulateGesture(side + 1) > 0) { nextClap = Time.time + .45f; break; }
                }
                return;
            }
            if (crocodileObserved && croc.State(0) == CrocodileTeamState.Escaped)
            {
                if (View(0).HasPrompt || View(0).VisibleAlpha > .01f) return;
                Check(bowObserved && !boat.IsCrocodileHeld, "real log and crocodile completed with visual guidance and simulated recognition");
                Hidden(0); Hidden(1); Finish(null); return;
            }
            if (passage != null && passage.IsPassing(0))
            {
                if (!wasPassing) { wasPassing = bowObserved = true; bowCaptured = false; bowSeenAt = now; return; }
                if (now - bowSeenAt < .35) return;
                if (!passage.BowConfirmed(0, 0) && !passage.BowConfirmed(0, 1))
                {
                    if (!bowCaptured)
                    {
                        Prompt(0, MotionCode.Bow, 3); Hidden(1); Capture("actual-low-log-request");
                        bowCaptured = true; captureAt = now; return;
                    }
                    if (now - captureAt < .15) return;
                }
                for (int side = 0; side < 2; side++) if (!passage.BowConfirmed(0, side)) Fake.SimulateGesture(side + 1);
                return;
            }
            wasPassing = false;
            if (Time.time < nextStroke) return;
            float distance = TropicalRiverCourse.Project(boat.Body.position).Distance;
            Vector3 direction = TropicalRiverCourse.CenterAtDistance(distance + 12f) - boat.Body.position; direction.y = 0;
            Vector3 forward = Vector3.ProjectOnPlane(boat.transform.forward, Vector3.up);
            float error = Vector3.SignedAngle(forward, direction, Vector3.up) - boat.Body.angularVelocity.y * Mathf.Rad2Deg * .7f;
            int seat = Mathf.Abs(error) > 3 ? (error > 0 ? 0 : 1) : (strokeIndex & 1);
            Fake.Input.Stroke(seat + 1); nextStroke = Time.time + .26f; strokeIndex++;
        }

        private static void Finish(string error)
        {
            if (!active) return;
            active = false; EditorApplication.update -= Tick;
            if (testingSos && flow && flow.Stage) Stage.Boat(0).Body.constraints = previousConstraints;
            File.AppendAllText(Report, error == null ? "SUCCESS " + passed + " checks\n" : "FAIL " + error + "\n");
            Debug.Log("[MotionGuideReview] " + (error ?? "SUCCESS " + passed + " checks"));
            EditorApplication.isPlaying = false;
        }
    }

    /// <summary>Runtime-only review adapter; never accesses a physical webcam.</summary>
    public sealed class MotionGuidePreviewProbe : MonoBehaviour, IMotionSource, IMotionPreviewSource
    {
        private ManualMotionSource input;
        private Texture2D preview;
        private ManualMotionSource Input => input ?? (input = new ManualMotionSource(() => (long)(Time.realtimeSinceStartupAsDouble * 1000)));
        public event Action<StrokeEvent> StrokeDetected { add => Input.StrokeDetected += value; remove => Input.StrokeDetected -= value; }
        public event Action<RowStateEvent> RowStateChanged { add => Input.RowStateChanged += value; remove => Input.RowStateChanged -= value; }
        public event Action<GestureEvent> GestureDetected { add => Input.GestureDetected += value; remove => Input.GestureDetected -= value; }
        public event Action<TrackingEvent> TrackingChanged { add => Input.TrackingChanged += value; remove => Input.TrackingChanged -= value; }
        public MotionStatus Status => Input.Status;
        public TrackingState GetTracking(int playerSlot) => Input.GetTracking(playerSlot);
        public void Request(MotionRequest request) => Input.Request(request);
        public void Cancel(int requestId) => Input.Cancel(requestId);
        public void SetRound(RoundState state) => Input.SetRound(state);
        public Texture PreviewTexture => preview;
        public bool PreviewMirrored => true;
        public bool TryGetPlayerRegion(int playerSlot, out Rect region) { region = new Rect((playerSlot - 1) * .25f, 0, .25f, 1); return playerSlot >= 1 && playerSlot <= 4; }
        private void OnEnable()
        {
            for (int slot = 1; slot <= 4; slot++) Input.SetTracking(slot, TrackingState.Tracked);
            preview = new Texture2D(2, 2);
            preview.SetPixels(new[] { new Color(.12f, .2f, .25f), new Color(.18f, .32f, .4f), new Color(.18f, .32f, .4f), new Color(.12f, .2f, .25f) });
            preview.Apply();
        }
        private void OnDisable() { Input.SetRound(RoundState.End); if (preview) Destroy(preview); }
    }
}
