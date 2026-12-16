using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Noddsay.Gameplay
{
    /// <summary>URP RenderGraph fullscreen pass. No shared scene volume or per-team layers are required.</summary>
    public sealed class BoostSpeedLinesFeature : ScriptableRendererFeature
    {
        [SerializeField] private Material material;
        private SpeedLinesPass pass;
        public Material EffectMaterial { get => material; set => material = value; }

        public override void Create() => pass = new SpeedLinesPass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing };

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.camera;
            if (material == null || camera.cameraType != CameraType.Game
                || !camera.TryGetComponent(out BoostCameraEffect effect) || !effect.isActiveAndEnabled || effect.Intensity <= 0f) return;
            pass.Material = material;
            renderer.EnqueuePass(pass);
        }

        private sealed class SpeedLinesPass : ScriptableRenderPass
        {
            private static readonly int IntensityId = Shader.PropertyToID("_BoostIntensity");
            private static readonly int AspectId = Shader.PropertyToID("_ViewAspect");
            private static readonly int ClockId = Shader.PropertyToID("_BoostClock");
            public Material Material;

            public SpeedLinesPass() => requiresIntermediateTexture = true;

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var camera = frameData.Get<UniversalCameraData>().camera;
                if (!camera.TryGetComponent(out BoostCameraEffect effect)) return;
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                var source = resources.activeColorTexture;
                var descriptor = graph.GetTextureDesc(source);
                descriptor.name = "Boost speed lines";
                descriptor.clearBuffer = false;
                var destination = graph.CreateTexture(descriptor);
                var properties = new MaterialPropertyBlock();
                properties.SetFloat(IntensityId, effect.Intensity);
                properties.SetFloat(AspectId, camera.aspect);
                properties.SetFloat(ClockId, Time.timeSinceLevelLoad);
                var parameters = new RenderGraphUtils.BlitMaterialParameters(source, destination, Material, 0, properties);
                graph.AddBlitPass(parameters, passName: "Boost speed lines");
                resources.cameraColor = destination;
            }
        }
    }
}
