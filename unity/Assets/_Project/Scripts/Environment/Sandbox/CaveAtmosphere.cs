using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Noddsay.EnvironmentSandbox
{
    /// <summary>
    /// Blends the cave atmosphere independently for each camera in Play mode.
    /// Shared lighting and grading are changed only while that camera renders, then restored.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CaveAtmosphere : MonoBehaviour
    {
        [SerializeField] private Color ambientSky = new Color(0.07f, 0.14f, 0.25f);
        [SerializeField] private Color ambientEquator = new Color(0.035f, 0.07f, 0.14f);
        [SerializeField] private Color ambientGround = new Color(0.015f, 0.055f, 0.07f);
        [SerializeField, Min(0f)] private float ambientIntensity = 0.35f;
        [SerializeField] private Color fogColor = new Color(0.012f, 0.018f, 0.026f);
        [SerializeField, Min(0f)] private float fogDensity = 0.028f;
        [SerializeField, Range(0f, 1f), Tooltip("How much of the sun's intensity is removed deep inside.")]
        private float sunDimming = 0.96f;
        [SerializeField] private Volume caveGrade;
        [SerializeField] private ReflectionProbe caveReflection;
        private bool reflectionRequested;
        public void SetGrade(Volume grade) => caveGrade = grade;
        public void SetReflection(ReflectionProbe probe) => caveReflection = probe;
        [SerializeField, Min(1f), Tooltip("Metres of transition inside the mouth and the exit.")]
        private float blendDistance = 12f;

        private readonly Dictionary<Camera, CameraBlend> cameraBlends = new Dictionary<Camera, CameraBlend>();
        private readonly Stack<CameraScope> cameraScopes = new Stack<CameraScope>();
        private RenderState daylight;
        private bool captured;

        /// <summary>0 outside the cave, 1 deep inside; based on the main camera's course position.</summary>
        public float Weight => WeightFor(Camera.main);

        public float WeightFor(Camera camera) => camera != null && cameraBlends.TryGetValue(camera, out var blend) ? blend.Weight : 0f;

        private struct CameraBlend
        {
            public float Weight;
            public int Frame;
        }

        private struct CameraScope
        {
            public Camera Camera;
            public RenderState Previous;
        }

        private struct RenderState
        {
            public Color Sky, Equator, Ground, Fog;
            public float Intensity, Reflection, Density, SunIntensity, GradeWeight;
            public Light Sun;
            public Volume Grade;

            public RenderState(Volume grade)
            {
                Sky = RenderSettings.ambientSkyColor;
                Equator = RenderSettings.ambientEquatorColor;
                Ground = RenderSettings.ambientGroundColor;
                Intensity = RenderSettings.ambientIntensity;
                Reflection = RenderSettings.reflectionIntensity;
                Fog = RenderSettings.fogColor;
                Density = RenderSettings.fogDensity;
                Sun = RenderSettings.sun;
                SunIntensity = Sun != null ? Sun.intensity : 0f;
                Grade = grade;
                GradeWeight = grade != null ? grade.weight : 0f;
            }

            public void Restore()
            {
                RenderSettings.ambientSkyColor = Sky;
                RenderSettings.ambientEquatorColor = Equator;
                RenderSettings.ambientGroundColor = Ground;
                RenderSettings.ambientIntensity = Intensity;
                RenderSettings.reflectionIntensity = Reflection;
                RenderSettings.fogColor = Fog;
                RenderSettings.fogDensity = Density;
                if (Sun != null) Sun.intensity = SunIntensity;
                if (Grade != null) Grade.weight = GradeWeight;
            }
        }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            SceneManager.activeSceneChanged += ActiveSceneChanged;
            CaptureDaylight();
            RenderPipelineManager.beginCameraRendering += BeginCameraRendering;
            RenderPipelineManager.endCameraRendering += EndCameraRendering;
        }

        private void ActiveSceneChanged(Scene previous, Scene current)
        {
            captured = false;
            cameraBlends.Clear();
            CaptureDaylight();
        }

        private void CaptureDaylight()
        {
            // Additive scenes run OnEnable before the loader makes their lighting active.
            // Capturing then would store the menu's ambient light and a missing sun.
            if (SceneManager.GetActiveScene() != gameObject.scene) return;
            daylight = new RenderState(caveGrade);
            reflectionRequested = false;
            captured = true;
        }

        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= ActiveSceneChanged;
            RenderPipelineManager.beginCameraRendering -= BeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= EndCameraRendering;
            // A stage unloading after returning to the menu must not overwrite menu lighting.
            if (captured && SceneManager.GetActiveScene() == gameObject.scene) daylight.Restore();
            cameraScopes.Clear();
            cameraBlends.Clear();
            captured = false;
        }

        private float TargetWeight(Camera camera)
        {
            float distance = TropicalRiverCourse.Project(camera.transform.position).Distance;
            float start = TropicalRiverCourse.DistanceAtParameter(TropicalRiverCourse.CaveStart);
            float end = TropicalRiverCourse.DistanceAtParameter(TropicalRiverCourse.CaveEnd);
            return Mathf.Clamp01((distance - start + 4f) / blendDistance) * Mathf.Clamp01((end - distance + 4f) / blendDistance);
        }

        private void BeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (!captured || camera == null) return;
            float weight = 0f;
            if (camera.cameraType == CameraType.Game)
            {
                if (!cameraBlends.TryGetValue(camera, out var blend)) blend.Frame = -1;
                // A camera can render more than once in a frame (XR or an offscreen capture).
                if (blend.Frame != Time.frameCount)
                {
                    blend.Weight = Mathf.MoveTowards(blend.Weight, TargetWeight(camera), Time.deltaTime * 2.5f);
                    blend.Frame = Time.frameCount;
                    cameraBlends[camera] = blend;
                }
                weight = blend.Weight;
            }
            else if (camera.cameraType == CameraType.SceneView || camera.cameraType == CameraType.Reflection)
                weight = TargetWeight(camera);

            cameraScopes.Push(new CameraScope { Camera = camera, Previous = new RenderState(caveGrade) });
            // URP samples the volume stack and lighting after beginCameraRendering.
            Apply(weight);
        }

        private void EndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (cameraScopes.Count == 0 || cameraScopes.Peek().Camera != camera) return;
            cameraScopes.Pop().Previous.Restore();
        }

        private void LateUpdate()
        {
            if (!captured || caveReflection == null) return;
            float maximumWeight = 0f;
            foreach (var entry in cameraBlends)
                if (entry.Key != null && entry.Key.isActiveAndEnabled)
                    maximumWeight = Mathf.Max(maximumWeight, entry.Value.Weight);
            // An outside camera must not rearm the shared probe while another is inside.
            if (maximumWeight < .05f) reflectionRequested = false;
            if (maximumWeight <= .95f || reflectionRequested) return;
            reflectionRequested = true;
            var previous = new RenderState(caveGrade);
            try
            {
                Apply(1f);
                caveReflection.RenderProbe();
            }
            finally { previous.Restore(); }
        }

        private void Apply(float weight)
        {
            RenderSettings.ambientSkyColor = Color.Lerp(daylight.Sky, ambientSky, weight);
            RenderSettings.ambientEquatorColor = Color.Lerp(daylight.Equator, ambientEquator, weight);
            RenderSettings.ambientGroundColor = Color.Lerp(daylight.Ground, ambientGround, weight);
            RenderSettings.ambientIntensity = Mathf.Lerp(daylight.Intensity, ambientIntensity, weight);
            RenderSettings.reflectionIntensity = Mathf.Lerp(daylight.Reflection, .08f, weight);
            RenderSettings.fogColor = Color.Lerp(daylight.Fog, fogColor, weight);
            RenderSettings.fogDensity = Mathf.Lerp(daylight.Density, fogDensity, weight);
            if (daylight.Sun != null) daylight.Sun.intensity = daylight.SunIntensity * (1f - sunDimming * weight);
            if (caveGrade != null) caveGrade.weight = weight;
        }
    }
}
