using System;
using System.IO;
using Noddsay.Desert;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    [InitializeOnLoad]
    public static class CourseGuidePlayReview
    {
        private const string Key = "CourseGuidePlayReview";
        private const string Folder = "output/course-guides/play";
        private static RaceStageRoot stage;
        private static int sample;
        private static float due, strokeAt;
        private static Vector3[] starts;
        private static bool placed;
        private static double deadline;
        private static int glowFrame;
        private static float glowDue;
        private static Camera glowCamera;
                [Serializable] private class Setup { public SceneSetup[] scenes; }
        static CourseGuidePlayReview()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredEditMode) return; SessionState.SetBool(Key, false);
                string saved = SessionState.GetString(Key + "Setup", "");
                if (saved.Length > 0)
                {
                    SessionState.EraseString(Key + "Setup");
                    EditorSceneManager.RestoreSceneManagerSetup(JsonUtility.FromJson<Setup>(saved).scenes);
                }
            };
        }
        public static void River() { Run(false); }
        public static void Desert() { Run(true); }
        private static void Run(bool desert)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop existing Play first.");
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene; review cancelled.");
            SessionState.SetString(Key + "Setup", JsonUtility.ToJson(new Setup { scenes = EditorSceneManager.GetSceneManagerSetup() }));
            sample = 0; placed = false; stage = null; deadline = 0; glowFrame = 0; glowDue = 0; glowCamera = null;
            Directory.CreateDirectory(Folder);
            SessionState.SetBool(Key, true);
            SessionState.SetBool(Key + "Desert", desert);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/" + (desert ? "Stage02_Desert" : "Stage01_River") + ".unity");
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }
        private static void Tick()
        {
            if (!EditorApplication.isCompiling && !EditorApplication.isUpdating && File.Exists(Folder + "/request.txt"))
            {
                string request = File.ReadAllText(Folder + "/request.txt").Trim();
                File.Delete(Folder + "/request.txt");
                try { if (request == "apply") { CourseGuideInstaller.Apply(); File.WriteAllText(Folder + "/applied.txt", DateTime.Now.ToString("O")); } else Run(request == "desert"); }
                catch (Exception e) { File.WriteAllText(Folder + "/failure.txt", e.ToString()); }
                return;
            }
            if (!SessionState.GetBool(Key, false) || !EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            try
            {
                if (deadline == 0) deadline = EditorApplication.timeSinceStartup + 120;
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Play capture timed out");
                bool desert = SessionState.GetBool(Key + "Desert", false);
                if (!stage) stage = Object.FindAnyObjectByType<RaceStageRoot>();
                if (!stage || !stage.IsComplete || Time.timeSinceLevelLoad < 2) return;
                float[] distances = desert ? new[] { 378f, 400f, 430f } : new[] { 130f, 165f, 210f };
                if (sample >= distances.Length)
                {
                    if (glowFrame < 6) { if (Time.time >= glowDue) CapturePanel(desert); return; }
                    SessionState.SetBool(Key, false);
                    Debug.Log("GUIDE_PLAY_REVIEW_CAPTURED " + (desert ? "desert" : "river"));
                    if (Application.isBatchMode) EditorApplication.Exit(0); else EditorApplication.isPlaying = false;
                    return;
                }
                stage.View.SetView(RaceViewMode.Split);
                Application.runInBackground = true;
                Time.timeScale = 1;
                if (!placed)
                {
                    starts = new Vector3[2];
                    for (int team = 0; team < 2; team++)
                    {
                        var boat = stage.Boat(team);
                        boat.Restart();
                        if (desert)
                        {
                            var motor = boat.GetComponent<DesertCarpetController>();
                            motor.startDistance = DesertLoopCourse.FromLegacy(distances[sample]);
                            motor.startLane = team == 0 ? -4 : 4;
                            motor.Restart();
                        }
                        else
                        {
                            float d = distances[sample];
                            var forward = TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(d));
                            Vector3 p = TropicalRiverCourse.CenterAtDistance(d) + Vector3.Cross(Vector3.up, forward).normalized * (team == 0 ? -4 : 4) + Vector3.up * .8f;
                            boat.Body.position = p;
                            boat.Body.rotation = Quaternion.LookRotation(forward);
                            boat.transform.SetPositionAndRotation(p, boat.Body.rotation);
                            boat.Body.linearVelocity = Vector3.zero;
                        }
                        starts[team] = boat.Body.position;
                    }
                    Physics.SyncTransforms();
                    for (int team = 0; team < 2; team++) stage.Follow(team).Snap();
                    due = Time.time + 2;
                    placed = true;
                }
                if (Time.time >= strokeAt)
                {
                    for (int team = 0; team < 2; team++)
                    {
                        stage.Boat(team).TryStroke(KeyboardRowingBoat.OarSide.Left);
                        stage.Boat(team).TryStroke(KeyboardRowingBoat.OarSide.Right);
                    }
                    strokeAt = Time.time + .3f;
                }
                if (Time.time < due) return;
                string label = (desert ? "desert" : "river") + "-" + distances[sample];
                Capture(label);
                for (int team = 0; team < 2; team++)
                {
                    var boat = stage.Boat(team);
                    float moved = Vector3.Distance(starts[team], boat.Body.position);
                    File.AppendAllText(Folder + "/movement.txt", $"{label} team={team + 1} moved={moved:F2}m strokes={boat.LeftStrokes}/{boat.RightStrokes} rect={stage.Camera(team).rect}\n");
                    if (boat.LeftStrokes == 0 || boat.RightStrokes == 0) throw new Exception("Stroke input not accepted: " + label);
                    if (moved < .2f) throw new Exception("Boat did not move: " + label);
                }
                sample++;
                placed = false;
            }
            catch (Exception exception)
            {
                SessionState.SetBool(Key, false);
                Debug.LogException(exception);
                File.WriteAllText(Folder + "/failure.txt", exception.ToString()); if (Application.isBatchMode) EditorApplication.Exit(1); else EditorApplication.isPlaying = false;
            }
        }
        private static void CapturePanel(bool desert)
        {
            if (!glowCamera)
            {
                Transform nearest = null;
                float distance = float.MaxValue;
                foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (renderer.name != "Spaced arrow board") continue;
                    float candidate = Vector3.Distance(renderer.transform.position, stage.Boat(0).transform.position);
                    if (candidate < distance) { nearest = renderer.transform; distance = candidate; }
                }
                if (!nearest) throw new InvalidOperationException("No spaced panel found.");
                var cameraObject = new GameObject("Temporary guide glow verification camera");
                glowCamera = cameraObject.AddComponent<Camera>();
                glowCamera.transform.SetPositionAndRotation(nearest.position - nearest.forward * 5, nearest.rotation);
                glowCamera.fieldOfView = 20;
                glowCamera.enabled = false;
            }
            var target = new RenderTexture(640, 320, 24);
            var image = new Texture2D(640, 320, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                glowCamera.targetTexture = target;
                glowCamera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 640, 320), 0, 0);
                image.Apply();
                string label = desert ? "desert" : "river";
                File.WriteAllBytes(Folder + "/" + label + "-glow-" + glowFrame + ".png", image.EncodeToPNG());
                File.AppendAllText(Folder + "/glow-times.txt", label + " frame=" + glowFrame + " time=" + Time.time + "\n");
            }
            finally
            {
                RenderTexture.active = previous;
                glowCamera.targetTexture = null;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(image);
            }
            glowFrame++;
            glowDue = Time.time + .45f;
            if (glowFrame == 6) Object.DestroyImmediate(glowCamera.gameObject);
        }
        private static void Capture(string label)
        {
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            for (int team = 0; team < 2; team++)
            {
                Camera camera = stage.Camera(team);
                var previousTarget = camera.targetTexture;
                Rect previousRect = camera.rect;
                var previousActive = RenderTexture.active;
                var target = new RenderTexture(640, 720, 24);
                try
                {
                    camera.targetTexture = target;
                    camera.rect = new Rect(0, 0, 1, 1);
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 640, 720), team * 640, 0);
                }
                finally
                {
                    camera.targetTexture = previousTarget;
                    camera.rect = previousRect;
                    RenderTexture.active = previousActive;
                    target.Release();
                    Object.DestroyImmediate(target);
                }
            }
            image.Apply();
            File.WriteAllBytes(Folder + "/" + label + "-split.png", image.EncodeToPNG());
            Object.DestroyImmediate(image);
        }
    }
}
