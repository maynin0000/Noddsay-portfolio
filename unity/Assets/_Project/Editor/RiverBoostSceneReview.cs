using System;
using System.IO;
using System.Linq;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Scene-driven integration review; every test position comes from authored boost areas.</summary>
    [InitializeOnLoad]
    public static class RiverBoostSceneReview
    {
        private const string Running = "Noddsay.Boost.SceneReview";
        private const string Background = "Noddsay.Boost.SceneReview.Background";
        private static string Report => RiverBoostSetup.ReportFolder + "/scene-review.txt";
        private static RiverBoostRow[] rows;
        private static RiverBoostPad[] pads;
        private static KeyboardRowingBoat boat;
        private static VisionRaceView view;
        private static Camera camera1, camera2;
        private static RiverBoostSettings settings;
        private static float entrySpeed, floatingHeight, due;
        private static double deadline;
        private static int current, stage;
        private static bool initialized;

        static RiverBoostSceneReview() => EditorApplication.update += Tick;

        [MenuItem("noddsay/Sandbox/River Boosts/Review Every Placed Area and Camera Effect")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            RiverBoostSetup.VerifyLayouts();
            Directory.CreateDirectory(RiverBoostSetup.ReportFolder);
            File.WriteAllText(Report, "Scene-authored trigger, route, water and camera feedback review.\n");
            initialized = false;
            SessionState.SetBool(Background, Application.runInBackground);
            Application.runInBackground = true;
            SessionState.SetBool(Running, true);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }

        private static void Begin()
        {
            settings = RiverBoostSetup.GetSettings();
            rows = Object.FindObjectsByType<RiverBoostRow>().OrderBy(r => TropicalRiverCourse.Project(r.transform.position).Distance).ToArray();
            pads = rows.SelectMany(r => r.Lanes).ToArray();
            var driver = Object.FindAnyObjectByType<VisionTeamBoatDriver>();
            view = driver.GetComponent<VisionRaceView>();
            boat = driver.BoatOf(0);
            var other = driver.BoatOf(1);
            driver.enabled = false;
            boat.KeyboardControl = false;
            other.KeyboardControl = false;
            other.Body.linearVelocity = Vector3.zero;
            other.enabled = false;
            other.Body.isKinematic = true;
            camera1 = view.CameraOf(0); camera2 = view.CameraOf(1);
            view.SetView(RaceViewMode.Split);
            var serialized = new SerializedObject(boat);
            entrySpeed = serialized.FindProperty("maximumSpeed").floatValue;
            floatingHeight = serialized.FindProperty("floatingHeight").floatValue;
            initialized = true;
            current = 0;
            PrepareCase();
        }

        private static void PrepareCase()
        {
            while (current < rows.Length * 2)
            {
                bool reverse = current % 2 == 1;
                var row = rows[current / 2];
                var pad = row.Lanes.Where(p => p.IsReverse == reverse).OrderBy(p => Mathf.Abs(p.transform.localPosition.x)).FirstOrDefault();
                if (pad == null) { current++; continue; }
                foreach (var field in pads) field.enabled = false;
                boat.Restart();
                boat.SetDucking(KeyboardRowingBoat.OarSide.Left, false);
                boat.SetDucking(KeyboardRowingBoat.OarSide.Right, false);
                Vector3 position = pad.transform.position;
                var route = TropicalRiverCourse.Project(position);
                position.y = route.SurfaceHeight + floatingHeight;
                Quaternion rotation = Quaternion.LookRotation(route.Tangent);
                boat.transform.SetPositionAndRotation(position, rotation);
                boat.Body.position = position; boat.Body.rotation = rotation;
                boat.Body.angularVelocity = Vector3.zero;
                boat.Body.linearVelocity = route.Tangent * entrySpeed;
                pad.enabled = true;
                Physics.SyncTransforms();
                camera1.GetComponent<BoatFollowCamera>().Snap();
                stage = 0;
                due = Time.time + 1f;
                deadline = EditorApplication.timeSinceStartup + 20;
                return;
            }
            PrepareRenderCheck();
        }

        private static void Check(bool success, string message)
        {
            File.AppendAllText(Report, (success ? "PASS: " : "FAIL: ") + message + "\n");
            if (!success) throw new Exception(message);
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(Running, false) || !EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            try
            {
                if (!initialized) { Begin(); return; }
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Scene boost review timed out.");
                if (stage == 10)
                {
                    if (Time.time < due) return;
                    VerifyRenderIsolation();
                    Finish(null);
                    return;
                }
                bool reverse = current % 2 == 1;
                var row = rows[current / 2];
                if (stage == 0)
                {
                    if (!boat.IsRiverBoostActive)
                    {
                        if (Time.time > due) throw new Exception(row.name + ": the placed trigger did not activate.");
                        return;
                    }
                    due = Time.time + (reverse ? settings.duration * .12f : settings.duration * .65f);
                    stage = 1;
                    return;
                }
                if (Time.time < due) return;
                var route = TropicalRiverCourse.Project(boat.Body.position);
                Vector3 velocity = Vector3.ProjectOnPlane(boat.Body.linearVelocity, Vector3.up);
                float alignment = Vector3.Dot(velocity.normalized, route.Tangent) * (reverse ? -1f : 1f);
                Check(boat.IsRiverBoostActive && boat.FallRecoveries == 0,
                    row.name + (reverse ? " reverse" : " forward") + ": placed trigger activates the boost without recovery.");
                Check(!boat.IsRowerDucking(KeyboardRowingBoat.OarSide.Left) && !boat.IsRowerDucking(KeyboardRowingBoat.OarSide.Right),
                    row.name + ": both rowers keep the normal seated pose during boost.");
                Check(Mathf.Abs(boat.Speed - boat.RiverBoostTargetSpeed) < .25f && alignment > .97f,
                    $"{row.name}: route alignment={alignment:F4}, speed={boat.Speed:F3}, target={boat.RiverBoostTargetSpeed:F3}, water offset={boat.Body.position.y - route.SurfaceHeight:F3}.");
                Check(camera1.GetComponent<BoostCameraEffect>().Intensity > .9f && camera2.GetComponent<BoostCameraEffect>().Intensity == 0f,
                    row.name + ": only the boosted team's camera feedback is active.");
                if (current == 0 && stage == 1)
                {
                    ScreenCapture.CaptureScreenshot(RiverBoostSetup.ReportFolder + "/boost-speed-lines-split.png");
                    stage = 2; due = Time.time + .12f;
                    return;
                }
                current++;
                PrepareCase();
            }
            catch (Exception exception) { Finish(exception); }
        }

        private static void PrepareRenderCheck()
        {
            foreach (var pad in pads) pad.enabled = false;
            boat.Restart();
            var point = rows[0].Lanes.First(p => !p.IsReverse).transform.position;
            point.y = TropicalRiverCourse.Project(point).SurfaceHeight + floatingHeight;
            boat.transform.position = point; boat.Body.position = point;
            boat.Body.linearVelocity = TropicalRiverCourse.Project(point).Tangent * entrySpeed;
            Physics.SyncTransforms();
            boat.TryStartRiverBoost(false, settings.targetSpeed, settings.duration);
            foreach (var camera in new[] { camera1, camera2 })
            {
                camera.GetComponent<BoatFollowCamera>().enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.cullingMask = 0;
                camera.rect = new Rect(0f, 0f, 1f, 1f);
            }
            camera2.transform.SetPositionAndRotation(camera1.transform.position, camera1.transform.rotation);
            due = Time.time + settings.effectFadeIn * 2f;
            deadline = EditorApplication.timeSinceStartup + 20;
            stage = 10;
        }

        private static Color32[] Capture(Camera camera, string filename)
        {
            var target = new RenderTexture(640, 640, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(640, 640, TextureFormat.RGB24, false);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            try
            {
                target.Create(); camera.targetTexture = target; camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 640, 640), 0, 0); image.Apply();
                File.WriteAllBytes(RiverBoostSetup.ReportFolder + "/" + filename, image.EncodeToPNG());
                return image.GetPixels32();
            }
            finally
            {
                camera.targetTexture = previousTarget; RenderTexture.active = previousActive;
                target.Release(); Object.DestroyImmediate(target); Object.DestroyImmediate(image);
            }
        }

        private static void VerifyRenderIsolation()
        {
            var on = Capture(camera1, "speed-lines-on.png");
            var off = Capture(camera2, "speed-lines-off.png");
            int lit = on.Count(p => p.r > 8 || p.g > 8 || p.b > 8);
            int leaked = off.Count(p => p.r > 8 || p.g > 8 || p.b > 8);
            Check(lit > on.Length * .003f, $"Actual RenderGraph output contains moving speed lines: {lit} lit pixels.");
            Check(leaked == 0, $"Other camera remains unaffected in actual pixel output: {leaked} lit pixels.");
        }

        private static void Finish(Exception exception)
        {
            File.AppendAllText(Report, exception == null ? "ALL SCENE BOOST AND CAMERA CHECKS PASSED\n" : "FAIL: " + exception + "\n");
            SessionState.SetBool(Running, false);
            Application.runInBackground = SessionState.GetBool(Background, false);
            if (exception != null) Debug.LogException(exception);
            EditorApplication.isPlaying = false;
        }
    }
}
