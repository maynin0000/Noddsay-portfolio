using System.IO;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    [InitializeOnLoad]
    public static class RiverBoostLiveCapture
    {
        private const string Flag = "Noddsay.RiverBoost.LiveCapture";
        private static Camera camera;
        private static RenderTexture target;
        private static int frames;
        private static int animationFrame;
        private static double nextAnimationFrame;
        private static RiverBoostPad[] pads;
        private static double started;

        static RiverBoostLiveCapture()
        {
            started = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            Directory.CreateDirectory(RiverBoostSetup.ReportFolder);
            EditorSceneManager.OpenScene(TropicalRiverSandboxBuilder.ScenePath);
            SessionState.SetBool(Flag, true);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }

        public static void BuildAndCapture()
        {
            RiverBoostSetup.Build();
            Run();
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(Flag, false)) return;
            if (EditorApplication.timeSinceStartup - started > 90)
            {
                Debug.LogError("River boost live capture timed out.");
                SessionState.SetBool(Flag, false); EditorApplication.Exit(1); return;
            }
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (camera == null)
            {
                camera = Camera.main;
                if (camera == null) return;
                var follow = camera.GetComponent<BoatFollowCamera>();
                if (follow != null) follow.enabled = false;
                var tour = camera.GetComponent<TropicalRiverPreview>();
                if (tour != null) tour.enabled = false;
                foreach (var boat in Object.FindObjectsByType<KeyboardRowingBoat>(FindObjectsSortMode.None)) boat.gameObject.SetActive(false);
                RiverBoostPad last = null;
                pads = Object.FindObjectsByType<RiverBoostPad>(FindObjectsSortMode.None);
                foreach (var pad in pads)
                    if (last == null || TropicalRiverCourse.Project(pad.transform.position).Distance > TropicalRiverCourse.Project(last.transform.position).Distance) last = pad;
                float distance = TropicalRiverCourse.Project(last.transform.position).Distance;
                Vector3 rowCenter = last.transform.parent.position;
                Vector3 position = TropicalRiverCourse.CenterAtDistance(distance - 13f) + Vector3.up * 11f;
                camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(rowCenter - position));
                target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
                target.Create(); camera.targetTexture = target;
                Application.runInBackground = true;
                Time.timeScale = 1f;
            }
            camera.Render();
            if (++frames < 25 || Time.timeSinceLevelLoad < 1f) return;
            if (animationFrame == 0)
            {
                SaveImage(target, RiverBoostSetup.ReportFolder + "/boost-row-455m-live.png");
                Directory.CreateDirectory(RiverBoostSetup.ReportFolder + "/Animation");
                foreach (var pad in pads) pad.enabled = false;
                var selected = pads[0];
                foreach (var pad in pads)
                    if (!pad.IsReverse && TropicalRiverCourse.Project(pad.transform.position).Distance > TropicalRiverCourse.Project(selected.transform.position).Distance - .1f)
                        selected = pad;
                Vector3 center = selected.transform.position;
                Vector3 closePosition = center - selected.transform.forward * 3.9f + Vector3.up * 4.5f;
                camera.transform.SetPositionAndRotation(closePosition, Quaternion.LookRotation(center - closePosition));
            }
            if (EditorApplication.timeSinceStartup < nextAnimationFrame) return;
            foreach (var pad in pads) pad.UpdateVisual(animationFrame * .1f);
            camera.Render();
            if (animationFrame == 5) SaveImage(target, RiverBoostSetup.ReportFolder + "/boost-gold-detail.png");
            var small = RenderTexture.GetTemporary(640, 360, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(target, small);
            SaveImage(small, RiverBoostSetup.ReportFolder + $"/Animation/frame-{animationFrame:D2}.png");
            RenderTexture.ReleaseTemporary(small);
            animationFrame++;
            nextAnimationFrame = EditorApplication.timeSinceStartup + .08;
            if (animationFrame < 16) return;
            camera.targetTexture = null;
            target.Release(); Object.DestroyImmediate(target);
            SessionState.SetBool(Flag, false);
            Debug.Log("RIVER_BOOST_LIVE_CAPTURE_COMPLETE: 16 animation frames and reference-detail capture.");
            EditorApplication.Exit(0);
        }

        private static void SaveImage(RenderTexture source, string path)
        {
            RenderTexture previous = RenderTexture.active; RenderTexture.active = source;
            var image = new Texture2D(source.width, source.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0); image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            RenderTexture.active = previous;
            Object.DestroyImmediate(image);
        }
    }
}
