using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>Camera-stage ambient light, supplied per renderer without changing the game's RenderSettings.</summary>
    [ExecuteAlways]
    public sealed class MapSelectionWorldLighting : MonoBehaviour
    {
        private void OnEnable() => Apply();

        public void Apply()
        {
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(new Color(.25f, .29f, .31f));
            probe.AddDirectionalLight(Vector3.up, new Color(.60f, .80f, .92f), .40f);
            probe.AddDirectionalLight(new Vector3(-1, .3f, -1).normalized, new Color(.80f, .80f, .68f), .23f);
            probe.AddDirectionalLight(Vector3.down, new Color(.50f, .38f, .22f), .18f);
            var coefficients = new[] { probe };
            var properties = new MaterialPropertyBlock();
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
                renderer.lightProbeUsage = LightProbeUsage.CustomProvided;
                renderer.GetPropertyBlock(properties);
                properties.CopySHCoefficientArraysFrom(coefficients);
                renderer.SetPropertyBlock(properties);
                properties.Clear();
            }
        }
    }
}
