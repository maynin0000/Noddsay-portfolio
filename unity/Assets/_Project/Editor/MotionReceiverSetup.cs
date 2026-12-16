using System;
using System.IO;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Self-contained whitebox receiver demo; no vision model or external art required.</summary>
    public static class MotionReceiverSetup
    {
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox/MotionReceiver102.unity";
        private const string VerifyKey = "noddsay.motion102.verify";

        [MenuItem("noddsay/Motion/Create Receiver Test Scene (102)")]
        public static void Create()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before creating the test scene.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            for (int i = 0; i < 12; i++)
            {
                float distance = i * 5 + 2.5f;
                var water = GameObject.CreatePrimitive(PrimitiveType.Cube);
                water.name = "Whitebox course " + i;
                water.transform.SetPositionAndRotation(TropicalRiverCourse.CenterAtDistance(distance) - Vector3.up * .18f,
                    Quaternion.LookRotation(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(distance))));
                water.transform.localScale = new Vector3(18, .2f, 5.3f);
                Object.DestroyImmediate(water.GetComponent<Collider>());
            }
            var raft = GameObject.CreatePrimitive(PrimitiveType.Cube);
            raft.name = "Whitebox boat | 1P left + 2P right";
            raft.transform.SetPositionAndRotation(TropicalRiverCourse.CenterAtDistance(7) + Vector3.up * .03f,
                Quaternion.LookRotation(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(7))));
            // Scale the visual child rather than the rigidbody root.
            var visual = new GameObject("Boat root");
            visual.transform.SetPositionAndRotation(raft.transform.position, raft.transform.rotation);
            raft.transform.SetParent(visual.transform, true);
            raft.transform.localScale = new Vector3(2.4f, .5f, 4);
            Object.DestroyImmediate(raft.GetComponent<Collider>());
            var hull = visual.AddComponent<BoxCollider>(); hull.size = new Vector3(2.4f, .5f, 4);
            var body = visual.AddComponent<Rigidbody>(); body.mass = 8;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            var boat = visual.AddComponent<KeyboardRowingBoat>();
            boat.KeyboardControl = false;
            var host = new GameObject("Motion receiver | swap source here");
            var fake = host.AddComponent<FakeMotionSource>();
            fake.KeyboardBindings = MotionKeyboardBindingsAsset.Load();
            var router = host.AddComponent<VisionInputRouter>(); router.MotionSourceComponent = fake;
            var driver = host.AddComponent<VisionTeamBoatDriver>(); driver.Router = router; driver.SetBoat(0, boat);
            var hud = host.AddComponent<MotionInputDebugHud>(); hud.router = router; hud.boat = boat;
            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)); camera.tag = "MainCamera";
            camera.GetComponent<Camera>().farClipPlane = 500;
            var follow = camera.AddComponent<BoatFollowCamera>(); follow.Target = visual.transform; follow.Snap();
            var light = new GameObject("Directional Light", typeof(Light)).GetComponent<Light>(); light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(45, -30, 0);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("MOTION102_READY: Play and focus Game. 1/2 forward, Q/W back, A/S held, Z/X tracking. Replace router.MotionSourceComponent with CameraMotionSource later.");
        }

        // Batch-only end-to-end verification through the actual Unity rigidbody/boat, without a webcam.
        public static void Verify()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Verify is batch-only.");
            Create();
            SessionState.SetInt(VerifyKey, 1);
            SessionState.SetFloat(VerifyKey + ".deadline", (float)EditorApplication.timeSinceStartup + 90);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }
        [InitializeOnLoadMethod]
        private static void Resume() { EditorApplication.update -= Check; EditorApplication.update += Check; }
        private static void Check()
        {
            int stage = SessionState.GetInt(VerifyKey, 0);
            if (stage == 0) return;
            try
            {
                if (EditorApplication.timeSinceStartup > SessionState.GetFloat(VerifyKey + ".deadline", 0)) throw new Exception("Play verification timed out");
                if (!EditorApplication.isPlaying || Time.time < .2f) return;
                var boat = Object.FindAnyObjectByType<KeyboardRowingBoat>();
                var fake = Object.FindAnyObjectByType<FakeMotionSource>();
                var router = Object.FindAnyObjectByType<VisionInputRouter>();
                if (stage == 1)
                {
                    SessionState.SetFloat(VerifyKey + ".z", boat.transform.position.z);
                    fake.Input.Stroke(1); fake.Input.Stroke(2);
                    SessionState.SetFloat(VerifyKey + ".time", Time.time);
                    SessionState.SetInt(VerifyKey, 2);
                }
                else if (stage == 2 && Time.time - SessionState.GetFloat(VerifyKey + ".time", 0) > .5f)
                {
                    if (boat.LeftStrokes != 1 || boat.RightStrokes != 1 || boat.transform.position.z - SessionState.GetFloat(VerifyKey + ".z", 0) < .1f)
                        throw new Exception("Typed strokes did not move the actual boat: " + boat.LeftStrokes + "/" + boat.RightStrokes + " speed=" + boat.Speed);
                    fake.Input.Row(1, RowState.Forward);
                    SessionState.SetFloat(VerifyKey + ".time", Time.time);
                    SessionState.SetInt(VerifyKey, 3);
                }
                else if (stage == 3 && Time.time - SessionState.GetFloat(VerifyKey + ".time", 0) > .4f)
                {
                    fake.Input.SetTracking(1, TrackingState.Lost);
                    if (router.Player(0).HeldRow != RowState.None || router.DisplayedInput(router.Player(0)) != AppliedInput.None) throw new Exception("Lost tracking did not release held input");
                    SessionState.SetInt(VerifyKey, 0);
                    Debug.Log("MOTION102_PLAY_PASS: typed forward strokes moved rigidbody; held row and lost tracking release passed.");
                    EditorApplication.Exit(0);
                }
            }
            catch (Exception e) { SessionState.SetInt(VerifyKey, 0); Debug.LogException(e); EditorApplication.Exit(1); }
        }
    }
}
