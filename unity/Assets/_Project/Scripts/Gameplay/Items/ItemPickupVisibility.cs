using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Gameplay
{
    /// <summary>Visibility is scoped to the rendering camera; collection colliders remain shared.</summary>
    internal static class ItemPickupVisibility
    {
        private static readonly List<ItemPickupZone> zones = new List<ItemPickupZone>();
        internal static void Register(ItemPickupZone zone)
        {
            if (zones.Contains(zone)) return;
            if (zones.Count == 0)
            {
                RenderPipelineManager.beginCameraRendering += Begin;
                RenderPipelineManager.endCameraRendering += End;
                Camera.onPreCull += BeginBuiltin;
                Camera.onPostRender += EndBuiltin;
            }
            zones.Add(zone);
        }
        internal static void Unregister(ItemPickupZone zone)
        {
            zones.Remove(zone);
            if (zones.Count != 0) return;
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            Camera.onPreCull -= BeginBuiltin;
            Camera.onPostRender -= EndBuiltin;
        }
        private static void Begin(ScriptableRenderContext context, Camera camera) => Apply(camera);
        private static void End(ScriptableRenderContext context, Camera camera) => Restore();
        private static void BeginBuiltin(Camera camera) { if (GraphicsSettings.currentRenderPipeline == null) Apply(camera); }
        private static void EndBuiltin(Camera camera) { if (GraphicsSettings.currentRenderPipeline == null) Restore(); }
        internal static void Apply(Camera camera)
        {
            var view = camera != null ? camera.GetComponent<RaceTeamCamera>() : null;
            var team = view != null ? view.Team : null;
            foreach (var zone in zones) if (zone != null) zone.RenderFor(team);
        }
        internal static void Restore()
        {
            foreach (var zone in zones) if (zone != null) zone.RestoreSharedView();
        }
    }
}
