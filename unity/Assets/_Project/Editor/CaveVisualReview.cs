using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>
    /// Captures the actual Play-mode cave atmosphere after it has settled. All camera, boat and
    /// HUD changes are made in Play mode and discarded on exit; this utility never saves a scene.
    /// </summary>
    [InitializeOnLoad]
    public static class CaveVisualReview
    {
        private const string Flag = "Noddsay.CaveVisualReview";
        public const string Folder = "Builds/CaveReview";
        public const string Report = Folder + "/report.txt";
        private static readonly float[] Distances = { 370f, 390f, 408f, 370f };
        private static Camera camera;
        private static KeyboardRowingBoat boat;
        private static CaveButterflyFlutter butterfly;
        private static CaveAtmosphere atmosphere;
        private static int shot, frames, errors;
        private static float settleUntil, originalTimeScale;
        private static double started;
        private static bool originalBackground, originalAsyncCompilation;
        private static Vector3 butterflyBefore;
        private static bool observedButterflyMotion;
        private static bool captureWarmed;

        static CaveVisualReview() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        [MenuItem("noddsay/Sandbox/Review Cave In Play Mode")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before reviewing the cave.");
            if (SceneManager.GetActiveScene().path != TropicalRiverSandboxBuilder.ScenePath)
                throw new InvalidOperationException("Open Stage01_River first.");
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Report, "Cave visual review: real Play-mode atmosphere and animation. No runtime changes are saved.\n");
            SessionState.SetBool(Flag, true);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Flag, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode) EditorApplication.delayCall += Begin;
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                Append("ABORTED: Play mode was stopped before all captures completed.");
                Cleanup();
            }
        }

        private static void Begin()
        {
            if (!EditorApplication.isPlaying || !SessionState.GetBool(Flag, false)) return;
            originalBackground = Application.runInBackground;
            originalTimeScale = Time.timeScale;
            originalAsyncCompilation = ShaderUtil.allowAsyncCompilation;
            Application.runInBackground = true;
            Time.timeScale = 1f;
            ShaderUtil.allowAsyncCompilation = false;
            errors = shot = frames = 0;
            started = EditorApplication.timeSinceStartup;
            observedButterflyMotion = false;
            captureWarmed = false;
            Application.logMessageReceived += OnLog;
            try
            {
                camera = Camera.main;
                if (camera == null) throw new InvalidOperationException("No main camera.");
                foreach (BoatFollowCamera follow in Object.FindObjectsByType<BoatFollowCamera>(FindObjectsSortMode.None)) follow.enabled = false;
                foreach (TropicalRiverPreview preview in Object.FindObjectsByType<TropicalRiverPreview>(FindObjectsSortMode.None)) preview.enabled = false;
                foreach (RowingPrototypeHud hud in Object.FindObjectsByType<RowingPrototypeHud>(FindObjectsSortMode.None)) hud.enabled = false;
                foreach (KeyboardRowingBoat controller in Object.FindObjectsByType<KeyboardRowingBoat>(FindObjectsSortMode.None))
                {
                    controller.enabled = false;
                    controller.Body.linearVelocity = Vector3.zero;
                    controller.Body.angularVelocity = Vector3.zero;
                    controller.Body.isKinematic = true;
                    if (boat == null) boat = controller;
                }
                atmosphere = Object.FindAnyObjectByType<CaveAtmosphere>();
                if (atmosphere == null) throw new InvalidOperationException("No CaveAtmosphere.");
                CaveButterflyFlutter[] butterflies = Object.FindObjectsByType<CaveButterflyFlutter>(FindObjectsSortMode.None);
                butterfly = butterflies.OrderBy(b => Mathf.Abs(TropicalRiverCourse.Project(b.transform.position).Distance - 390f)).FirstOrDefault();
                if (butterfly != null) butterflyBefore = butterfly.transform.position;
                ValidateScene(butterflies.Length);
                PoseCourse(Distances[0]);
                EditorApplication.update -= Tick;
                EditorApplication.update += Tick;
            }
            catch (Exception exception) { Append("FAIL " + exception); Finish(); }
        }

        private static void Tick()
        {
            try
            {
                if (!EditorApplication.isPlaying || camera == null) return;
                if (EditorApplication.timeSinceStartup - started > 120d)
                    throw new TimeoutException("Cave review exceeded 120 seconds.");
                if (butterfly != null && (butterfly.transform.position - butterflyBefore).sqrMagnitude > 0.0001f)
                    observedButterflyMotion = true;
                if (shot == Distances.Length && butterfly != null) PoseButterfly();
                frames++;
                if (Time.unscaledTime < settleUntil || frames < 8) return;
                // URP's first manual offscreen render after entering Play can use transient
                // camera resources. Prime the identical capture path, then allow fresh frames
                // before recording the first review image. The return-to-370 shot checks that
                // the initial image agrees with the same viewpoint later in the run.
                if (shot == 0 && !captureWarmed)
                {
                    TropicalRiverSandboxBuilder.Capture(camera, Folder + "/capture-warmup.png");
                    captureWarmed = true;
                    settleUntil = Time.unscaledTime + .25f;
                    frames = 0;
                    Append("WARMUP offscreen capture completed; allowing fresh camera frames before review capture.");
                    return;
                }
                // Wait for a naturally open wing beat so the detail shot shows both lobes.
                // Animation stays running; no special pose is substituted for the runtime model.
                if (shot == Distances.Length && butterfly != null)
                {
                    Transform wing = butterfly.transform.Find("Right forewing and hindwing");
                    if (wing != null && Mathf.Abs(Mathf.DeltaAngle(0, wing.localEulerAngles.z)) > 18f) return;
                }
                string name = shot < Distances.Length ? "cave-play-" + Distances[shot].ToString("F0") : "butterfly-closeup";
                if (shot < Distances.Length && Array.IndexOf(Distances, Distances[shot]) < shot) name += "-return";
                TropicalRiverSandboxBuilder.Capture(camera, Folder + "/" + name + ".png");
                Append($"CAPTURE {name}.png | camera={camera.transform.position:F2} atmosphere={atmosphere.Weight:F3} fog={RenderSettings.fogDensity:F4} sun={(RenderSettings.sun == null ? 0f : RenderSettings.sun.intensity):F3}");
                ReportWater();
                shot++;
                if (shot < Distances.Length) PoseCourse(Distances[shot]);
                else if (shot == Distances.Length && butterfly != null)
                {
                    camera.fieldOfView = 35f;
                    PoseButterfly();
                    settleUntil = Time.unscaledTime + 2.2f;
                    frames = 0;
                }
                else
                {
                    Append($"DONE captures={shot} runtimeErrors={errors} butterflyMotionObserved={observedButterflyMotion}");
                    Finish();
                }
            }
            catch (Exception exception) { Append("FAIL " + exception); Finish(); }
        }

        private static void PoseCourse(float distance)
        {
            camera.fieldOfView = 60f;
            Vector3 eye = TropicalRiverCourse.CenterAtDistance(distance - 10f) + Vector3.up * 3.25f;
            Vector3 focus = TropicalRiverCourse.CenterAtDistance(distance + 10f) + Vector3.up * 1.35f;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));
            if (boat != null)
            {
                Vector3 position = TropicalRiverCourse.CenterAtDistance(distance - 3.5f) + Vector3.up * 0.03f;
                Quaternion rotation = Quaternion.LookRotation(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(distance - 3.5f)));
                boat.Body.position = position;
                boat.Body.rotation = rotation;
                boat.transform.SetPositionAndRotation(position, rotation);
            }
            Physics.SyncTransforms();
            settleUntil = Time.unscaledTime + (shot == 0 ? 4f : 2.2f);
            frames = 0;
        }

        private static void PoseButterfly()
        {
            Vector3 focus = butterfly.transform.position;
            Vector3 eye = focus - butterfly.transform.forward * 1.15f + butterfly.transform.right * 0.3f + Vector3.up * 1.0f;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));
        }

        private static void ReportWater()
        {
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(camera);
            foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (renderer.name.IndexOf("river", StringComparison.OrdinalIgnoreCase) < 0
                    && renderer.name.IndexOf("water", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!GeometryUtility.TestPlanesAABB(planes, renderer.bounds)) continue;
                Append($"  WATER {renderer.name} enabled={renderer.enabled} layer={renderer.gameObject.layer} bounds={renderer.bounds.center:F2}/{renderer.bounds.size:F2} "
                    + string.Join("; ", renderer.sharedMaterials.Select(m => m == null ? "null" : m.name + " / " + m.shader.name + " queue=" + m.renderQueue)));
            }
            Texture depth = Shader.GetGlobalTexture("_CameraDepthTexture");
            Texture opaque = Shader.GetGlobalTexture("_CameraOpaqueTexture");
            Append($"  TEXTURES depth={(depth == null ? "null" : depth.name + " " + depth.width + "x" + depth.height)} opaque={(opaque == null ? "null" : opaque.name + " " + opaque.width + "x" + opaque.height)} time={Time.time:F2} frame={Time.frameCount}");
        }

        private static void ValidateScene(int butterflyCount)
        {
            GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
            Transform[] transforms = roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true)).ToArray();
            int missingScripts = transforms.Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
            int missingMeshes = roots.SelectMany(root => root.GetComponentsInChildren<MeshFilter>(true)).Count(filter => filter.sharedMesh == null);
            int badMaterials = roots.SelectMany(root => root.GetComponentsInChildren<Renderer>(true))
                .SelectMany(renderer => renderer.sharedMaterials).Count(material => material == null || material.shader == null || ShaderUtil.ShaderHasError(material.shader));
            var decorativeColliders = new HashSet<Collider>();
            foreach (Transform transform in transforms)
                if (transform.name.StartsWith("Cave dressing", StringComparison.OrdinalIgnoreCase) || transform.name.StartsWith("Cave bioluminescent", StringComparison.OrdinalIgnoreCase)
                    || transform.GetComponent<CaveButterflyFlutter>() != null)
                    foreach (Collider collider in transform.GetComponentsInChildren<Collider>(true)) decorativeColliders.Add(collider);
            int enabledDecorativeColliders = decorativeColliders.Count(c => c.enabled && c.gameObject.activeInHierarchy);
            Transform submerged = transforms.FirstOrDefault(t => t.name == "Submerged garden | luminous coral and seaweed");
            if (submerged != null)
            {
                Renderer[] ornaments = submerged.GetComponentsInChildren<Renderer>(true);
                float clearance = ornaments.Min(r => TropicalRiverCourse.Project(r.bounds.center).SurfaceHeight - r.bounds.max.y);
                Append($"SUBMERGED renderers={ornaments.Length} minimumWaterClearance={clearance:F2}m");
                if (clearance < .45f) throw new InvalidOperationException("Submerged ornaments intrude into the water surface.");
            }
            Append($"VALIDATION butterflies={butterflyCount} lights={Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length} missingScripts={missingScripts} missingMeshes={missingMeshes} invalidMaterials={badMaterials} enabledDecorativeColliders={enabledDecorativeColliders}");
            if (missingScripts + missingMeshes + badMaterials + enabledDecorativeColliders > 0)
                throw new InvalidOperationException("Cave validation failed; inspect the counts above.");
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            errors++;
            if (errors <= 12) Append(type + ": " + message);
        }

        private static void Append(string line) => File.AppendAllText(Report, line + "\n");

        private static void Finish()
        {
            Cleanup();
            EditorApplication.isPlaying = false;
        }

        private static void Cleanup()
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            SessionState.SetBool(Flag, false);
            Time.timeScale = originalTimeScale > 0f ? originalTimeScale : 1f;
            Application.runInBackground = originalBackground;
            ShaderUtil.allowAsyncCompilation = originalAsyncCompilation;
            camera = null;
            boat = null;
            butterfly = null;
            atmosphere = null;
        }
    }
}
