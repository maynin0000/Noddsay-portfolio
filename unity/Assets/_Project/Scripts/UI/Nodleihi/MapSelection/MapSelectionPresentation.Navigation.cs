using UnityEngine;

namespace Noddsay.Nodleihi.MapSelection
{
    public sealed partial class MapSelectionPresentation
    {
        private float navigationPanTarget, navigationPan;
        private float navigationZoomTarget = 1, navigationZoom = 1;
        private MapDioramaPicking picking;

        public bool CanInteractWithWorld => isActiveAndEnabled && world && entryReveal >= 1 && !IsMoving && !preparing;

        /// <summary>Pointer delta is measured as a fraction of the displayed background rectangle.</summary>
        public void DragWorld(Vector2 normalizedDelta)
        {
            if (!CanInteractWithWorld) return;
            Transform anchor = NavigationAnchor;
            if (!anchor) return;
            // Move the camera along the world's east-west rail. Dragging the scenery left reveals
            // the next region to the right; vertical pointer movement never tilts the camera.
            float width = 2 * NavigationFocusDistance(anchor) * navigationZoom *
                Mathf.Tan(world.lens.fieldOfView * .5f * Mathf.Deg2Rad) * world.lens.aspect;
            Vector2 limits = NavigationPanLimits(anchor,navigationZoom);
            navigationPanTarget = Mathf.Clamp(navigationPanTarget - normalizedDelta.x * width,limits.x,limits.y);
        }

        public void ZoomWorld(float wheelSteps)
        {
            if (!CanInteractWithWorld) return;
            navigationZoomTarget = Mathf.Clamp(navigationZoomTarget * Mathf.Exp(-Mathf.Clamp(wheelSteps,-3,3) * .10f),.76f,1.25f);
        }

        public bool SelectWorldAt(Vector2 uv)
        {
            if (!CanInteractWithWorld || uv.x < 0 || uv.x > 1 || uv.y < 0 || uv.y > 1) return false;
            if (!picking || picking.gameObject != world.gameObject) picking = world.GetComponent<MapDioramaPicking>();
            if (!picking) return false;
            int index = picking.Pick(world.lens.ViewportPointToRay(new Vector3(uv.x,uv.y,0)));
            if (index < 0 || index >= destinations.Length || !cards[index].interactable) return false;
            Select(index);
            return true;
        }

        private void ResetWorldNavigation()
        {
            navigationPanTarget = navigationPan = 0;
            navigationZoomTarget = navigationZoom = 1;
        }

        private void ApplyWorldNavigation(float deltaTime)
        {
            Transform anchor = NavigationAnchor;
            if (!anchor) return;
            float blend = 1 - Mathf.Exp(-Mathf.Max(0,deltaTime) * 16);
            navigationZoom = Mathf.Lerp(navigationZoom,navigationZoomTarget,blend);
            Vector2 limits = NavigationPanLimits(anchor,navigationZoom);
            navigationPanTarget = Mathf.Clamp(navigationPanTarget,limits.x,limits.y);
            navigationPan = Mathf.Lerp(navigationPan,navigationPanTarget,blend);
            Vector3 focus = anchor.position + anchor.forward * NavigationFocusDistance(anchor);
            Vector3 passiveFocus = anchor.position + anchor.forward * OverviewFocusDistance;
            Quaternion passive = Quaternion.AngleAxis(-overviewAngles.x,world.transform.up)
                * Quaternion.AngleAxis(overviewAngles.y,anchor.right);
            Vector3 passivePosition = passiveFocus + passive * (anchor.position-passiveFocus);
            // Preserve the small passive overview motion, but manual dragging only translates.
            // Both the authored angle and the vertical/depth position remain unchanged by a drag.
            Vector3 position = focus + (passivePosition-focus) * navigationZoom + world.transform.right * navigationPan;
            world.lens.transform.SetPositionAndRotation(position,passive*anchor.rotation);
        }

        private Transform NavigationAnchor => selected >= 0 && selected < world.closeups.Length
            ? world.closeups[selected] : world.overview;

        private float NavigationFocusDistance(Transform anchor)
        {
            Vector3 position = world.transform.InverseTransformPoint(anchor.position);
            Vector3 forward = world.transform.InverseTransformDirection(anchor.forward);
            return forward.y < -.03f ? Mathf.Clamp((position.y-2) / -forward.y,15,140) : OverviewFocusDistance;
        }

        private Vector2 NavigationPanLimits(Transform anchor,float zoom)
        {
            if (!picking || picking.gameObject != world.gameObject) picking = world.GetComponent<MapDioramaPicking>();
            Vector3 cameraPosition = anchor.position + anchor.forward * NavigationFocusDistance(anchor) * (1-zoom);
            Vector3 axis = world.transform.right;
            float slope = (world.browseFocusViewportX * 2-1) *
                Mathf.Tan(world.lens.fieldOfView * .5f * Mathf.Deg2Rad) * world.lens.aspect;
            float denominator = Vector3.Dot(axis,anchor.right) - slope * Vector3.Dot(axis,anchor.forward);
            Vector2 range = Vector2.zero;
            if (Mathf.Abs(denominator) < .1f) return range;
            if (picking && picking.destinations != null)
                foreach (Transform destination in picking.destinations)
                    ExtendPanRange(destination,anchor,cameraPosition,slope,denominator,ref range);
            ExtendPanRange(world.browseEnd,anchor,cameraPosition,slope,denominator,ref range);
            return range;
        }

        private void ExtendPanRange(Transform region,Transform anchor,Vector3 cameraPosition,
            float slope,float denominator,ref Vector2 range)
        {
            if (!region) return;
            Vector3 offset = region.position + world.transform.up * 2 - cameraPosition;
            if (Vector3.Dot(offset,anchor.forward) <= .1f) return;
            float pan = (Vector3.Dot(offset,anchor.right) - slope * Vector3.Dot(offset,anchor.forward)) / denominator;
            range.x = Mathf.Min(range.x,pan);
            range.y = Mathf.Max(range.y,pan);
        }
    }
}
