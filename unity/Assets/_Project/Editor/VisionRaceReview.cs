using System;
using System.IO;
using System.Linq;
using System.Text;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.UI.Flow;
using Noddsay.UI.Flow.Screens;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Reproducible in-editor integration check against the saved river scene.</summary>
    [InitializeOnLoad]
    public static class VisionRaceReview
    {
        private const string Key = "Noddsay.Vision179Review";
        private const string Report = "Artifacts/Vision179/review.txt";
        private static int phase;
        private static bool logHit;
        private static double next;
        private static readonly StringBuilder log = new StringBuilder();
        private static int[] left, right;
        private static Vector3[] positions;
        private static RaceViewMode originalView;
        private static VisionRaceInput uiInput;
        private static bool originalWebcam;
        static VisionRaceReview() => EditorApplication.update += Tick;
        public static string Describe()
        {
            var result = new StringBuilder();
            foreach (var a in Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                result.AppendLine("Audio " + a.name + " active=" + a.isActiveAndEnabled);
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                result.AppendLine("Camera " + c.name + " active=" + c.isActiveAndEnabled + " tag=" + c.tag + " prefab=" + PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(c.gameObject));
            foreach (var driver in Object.FindObjectsByType<VisionTeamBoatDriver>(FindObjectsSortMode.None))
            {
                var router = driver.Router;
                var fake = router != null ? router.MotionSourceComponent as FakeMotionSource : null;
                result.AppendLine("KeyboardBindings=" + (fake != null ? AssetDatabase.GetAssetPath(fake.KeyboardBindings) : "no fake source")
                    + " valid=" + (fake != null && fake.HasValidKeyboardBindings));
                if (fake != null && Application.isPlaying) result.AppendLine("Fake enabled=" + fake.isActiveAndEnabled
                    + " round=" + fake.Input.Round + " focused=" + Application.isFocused
                    + " keyboard=" + (UnityEngine.InputSystem.Keyboard.current != null));
                if (Application.isPlaying && router != null) result.AppendLine("Round=" + router.Round + " source=" + router.HasSource);
                for (int team = 0; team < VisionPlayerState.TeamCount; team++)
                {
                    var boat = driver.BoatOf(team);
                    if (boat != null) result.AppendLine("Team " + team + " strokes=" + boat.LeftStrokes + "/" + boat.RightStrokes + " position=" + boat.transform.position
                        + " afloat=" + boat.IsAfloat + " stunned=" + boat.IsStunned + " finished=" + boat.HasFinished);
                }
            }
            return result.ToString();
        }

        [MenuItem("noddsay/Sandbox/Review Vision Race")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            var drivers = Object.FindObjectsByType<VisionTeamBoatDriver>(FindObjectsSortMode.None);
            if (drivers.Length != 1 || !(drivers[0].Router.MotionSourceComponent is FakeMotionSource))
                throw new InvalidOperationException("Open the saved two-raft scene with FakeMotionSource first.");
            var fake = (FakeMotionSource)drivers[0].Router.MotionSourceComponent;
            if (!fake.HasValidKeyboardBindings) throw new InvalidOperationException("Assign valid keyboard bindings in this scene before the review.");
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "RUNNING\n");
            SessionState.SetBool(Key, true);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(Key, false) || !EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (EditorApplication.timeSinceStartup < next) return;
            try
            {
                var driver = Object.FindObjectsByType<VisionTeamBoatDriver>(FindObjectsSortMode.None).Single();
                var router = driver.Router;
                var fake = (FakeMotionSource)router.MotionSourceComponent;
                var boats = new[] { driver.BoatOf(0), driver.BoatOf(1) };
                var view = driver.GetComponent<VisionRaceView>();
                if (phase == 0)
                {
                    if (!router.HasSource) { next = EditorApplication.timeSinceStartup + .2; return; }
                    Check(boats[0] && boats[1] && boats[0] != boats[1], "two distinct boats");
                    var crews = boats.Select(b => b.GetComponent<RaftCrew>()).ToArray();
                    Check(crews.All(c => c), "both crews configured");
                    Check(crews.SelectMany(c => new[] { c.CharacterPrefab(0), c.CharacterPrefab(1) }).Distinct().Count() == 4, "four distinct default characters");
                    Check(boats.All(b => !b.KeyboardControl), "legacy keyboard suppressed");
                    Check(CheckpointGate.Instances.All(g => g.FocusBoat == boats[0]), "shared preview gates explicitly follow team 1");
                    originalView = view.View;
                    view.SetView(RaceViewMode.Team1);
                    Check(view.CameraOf(0).enabled && !view.CameraOf(1).enabled && view.CameraOf(0).rect.width == 1, "team 1 single view");
                    view.SetView(RaceViewMode.Team2);
                    Check(!view.CameraOf(0).enabled && view.CameraOf(1).enabled && view.CameraOf(1).rect.width == 1, "team 2 single view");
                    view.SetView(RaceViewMode.Split);
                    Check(view.CameraOf(0).enabled && view.CameraOf(1).enabled && view.CameraOf(0).rect.width == .5f && view.CameraOf(1).rect.x == .5f, "split view");
                    var listeners = Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Where(a => a.isActiveAndEnabled).ToArray();
                    Check(listeners.Length == 1, "single audio listener (" + string.Join(", ", listeners.Select(a => a.name)) + ")");
                    left = boats.Select(b => b.LeftStrokes).ToArray();
                    right = boats.Select(b => b.RightStrokes).ToArray();
                    positions = boats.Select(b => b.transform.position).ToArray();
                    router.SetRound(RoundState.Start);
                    fake.Input.Stroke(1, StrokeDirection.Forward);
                    Check(boats[0].LeftStrokes == left[0] + 1 && boats[0].RightStrokes == right[0] && boats[1].LeftStrokes == left[1] && boats[1].RightStrokes == right[1], "1P isolation");
                    fake.Input.Stroke(2, StrokeDirection.Forward);
                    fake.Input.Stroke(3, StrokeDirection.Forward);
                    fake.Input.Stroke(4, StrokeDirection.Forward);
                    Check(boats.Select((b, i) => b.LeftStrokes == left[i] + 1 && b.RightStrokes == right[i] + 1).All(x => x), "1P–4P map to correct boat and oar");
                    phase++; next = EditorApplication.timeSinceStartup + .8;
                }
                else if (phase == 1)
                {
                    Check(boats.Select((b, i) => Vector3.Distance(b.transform.position, positions[i]) > .05f).All(x => x), "both rigidbodies move after strokes");
                    fake.Input.Stroke(3, StrokeDirection.Backward);
                    Check(boats[1].LeftStrokeDirection == KeyboardRowingBoat.StrokeDirection.Backward, "3P backward applied");
                    fake.Input.Row(1, RowState.Forward);
                    phase++; next = EditorApplication.timeSinceStartup + 1;
                }
                else if (phase == 2)
                {
                    Check(boats[0].LeftStrokes > left[0] + 1, "held row repeats");
                    left[0] = boats[0].LeftStrokes;
                    fake.Input.SetTracking(1, TrackingState.Lost);
                    phase++; next = EditorApplication.timeSinceStartup + 1;
                }
                else if (phase == 3)
                {
                    Check(boats[0].LeftStrokes == left[0] && router.DisplayedInput(router.Player(0)) == AppliedInput.None, "tracking loss stops held row");
                    fake.Input.SetTracking(1, TrackingState.Tracked);
                    fake.Input.Row(2, RowState.Forward);
                    router.SetRound(RoundState.End);
                    right[0] = boats[0].RightStrokes;
                    fake.Input.Stroke(4, StrokeDirection.Forward);
                    Check(boats[1].RightStrokes == right[1] + 1, "round end rejects strokes");
                    phase++; next = EditorApplication.timeSinceStartup + 1;
                }
                else if (phase == 4)
                {
                    Check(boats[0].RightStrokes == right[0], "round end stops held row");
                    view.SetView(originalView);
                    CaptureSplit(view);
                    ReviewAllCharacters(boats[0]);
                    // A temporary obstacle isolates the one-motion-at-a-time passage from course art.
                    var obstacle = new GameObject("Review low log", typeof(BoxCollider), typeof(LowLogObstacle));
                    obstacle.GetComponent<BoxCollider>().isTrigger = true;
                    obstacle.GetComponent<BoxCollider>().size = new Vector3(24, 1, .5f);
                    obstacle.transform.position = TropicalRiverCourse.CenterAtDistance(24) + Vector3.up * 1.7f;
                    obstacle.transform.rotation = Quaternion.LookRotation(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(24)));
                    obstacle.GetComponent<LowLogObstacle>().Configure(24, 1.15f);
                    boats[0].Body.position = TropicalRiverCourse.CenterAtDistance(18) + Vector3.up * .03f;
                    boats[0].Body.rotation = Quaternion.LookRotation(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(18)));
                    boats[0].Body.linearVelocity = TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(18)) * .5f;
                    boats[0].Body.angularVelocity = Vector3.zero;
                    router.SetRound(RoundState.Start);
                    phase++; next = EditorApplication.timeSinceStartup + .4;
                }
                else if (phase == 5 && !logHit)
                {
                    var passage = driver.GetComponent<VisionLowLogPassage>();
                    Check(passage.IsPassing(0) && !passage.IsPassing(1), "low-log challenge belongs only to approaching team");
                    Check(boats[0].StrikeLowObstacle(LowLogObstacle.Instances.First(l => l.name == "Review low log")) && !boats[0].IsDazed && !boats[0].IsStunned,
                        "an upright log hit knocks the raft back without a stun");
                    logHit = true; next = EditorApplication.timeSinceStartup + .3;
                }
                else if (phase == 5)
                {
                    var passage = driver.GetComponent<VisionLowLogPassage>();
                    Check(passage.IsPassing(0), "the bow requests stay open after an upright log hit");
                    Check(Vector3.Dot(boats[0].Body.linearVelocity, TropicalRiverCourse.Project(boats[0].transform.position).Tangent) < .5f,
                        "the passage lets the raft rebound instead of pushing it straight back into the log");
                    int before = boats[0].LeftStrokes;
                    fake.Input.Stroke(1, StrokeDirection.Forward);
                    Check(boats[0].LeftStrokes == before, "bow challenge suppresses rowing");
                    fake.SimulatedGesture = MotionCode.Bow;
                    Check(fake.SimulateGesture(3) == 0 && !boats[0].IsDucking, "3P motion cannot complete team 1 requests");
                    Check(fake.SimulateGesture(1) == 1 && !boats[0].IsDucking, "1P bow leaves 2P pending");
                    Check(fake.SimulateGesture(2) == 1, "2P bow completes its own seated request");
                    Check(boats[0].IsDucking, "two Bow results duck both rowers");
                    fake.Input.Stroke(1, StrokeDirection.Forward);
                    Check(boats[0].LeftStrokes == before, "rowing stays blocked after Bow success until passage ends");
                    positions[0] = boats[0].transform.position;
                    phase++; next = EditorApplication.timeSinceStartup + 1;
                }
                else if (phase == 6)
                {
                    Check(Vector3.Distance(boats[0].transform.position, positions[0]) > .5f, "passage current moves the boat without rowing");
                    Check(!boats[0].StrikeLowObstacle(LowLogObstacle.Instances.First(l => l.name == "Review low log")), "ducked crew passes the obstacle");
                    fake.Input.SetTracking(1, TrackingState.Lost);
                    phase++; next = EditorApplication.timeSinceStartup + .2;
                }
                else if (phase == 7)
                {
                    Check(!driver.GetComponent<VisionLowLogPassage>().IsPassing(0) && !boats[0].IsDucking, "tracking loss cancels passage and releases duck pose");
                    driver.GetComponent<VisionLowLogPassage>().enabled = false;
                    fake.Input.SetTracking(1, TrackingState.Tracked);
                    boats[0].Restart();
                    boats[0].Body.position = TropicalRiverCourse.CenterAtDistance(40) + Vector3.up * .03f;
                    boats[0].Body.rotation = Quaternion.LookRotation(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(40)));
                    boats[0].Body.linearVelocity = Vector3.zero;
                    boats[0].Body.angularVelocity = Vector3.zero;
                    fake.Input.Stroke(1, StrokeDirection.Forward);
                    Check(boats[0].LeftStrokes == 1, "isolated steering stroke accepted after obstacle cleanup");
                    phase++; next = EditorApplication.timeSinceStartup + .35;
                }
                else if (phase == 8)
                {
                    Check(boats[0].Body.angularVelocity.y > .01f, "left forward stroke turns right");
                    Check(Vector3.Dot(boats[0].Body.linearVelocity, boats[0].transform.forward) > .05f, "forward stroke pushes ahead");
                    boats[0].Body.linearVelocity = Vector3.zero;
                    boats[0].Body.angularVelocity = Vector3.zero;
                    fake.Input.Stroke(1, StrokeDirection.Backward);
                    phase++; next = EditorApplication.timeSinceStartup + .35;
                }
                else if (phase == 9)
                {
                    Check(boats[0].Body.angularVelocity.y < -.01f, "left backward stroke turns left");
                    Check(Vector3.Dot(boats[0].Body.linearVelocity, boats[0].transform.forward) < -.05f, "backward stroke pushes astern");
                    var ui = new GameObject("Review UI camera ownership");
                    ui.SetActive(false);
                    var race = ui.AddComponent<RaceScreen>();
                    race.enabled = false; // No simulation/UI assets are needed to verify camera ownership.
                    uiInput = ui.AddComponent<VisionRaceInput>();
                    uiInput.race = race; uiInput.router = router;
                    uiInput.suppressKeyboardWhileCameraConnected = false;
                    originalWebcam = WebcamView.CameraOn;
                    WebcamView.SetCameraOn(true);
                    ui.SetActive(true);
                    phase++; next = EditorApplication.timeSinceStartup + .2;
                }
                else if (phase == 10)
                {
                    Check(!WebcamView.CameraOn, "module camera ownership is independent of keyboard suppression");
                    uiInput.showModuleFeedInTeamCams = false;
                    phase++; next = EditorApplication.timeSinceStartup + .2;
                }
                else if (phase == 11)
                {
                    Check(WebcamView.CameraOn, "turning off module preview restores previous webcam setting");
                    uiInput.showModuleFeedInTeamCams = true;
                    phase++; next = EditorApplication.timeSinceStartup + .2;
                }
                else
                {
                    Check(!WebcamView.CameraOn, "turning preview on reacquires ownership");
                    uiInput.gameObject.SetActive(false);
                    Check(WebcamView.CameraOn, "disabling adapter restores camera setting");
                    WebcamView.SetCameraOn(originalWebcam);
                    Finish(true);
                }
            }
            catch (Exception e) { log.AppendLine(e.ToString()); Finish(false); }
        }

        private static void ReviewAllCharacters(KeyboardRowingBoat boat)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<RowerCharacterCatalog>(RowerCatalogBuilder.CatalogPath);
            var crew = boat.GetComponent<RaftCrew>();
            foreach (var entry in catalog.Characters)
            {
                RowerCatalogBuilder.ValidatePrefab(entry.prefab);
                for (int side = 0; side < 2; side++)
                {
                    crew.Select(side, entry.prefab);
                    var seat = crew.Seat(side);
                    seat.PreviewPaddleGrip();
                    var animator = crew.CharacterInstance(side).GetComponent<Animator>();
                    Check(animator.isHuman && seat.HasPaddleGrip, entry.id + " seat " + side + " humanoid + paddle grip");
                    float error = Mathf.Max(seat.LeftHandGripError, seat.RightHandGripError);
                    Check(!float.IsNaN(error) && error < .4f, entry.id + " seat " + side + " hand error=" + error.ToString("F3") + "m");
                }
                CaptureCharacter(boat, entry.id);
            }
        }

        private static void CaptureCharacter(KeyboardRowingBoat boat, string id)
        {
            var root = new GameObject("Review portrait camera", typeof(Camera));
            try
            {
                var camera = root.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.15f, .23f, .28f);
                camera.fieldOfView = 40;
                Vector3 focus = boat.transform.position + Vector3.up * 1.2f;
                root.transform.position = focus + boat.transform.forward * 7 + boat.transform.right * 2 + Vector3.up * 2.5f;
                root.transform.LookAt(focus);
                TropicalRiverSandboxBuilder.Capture(camera, "Artifacts/Vision179/" + id + ".png");
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void CaptureSplit(VisionRaceView view)
        {
            var target = new RenderTexture(1600, 900, 24);
            var previous = RenderTexture.active;
            var texture = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            try
            {
                for (int team = 0; team < 2; team++)
                {
                    var camera = view.CameraOf(team);
                    var old = camera.targetTexture;
                    try { camera.targetTexture = target; camera.Render(); }
                    finally { camera.targetTexture = old; }
                }
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); texture.Apply();
                File.WriteAllBytes("Artifacts/Vision179/default-lineup.png", texture.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; target.Release(); Object.DestroyImmediate(target); Object.DestroyImmediate(texture); }
        }

        private static void Check(bool condition, string label)
        { if (!condition) throw new InvalidOperationException("FAIL " + label); log.AppendLine("PASS " + label); }
        private static void Finish(bool success)
        {
            if (uiInput != null)
            {
                uiInput.gameObject.SetActive(false);
                WebcamView.SetCameraOn(originalWebcam);
            }
            File.WriteAllText(Report, (success ? "PASS\n" : "FAIL\n") + log);
            SessionState.SetBool(Key, false);
            Debug.Log("VISION179_REVIEW_" + (success ? "PASS" : "FAIL"));
            EditorApplication.isPlaying = false;
            phase = 0; logHit = false; log.Clear();
        }
    }
}
