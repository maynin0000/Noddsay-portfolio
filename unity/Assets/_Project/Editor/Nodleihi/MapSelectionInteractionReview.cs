using System;
using System.Collections.Generic;
using System.Linq;
using Noddsay.Nodleihi.MapSelection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Exercises the real background handlers against the currently authored islands and camera poses.</summary>
    public static class MapSelectionInteractionReview
    {
        public static void Run(MapSelectionPresentation view, Action<bool, string> require)
        {
            var input = view.viewport.GetComponent<MapBackdropInteraction>();
            var picking = view.World.GetComponent<MapDioramaPicking>();
            bool connected = input && input.presentation == view && view.viewport.raycastTarget &&
                picking && picking.destinations != null && picking.destinations.Length == view.destinations.Length &&
                picking.destinations.All(root => root);
            require(connected, "background image input and all selectable island roots are connected");
            if (!connected) return;
            var system = EventSystem.current;
            require(system, "background interaction has an active EventSystem");
            if (!system) return;
            var previousFocus = system.currentSelectedGameObject;
            var anchors = new[] { view.World.overview }.Concat(view.World.closeups).ToArray();
            var anchorPositions = anchors.Select(pose => pose.position).ToArray();
            var anchorRotations = anchors.Select(pose => pose.rotation).ToArray();
            system.SetSelectedGameObject(null);

            try
            {
                ResetOverview(view);
                var camera = view.World.lens;
                Vector3 neutralPosition = camera.transform.position;
                Quaternion neutralRotation = camera.transform.rotation;
                Vector2 start = ScreenPoint(view, new Vector2(.65f,.82f));
                var drag = Pointer(system, start);
                input.OnPointerDown(drag);
                input.OnInitializePotentialDrag(drag);
                drag.position = ScreenPoint(view, new Vector2(.73f,.86f));
                input.OnBeginDrag(drag);
                input.OnDrag(drag);
                input.OnPointerUp(drag);
                input.OnEndDrag(drag);
                SettleNavigation(view);
                Vector3 rail = view.World.transform.right;
                Vector3 displacement = camera.transform.position-neutralPosition;
                require(view.SelectedIndex == -1 && Quaternion.Angle(camera.transform.rotation, neutralRotation) < .03f &&
                    Vector3.Dot(displacement,rail) < -1 && Vector3.ProjectOnPlane(displacement,rail).magnitude < .001f,
                    "dragging scenery right scrolls the camera left without orbiting, tilting or selecting a destination");
                require(AnchorsMatch(anchors,anchorPositions,anchorRotations),
                    "manual overview exploration never changes authored camera anchors");
                Vector3 beforeVertical = camera.transform.position;
                view.DragWorld(new Vector2(0,.5f));
                SettleNavigation(view);
                require(Vector3.Distance(beforeVertical,camera.transform.position)<.001f &&
                    Quaternion.Angle(camera.transform.rotation,neutralRotation)<.03f,
                    "vertical drag is ignored by the horizontal world rail");

                Vector3 beforeZoom = camera.transform.position;
                Vector3 forward = camera.transform.forward;
                Quaternion beforeZoomRotation = camera.transform.rotation;
                var wheel = Pointer(system, start);
                wheel.scrollDelta = new Vector2(0,2);
                input.OnScroll(wheel);
                SettleNavigation(view);
                require(Vector3.Dot(camera.transform.position-beforeZoom,forward) > .25f &&
                    Quaternion.Angle(camera.transform.rotation,beforeZoomRotation) < .03f,
                    "positive background wheel input zooms closer without changing the authored camera angle");

                ReviewHorizontalRange(view,picking,require);

                ResetOverview(view);
                require(PoseMatches(camera.transform,view.World.overview),
                    "whole-world reset restores the exact user-authored overview after manual navigation");

                for (int index = 0; index < picking.destinations.Length; index++)
                {
                    bool visible = FindVisibleIsland(view,picking,index,out Vector2 uv);
                    // Islands beyond the authored overview (the Christmas run) are reached by browsing right along the rail.
                    for (int pan = 0; !visible && pan < 16; pan++)
                    {
                        view.DragWorld(new Vector2(-.25f,0));
                        SettleNavigation(view);
                        visible = FindVisibleIsland(view,picking,index,out uv);
                    }
                    require(visible,"island " + index + " exposes a pickable point outside foreground UI");
                    if (!visible) return;
                    Click(input,system,ScreenPoint(view,uv));
                    require(view.SelectedIndex == index && view.IsMoving,
                        "clicking island " + index + " selects its matching destination and starts the camera transition");

                    Vector3 departure = camera.transform.position;
                    Quaternion departureRotation = camera.transform.rotation;
                    view.DragWorld(new Vector2(.8f,.8f));
                    view.ZoomWorld(3);
                    bool switched = view.SelectWorldAt(uv);
                    require(!view.CanInteractWithWorld && !switched && view.SelectedIndex == index &&
                        camera.transform.position == departure && camera.transform.rotation == departureRotation,
                        "camera travel blocks additional background clicks, drag and wheel input");
                    view.Tick(5);
                    SettleNavigation(view);
                    require(PoseMatches(camera.transform,view.World.closeups[index]),
                        "blocked transition input is not queued for the destination closeup");

                    if (index == 0)
                    {
                        ReviewDetailsRouting(view,input,system,require);
                        Quaternion selectedRotation = camera.transform.rotation;
                        Vector3 selectedPosition = camera.transform.position;
                        view.DragWorld(new Vector2(-.04f,.02f));
                        SettleNavigation(view);
                        Vector3 selectedPan = camera.transform.position-selectedPosition;
                        require(view.SelectedIndex == index && Quaternion.Angle(camera.transform.rotation,selectedRotation) < .03f &&
                            Vector3.Dot(selectedPan,rail) > .5f && Vector3.ProjectOnPlane(selectedPan,rail).magnitude < .001f &&
                            AnchorsMatch(anchors,anchorPositions,anchorRotations),
                            "selected-map dragging also pans horizontally while preserving selection and its authored camera pose");
                    }
                    visible = FindVisibleIsland(view,picking,index,out uv);
                    require(visible,"selected island " + index + " remains pickable in its closeup");
                    if (!visible) return;
                    Click(input,system,ScreenPoint(view,uv));
                    require(view.SelectedIndex == -1 && view.IsMoving,
                        "clicking the selected island again clears it just like its UI card");
                    view.Tick(5);
                    SettleNavigation(view);
                }

                bool riverVisible = FindVisibleIsland(view,picking,0,out Vector2 riverUv);
                require(riverVisible,"river remains pickable after repeated background selection");
                if (!riverVisible) return;
                var draggedClick = Pointer(system,ScreenPoint(view,riverUv));
                input.OnPointerDown(draggedClick);
                input.OnInitializePotentialDrag(draggedClick);
                draggedClick.position += new Vector2(36,18);
                input.OnBeginDrag(draggedClick);
                input.OnDrag(draggedClick);
                input.OnPointerUp(draggedClick);
                input.OnPointerClick(draggedClick);
                input.OnEndDrag(draggedClick);
                require(view.SelectedIndex == -1,"releasing a dragged island gesture never also selects the island");
                ResetOverview(view);

                view.SetPreparing(true);
                var blocked = Pointer(system,ScreenPoint(view,riverUv));
                input.OnPointerDown(blocked);
                input.OnPointerUp(blocked);
                input.OnPointerClick(blocked);
                blocked.scrollDelta = Vector2.up * 3;
                input.OnScroll(blocked);
                view.DragWorld(Vector2.one);
                require(!view.CanInteractWithWorld && !view.SelectWorldAt(riverUv) && view.SelectedIndex == -1,
                    "match preparation locks all background interaction paths");
                view.SetPreparing(false);
                SettleNavigation(view);
                require(PoseMatches(camera.transform,view.World.overview),
                    "preparation unlock does not replay blocked drag or zoom input");

                ReviewUiRouting(view,input,system,require);
                bool sky = FindEmptyBackground(view,picking,out Vector2 skyUv);
                require(sky,"overview includes an unobstructed sea or sky point for empty-space input");
                if (sky)
                {
                    Click(input,system,ScreenPoint(view,skyUv));
                    require(view.SelectedIndex == -1 && !view.IsMoving,
                        "clicking empty sea or sky does not select a destination");
                }
                require(AnchorsMatch(anchors,anchorPositions,anchorRotations),
                    "background navigation and picking preserve all user-authored camera transforms");
            }
            finally
            {
                view.SetPreparing(false);
                ResetOverview(view);
                if (previousFocus && previousFocus.activeInHierarchy) system.SetSelectedGameObject(previousFocus);
            }
        }

        private static void ReviewUiRouting(MapSelectionPresentation view, MapBackdropInteraction input,
            EventSystem system, Action<bool,string> require)
        {
            var card = (RectTransform)view.cards[0].transform;
            // Picking a lower island scrolls its card into view; bring the first card back before probing it.
            var list = card.GetComponentInParent<MapDestinationScroll>();
            if (list) list.EnsureVisible(card);
            Canvas.ForceUpdateCanvases();
            Vector2 point = RectTransformUtility.WorldToScreenPoint(EventCamera(view),card.TransformPoint(card.rect.center));
            var pointer = Pointer(system,point);
            var hits = new List<RaycastResult>();
            system.RaycastAll(pointer,hits);
            bool foreground = hits.Count > 0 && hits[0].gameObject != view.viewport.gameObject &&
                hits[0].gameObject.transform.IsChildOf(view.cards[0].transform);
            require(foreground,"destination UI wins the raycast over the background image");
            if (!foreground) return;
            var scroll = view.GetComponentInChildren<ScrollRect>();
            var receiver = ExecuteEvents.GetEventHandler<IScrollHandler>(hits[0].gameObject);
            require(scroll && receiver == scroll.gameObject && receiver != input.gameObject,
                "wheel input over a card is routed to the destination list, not the background");
            if (!scroll || receiver != scroll.gameObject) return;
            Vector2 contentPosition = scroll.content.anchoredPosition;
            Vector3 cameraPosition = view.World.lens.transform.position;
            Quaternion cameraRotation = view.World.lens.transform.rotation;
            try
            {
                pointer.scrollDelta = Vector2.up * 2;
                ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,pointer,ExecuteEvents.scrollHandler);
                SettleNavigation(view);
                require(Vector3.Distance(cameraPosition,view.World.lens.transform.position) < .001f &&
                    Quaternion.Angle(cameraRotation,view.World.lens.transform.rotation) < .01f,
                    "scrolling the UI list leaves background zoom and horizontal pan unchanged");
            }
            finally { scroll.StopMovement(); scroll.content.anchoredPosition = contentPosition; }
        }

        private static void ReviewHorizontalRange(MapSelectionPresentation view,MapDioramaPicking picking,
            Action<bool,string> require)
        {
            ResetOverview(view);
            Transform camera = view.World.lens.transform;
            Vector3 origin = camera.position;
            Quaternion angle = camera.rotation;
            Vector3 rail = view.World.transform.right;
            view.DragWorld(new Vector2(-100,0));
            SettleNavigation(view);
            Vector3 rightEnd = camera.position;
            view.DragWorld(new Vector2(-100,0));
            SettleNavigation(view);
            require(Vector3.Dot(rightEnd-origin,rail)>20 && Vector3.Distance(rightEnd,camera.position)<.001f &&
                Quaternion.Angle(camera.rotation,angle)<.03f,
                "horizontal browsing reaches and clamps at the region beyond the desert without orbiting");
            Transform future = view.World.browseEnd;
            require(future && !picking.destinations.Contains(future),
                "the fog-covered future region extends the browsing rail without becoming a selectable map");
            if (future)
            {
                Vector3 projected = view.World.lens.WorldToViewportPoint(future.position+view.World.transform.up*2);
                require(projected.z>0 && Mathf.Abs(projected.x-view.World.browseFocusViewportX)<.005f &&
                    projected.y>.1f && projected.y<.9f,
                    "the rightmost fog region is framed in the usable area beside the destination list");
                MapSelectionReview.Capture("10-horizontal-fog-end",view);
                Vector3 savedPosition = future.localPosition;
                try
                {
                    future.localPosition += Vector3.right*12;
                    view.DragWorld(new Vector2(-100,0));
                    SettleNavigation(view);
                    require(Vector3.Dot(camera.position-rightEnd,rail)>10,
                        "moving the future-region marker farther right automatically extends the browsing range");
                }
                finally { future.localPosition = savedPosition; }
            }
            view.DragWorld(new Vector2(100,0));
            SettleNavigation(view);
            Vector3 leftEnd = camera.position;
            view.DragWorld(new Vector2(100,0));
            SettleNavigation(view);
            require(Vector3.Dot(leftEnd-origin,rail)<-1 && Vector3.Distance(leftEnd,camera.position)<.001f &&
                Quaternion.Angle(camera.rotation,angle)<.03f,
                "the first island bounds the left end of the horizontal map sequence");
            ResetOverview(view);
        }

        private static void ReviewDetailsRouting(MapSelectionPresentation view, MapBackdropInteraction input,
            EventSystem system, Action<bool,string> require)
        {
            // These selection tests run within one editor update. Render the newly enabled paper
            // and checkmark before asking the GraphicRaycaster about their canvas depth/culling.
            foreach (var feedback in view.GetComponentsInChildren<MapButtonFeedback>(true))
                for (int i=0;i<12;i++) feedback.Tick(.1f);
            MapSelectionReview.Capture("09-world-picked-river",view);
            Canvas.ForceUpdateCanvases();
            var panel = (RectTransform)view.details.transform;
            var pointer = Pointer(system,RectTransformUtility.WorldToScreenPoint(EventCamera(view),
                panel.TransformPoint(new Vector3(panel.rect.xMin+panel.rect.width*.4f,panel.rect.center.y,0))));
            var hits = new List<RaycastResult>();
            system.RaycastAll(pointer,hits);
            bool blocked = hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(panel);
            require(blocked,"destination description paper blocks background raycasts (top: "+
                (hits.Count>0 ? hits[0].gameObject.name : "none")+")");
            if (blocked)
            {
                Vector3 position = view.World.lens.transform.position;
                pointer.scrollDelta = Vector2.up * 2;
                ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,pointer,ExecuteEvents.scrollHandler);
                SettleNavigation(view);
                require(Vector3.Distance(position,view.World.lens.transform.position)<.001f && view.SelectedIndex==0,
                    "wheel input on the description paper does not zoom or deselect the island");
            }
            var mark = view.cards[0].GetComponent<MapButtonFeedback>().selectedMark.transform as RectTransform;
            // The check protrudes above the card; its upper half must still route to the card button.
            pointer = Pointer(system,RectTransformUtility.WorldToScreenPoint(EventCamera(view),
                mark.TransformPoint(new Vector3(mark.rect.center.x,mark.rect.yMax-4,0))));
            hits.Clear();system.RaycastAll(pointer,hits);
            require(hits.Count>0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject)==view.cards[0].gameObject,
                "the protruding selection check routes clicks to its card instead of the world");
        }

        private static bool FindVisibleIsland(MapSelectionPresentation view, MapDioramaPicking picking,
            int index, out Vector2 uv)
        {
            var root = picking.destinations[index];
            var points = new List<Vector3> { root.position + view.World.transform.up * 2 };
            // A small set of authored geometry centres survives island relocation and camera adjustment.
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>()
                .Where(renderer => renderer.enabled && !renderer.forceRenderingOff)
                .OrderByDescending(renderer => renderer.bounds.size.sqrMagnitude).Take(16))
            {
                Bounds bounds = renderer.bounds;
                points.Add(bounds.center);
                float step = Mathf.Min(bounds.extents.magnitude * .35f,3);
                points.Add(bounds.center + view.World.lens.transform.right * step);
                points.Add(bounds.center - view.World.lens.transform.right * step);
            }
            foreach (Vector3 point in points)
            {
                Vector3 projected = view.World.lens.WorldToViewportPoint(point);
                if (projected.z <= 0 || projected.x <= .32f || projected.x >= .97f ||
                    projected.y <= .08f || projected.y >= .92f) continue;
                Vector2 candidate = new Vector2(projected.x,projected.y);
                if (picking.Pick(view.World.lens.ViewportPointToRay(candidate)) != index || !BackgroundOnTop(view,candidate)) continue;
                uv = candidate;
                return true;
            }
            uv = default;
            return false;
        }

        private static bool FindEmptyBackground(MapSelectionPresentation view, MapDioramaPicking picking, out Vector2 uv)
        {
            foreach (var candidate in new[] { new Vector2(.6f,.95f), new Vector2(.5f,.94f), new Vector2(.7f,.9f),
                new Vector2(.55f,.82f), new Vector2(.8f,.75f), new Vector2(.6f,.18f) })
            {
                if (picking.Pick(view.World.lens.ViewportPointToRay(candidate)) >= 0 || !BackgroundOnTop(view,candidate)) continue;
                uv = candidate;
                return true;
            }
            uv = default;
            return false;
        }

        private static bool BackgroundOnTop(MapSelectionPresentation view,Vector2 uv)
        {
            var pointer = Pointer(EventSystem.current,ScreenPoint(view,uv));
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer,hits);
            return hits.Count > 0 && hits[0].gameObject == view.viewport.gameObject;
        }

        private static Camera EventCamera(MapSelectionPresentation view)
        {
            var canvas = view.viewport.GetComponentInParent<Canvas>();
            return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        }

        private static Vector2 ScreenPoint(MapSelectionPresentation view,Vector2 uv)
        {
            Rect texture = view.viewport.uvRect;
            Vector2 normalized = new Vector2((uv.x-texture.x) / texture.width,(uv.y-texture.y) / texture.height);
            var transform = view.viewport.rectTransform;
            Rect rect = transform.rect;
            return RectTransformUtility.WorldToScreenPoint(EventCamera(view),transform.TransformPoint(
                new Vector3(rect.xMin+rect.width*normalized.x,rect.yMin+rect.height*normalized.y,0)));
        }

        private static PointerEventData Pointer(EventSystem system,Vector2 position)
        {
            var pointer = new PointerEventData(system)
            { pointerId = -1,button = PointerEventData.InputButton.Left,position = position,pressPosition = position };
            var hits = new List<RaycastResult>();
            system.RaycastAll(pointer,hits);
            if (hits.Count > 0) pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
            return pointer;
        }

        private static void Click(MapBackdropInteraction input,EventSystem system,Vector2 position)
        {
            var pointer = Pointer(system,position);
            input.OnPointerDown(pointer); input.OnPointerUp(pointer); input.OnPointerClick(pointer);
        }

        private static void ResetOverview(MapSelectionPresentation view)
        {
            view.ShowOverview(); view.Tick(5); SettleNavigation(view);
            foreach (var feedback in view.GetComponentsInChildren<MapButtonFeedback>(true))
                for (int i=0;i<12;i++) feedback.Tick(.1f);
            Canvas.ForceUpdateCanvases();
        }

        private static void SettleNavigation(MapSelectionPresentation view)
        { for (int i = 0; i < 60; i++) view.TickOverviewMotion(Vector2.zero,.033f); }

        private static bool PoseMatches(Transform camera,Transform anchor) =>
            Vector3.Distance(camera.position,anchor.position) < .001f && Quaternion.Angle(camera.rotation,anchor.rotation) < .01f;

        private static bool AnchorsMatch(Transform[] anchors,Vector3[] positions,Quaternion[] rotations) =>
            anchors.Select((anchor,index) => anchor.position == positions[index] && Quaternion.Angle(anchor.rotation,rotations[index]) < .001f).All(same => same);
    }
}
