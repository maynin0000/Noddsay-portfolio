using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Renders the actual item prefabs in a self-contained studio without changing the active course.</summary>
    public static class ItemModelPreview
    {
        private const int StudioLayer = 30;
        private const string ShowcasePath = "Assets/_Project/Scenes/Sandbox/ItemAssetShowcase.unity";
        private const string ReflectionPath = "Assets/_Project/Art/Materials/Items/Item_StudioReflection.cubemap";
        private const string ProfilePath = "Assets/_Project/Art/Materials/Items/Item_StudioVolume.asset";
        private static readonly string[] Prefabs =
        {
            "MysteryItemBox", "WingsPickup", "SirenPickup", "LightningArrowPickup"
        };

        private sealed class RenderSession
        {
            public Scene OriginalScene, Studio;
            public List<Light> OriginalLights;
            public Camera Camera;
            public RenderTexture Target;
            public string Output;
        }

        private static RenderSession pendingRender;
        private static int prepareUpdates;
        public static bool IsRendering => pendingRender != null;
        public static string LastRenderError { get; private set; } = string.Empty;

        static ItemModelPreview()
        {
            AssemblyReloadEvents.beforeAssemblyReload += CancelPendingRender;
            EditorApplication.quitting += CancelPendingRender;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("noddsay/Items/Render Reference Item Preview")]
        private static void RenderMenu() => Debug.Log("ITEM_PREVIEW_SCHEDULED " + Render());

        [MenuItem("noddsay/Items/Build Item Asset Showcase")]
        private static void BuildShowcaseMenu() => Debug.Log("ITEM_SHOWCASE_READY " + BuildShowcase());

        [MenuItem("noddsay/Items/Build and Render Item Preview %#F9")]
        private static void BuildAndRenderMenu()
        {
            BuildShowcaseMenu();
            RenderMenu();
        }

        /// <summary>Schedules rendering and returns the output path. Poll IsRendering before reading the PNG.</summary>
        public static string Render() => BeginRender();

        /// <summary>Keep the studio alive through two editor updates so freshly imported renderers are registered.</summary>
        public static string BeginRender()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before rendering the item studio.");
            if (IsRendering) throw new InvalidOperationException("An item preview is already being rendered.");

            LastRenderError = string.Empty;
            pendingRender = new RenderSession
            {
                OriginalScene = SceneManager.GetActiveScene(),
                OriginalLights = EnabledSceneLights(),
                Output = Path.GetFullPath(Path.Combine(Application.dataPath, "../Artifacts/ItemPreview/reference-items.png"))
            };
            try
            {
                foreach (Light light in pendingRender.OriginalLights) light.enabled = false;
                pendingRender.Studio = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(pendingRender.Studio);
                pendingRender.Camera = PopulateStudio(pendingRender.Studio);
                pendingRender.Camera.enabled = false;
                pendingRender.Target = new RenderTexture(1536, 1024, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = "Item studio render target", antiAliasing = 1,
                    hideFlags = HideFlags.HideAndDontSave
                };
                pendingRender.Target.Create();
                pendingRender.Camera.targetTexture = pendingRender.Target;
                pendingRender.Camera.aspect = 1.5f;
                prepareUpdates = 0;
                EditorApplication.update += CaptureAfterRegistration;
                EditorApplication.QueuePlayerLoopUpdate();
                return pendingRender.Output;
            }
            catch (Exception exception)
            {
                LastRenderError = exception.ToString();
                CleanupPendingRender();
                throw;
            }
        }

        private static void CaptureAfterRegistration()
        {
            if (pendingRender == null) return;
            // delayCall depends on inspector refreshes and can stall while another
            // app has focus. Editor updates also run during background asset work.
            if (++prepareUpdates >= 3)
            {
                EditorApplication.update -= CaptureAfterRegistration;
                CapturePreparedStudio();
                return;
            }
            EditorApplication.QueuePlayerLoopUpdate();
        }

        /// <summary>Completes a prepared capture explicitly when editor delay callbacks are not being pumped.</summary>
        public static void CompleteRender()
        {
            EditorApplication.update -= CaptureAfterRegistration;
            CapturePreparedStudio();
        }

        private static void CapturePreparedStudio()
        {
            if (pendingRender == null) return;
            Texture2D image = null;
            RenderTexture previousTarget = RenderTexture.active;
            bool previousAsyncCompilation = ShaderUtil.allowAsyncCompilation;
            try
            {
                // A one-shot capture must wait for new lit/shadow variants; otherwise
                // URP can silently omit meshes whose shader is still compiling.
                ShaderUtil.allowAsyncCompilation = false;
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    throw new InvalidOperationException("Preview cancelled because Play mode is starting.");
                if (!pendingRender.Studio.IsValid() || !pendingRender.Studio.isLoaded || pendingRender.Camera == null)
                    throw new InvalidOperationException("The prepared item studio was closed before capture.");
                SceneManager.SetActiveScene(pendingRender.Studio);
                Camera camera = pendingRender.Camera;
                RenderTexture target = pendingRender.Target;
                Physics.SyncTransforms();
                if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset)
                {
                    var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                    if (!RenderPipeline.SupportsRenderRequest(camera, request))
                        throw new InvalidOperationException("The active URP renderer does not support a single-camera render request.");
                    RenderPipeline.SubmitRenderRequest(camera, request);
                }
                else camera.Render();

                RenderTexture.active = target;
                image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                image.Apply(false, false);
                Directory.CreateDirectory(Path.GetDirectoryName(pendingRender.Output));
                File.WriteAllBytes(pendingRender.Output, image.EncodeToPNG());
                Debug.Log("ITEM_PREVIEW_RENDERED " + pendingRender.Output);
            }
            catch (Exception exception)
            {
                LastRenderError = exception.ToString();
                Debug.LogException(exception);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = previousAsyncCompilation;
                try
                {
                    RenderTexture.active = previousTarget;
                    if (image != null) Object.DestroyImmediate(image);
                }
                finally { CleanupPendingRender(); }
            }
        }

        private static void CleanupPendingRender()
        {
            EditorApplication.update -= CaptureAfterRegistration;
            RenderSession session = pendingRender;
            if (session == null) return;
            try
            {
                if (session.Camera != null) session.Camera.targetTexture = null;
                if (session.Target != null) { session.Target.Release(); Object.DestroyImmediate(session.Target); }
                if (session.OriginalScene.IsValid() && session.OriginalScene.isLoaded)
                    SceneManager.SetActiveScene(session.OriginalScene);
                if (session.Studio.IsValid() && session.Studio.isLoaded)
                    EditorSceneManager.CloseScene(session.Studio, true);
            }
            finally
            {
                try { RestoreSceneLights(session.OriginalLights); }
                finally { pendingRender = null; }
            }
        }

        private static void CancelPendingRender()
        {
            if (!IsRendering) return;
            LastRenderError = "Preview cancelled because the editor is reloading, quitting, or entering Play mode.";
            CleanupPendingRender();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) CancelPendingRender();
        }

        public static string BuildShowcase()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before building the item studio.");
            if (IsRendering) throw new InvalidOperationException("Wait for the item preview to finish before building its showcase.");
            Scene originalScene = SceneManager.GetActiveScene();
            Scene studio = default;
            List<Light> originalLights = EnabledSceneLights();
            try
            {
                foreach (Light light in originalLights) light.enabled = false;
                studio = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(studio);
                Camera camera = PopulateStudio(studio);
                camera.enabled = true;
                if (!EditorSceneManager.SaveScene(studio, ShowcasePath))
                    throw new IOException("Could not save item showcase: " + ShowcasePath);
                return ShowcasePath;
            }
            finally
            {
                try
                {
                    if (originalScene.IsValid() && originalScene.isLoaded) SceneManager.SetActiveScene(originalScene);
                    if (studio.IsValid() && studio.isLoaded) EditorSceneManager.CloseScene(studio, true);
                }
                finally { RestoreSceneLights(originalLights); }
            }
        }

        private static List<Light> EnabledSceneLights()
        {
            // Snapshot before creating the studio; no asset/prefab lights are included.
            // Temporary property changes deliberately use neither Undo nor SetDirty,
            // and the existing scenes are never saved by this helper.
            var lights = new List<Light>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (Light light in root.GetComponentsInChildren<Light>(true))
                        if (light.enabled) lights.Add(light);
            }
            return lights;
        }

        private static void RestoreSceneLights(List<Light> lights)
        {
            // Originally disabled lights were never changed. Restore even after render/save failures.
            foreach (Light light in lights)
                if (light != null) light.enabled = true;
        }

        private static Camera PopulateStudio(Scene scene)
        {
            var root = new GameObject("REFERENCE ITEMS | local mesh studio");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.layer = StudioLayer;
            Cubemap reflection = EnsureStudioReflection();
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.20f, .25f, .32f);
            RenderSettings.ambientEquatorColor = new Color(.09f, .12f, .18f);
            RenderSettings.ambientGroundColor = new Color(.04f, .05f, .08f);
            RenderSettings.ambientIntensity = .65f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = reflection;
            RenderSettings.reflectionIntensity = 1.10f;

            Vector3[] centres =
            {
                new Vector3(-2.45f, 1.68f, 0f), new Vector3(2.35f, 1.68f, 0f),
                new Vector3(-2.45f, -1.62f, 0f), new Vector3(2.35f, -1.62f, 0f)
            };
            Vector3[] rotations =
            {
                new Vector3(-15f, 25f, 0f), new Vector3(-14f, 42f, 0f),
                new Vector3(-4f, -18f, 0f), new Vector3(-12f, 8f, 15f)
            };
            Vector2[] fit = { new Vector2(3.4f, 2.85f), new Vector2(4.55f, 2.75f),
                new Vector2(4.1f, 2.75f), new Vector2(4.5f, 2.60f) };
            for (int i = 0; i < Prefabs.Length; i++)
            {
                string path = ItemAssetBuilder.PrefabFolder + "/" + Prefabs[i] + ".prefab";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) throw new InvalidOperationException("Missing preview prefab: " + path);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                instance.transform.SetParent(root.transform, false);
                instance.transform.localRotation = Quaternion.Euler(rotations[i]);
                foreach (Transform child in instance.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = StudioLayer;
                foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (MonoBehaviour behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
                Bounds bounds = BoundsOf(instance);
                float scale = Mathf.Min(fit[i].x / Mathf.Max(.01f, bounds.size.x), fit[i].y / Mathf.Max(.01f, bounds.size.y));
                instance.transform.localScale = Vector3.one * scale;
                bounds = BoundsOf(instance);
                instance.transform.position += centres[i] - bounds.center;
                foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Simple;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                }
            }

            var cameraObject = new GameObject("Item studio camera", typeof(Camera));
            cameraObject.transform.SetParent(root.transform, false);
            Camera camera = cameraObject.GetComponent<Camera>();
            cameraObject.transform.position = new Vector3(0f, 0f, -17f);
            cameraObject.transform.rotation = Quaternion.LookRotation(-cameraObject.transform.position, Vector3.up);
            camera.orthographic = true;
            camera.orthographicSize = 3.63f;
            camera.aspect = 1.5f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 60f;
            camera.cullingMask = 1 << StudioLayer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.58f, .78f, .94f, 1f);
            camera.allowHDR = true;
            camera.allowMSAA = false;
            camera.useOcclusionCulling = false;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.volumeLayerMask = 1 << StudioLayer;
            data.volumeTrigger = camera.transform;
            camera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.EveryFrame);

            RenderSettings.sun = AddLight(root.transform, "Large warm key", new Vector3(36f, -32f, 0f), new Color(1f, .94f, .82f), 1.15f);
            RenderSettings.sun.shadows = LightShadows.Soft;
            RenderSettings.sun.shadowBias = .035f;
            RenderSettings.sun.shadowNormalBias = .12f;
            AddLight(root.transform, "Cool frontal fill", new Vector3(-12f, 35f, 0f), new Color(.70f, .86f, 1f), .30f);
            AddLight(root.transform, "Upper rim softbox", new Vector3(48f, 154f, 0f), new Color(.83f, .95f, 1f), .65f);
            var probeObject = new GameObject("HDR studio reflection", typeof(ReflectionProbe));
            probeObject.transform.SetParent(root.transform, false);
            ReflectionProbe probe = probeObject.GetComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Custom;
            probe.customBakedTexture = reflection;
            probe.size = Vector3.one * 80f;
            probe.intensity = 1.10f;
            probe.importance = 100;
            probe.blendDistance = 0f;
            probe.boxProjection = false;

            var volumeObject = new GameObject("Studio glow and colour", typeof(Volume));
            volumeObject.transform.SetParent(root.transform, false);
            volumeObject.layer = StudioLayer;
            Volume volume = volumeObject.GetComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            volume.sharedProfile = EnsureStudioProfile();
            return camera;
        }

        private static Light AddLight(Transform parent, string name, Vector3 rotation, Color color, float intensity)
        {
            var go = new GameObject(name, typeof(Light));
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(rotation);
            Light light = go.GetComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.cullingMask = 1 << StudioLayer;
            light.shadows = LightShadows.None;
            return light;
        }

        private static Bounds BoundsOf(GameObject model)
        {
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("Preview model has no renderers: " + model.name);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static VolumeProfile EnsureStudioProfile()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            bool created = profile == null;
            if (created)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "Item studio bloom";
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            if (!profile.TryGet<Bloom>(out var bloom)) bloom = profile.Add<Bloom>(true);
            bloom.threshold.value = .95f;
            bloom.intensity.value = .45f;
            bloom.scatter.value = .55f;
            bloom.highQualityFiltering.value = true;
            if (!profile.TryGet<Tonemapping>(out var tonemap)) tonemap = profile.Add<Tonemapping>(true);
            tonemap.mode.value = TonemappingMode.Neutral;
            if (!profile.TryGet<ColorAdjustments>(out var colors)) colors = profile.Add<ColorAdjustments>(true);
            colors.postExposure.value = .05f;
            colors.contrast.value = 7f;
            colors.saturation.value = 7f;
            foreach (VolumeComponent component in profile.components)
                if (!EditorUtility.IsPersistent(component)) AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
            return profile;
        }

        private static Cubemap EnsureStudioReflection()
        {
            Cubemap cube = AssetDatabase.LoadAssetAtPath<Cubemap>(ReflectionPath);
            if (cube != null) return cube;
            const int resolution = 128;
            cube = new Cubemap(resolution, TextureFormat.RGBAHalf, true)
            {
                name = "Item studio HDR softboxes", filterMode = FilterMode.Trilinear
            };
            Vector3 key = new Vector3(-.55f, .65f, -.55f).normalized;
            Vector3 fill = new Vector3(.75f, .18f, -.55f).normalized;
            Vector3 rim = new Vector3(.1f, .8f, .6f).normalized;
            for (int face = 0; face < 6; face++)
            {
                var pixels = new Color[resolution * resolution];
                for (int y = 0; y < resolution; y++) for (int x = 0; x < resolution; x++)
                {
                    float u = (x + .5f) / resolution * 2f - 1f;
                    float v = (y + .5f) / resolution * 2f - 1f;
                    Vector3 direction = CubemapDirection((CubemapFace)face, u, v).normalized;
                    Color color = Color.Lerp(new Color(.15f, .20f, .28f), new Color(.60f, .72f, .87f), direction.y * .5f + .5f);
                    color += new Color(1f, .93f, .80f) * (7f * Mathf.Pow(Mathf.Max(0f, Vector3.Dot(direction, key)), 24f));
                    color += new Color(.75f, .88f, 1f) * (4f * Mathf.Pow(Mathf.Max(0f, Vector3.Dot(direction, fill)), 40f));
                    color += new Color(.84f, .95f, 1f) * (5f * Mathf.Pow(Mathf.Max(0f, Vector3.Dot(direction, rim)), 32f));
                    color.a = 1f;
                    pixels[y * resolution + x] = color;
                }
                cube.SetPixels(pixels, (CubemapFace)face);
            }
            cube.Apply(true, false);
            AssetDatabase.CreateAsset(cube, ReflectionPath);
            AssetDatabase.SaveAssetIfDirty(cube);
            return cube;
        }

        private static Vector3 CubemapDirection(CubemapFace face, float u, float v)
        {
            switch (face)
            {
                case CubemapFace.PositiveX: return new Vector3(1f, -v, -u);
                case CubemapFace.NegativeX: return new Vector3(-1f, -v, u);
                case CubemapFace.PositiveY: return new Vector3(u, 1f, v);
                case CubemapFace.NegativeY: return new Vector3(u, -1f, -v);
                case CubemapFace.PositiveZ: return new Vector3(u, -v, 1f);
                default: return new Vector3(-u, -v, -1f);
            }
        }
    }
}
