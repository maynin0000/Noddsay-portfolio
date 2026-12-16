using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>Routes input received by the visible world image; foreground UI keeps its own raycasts.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(RawImage))]
    public sealed class MapBackdropInteraction : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IPointerClickHandler, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler,
        IEndDragHandler, IScrollHandler
    {
        public MapSelectionPresentation presentation;

        private RawImage image;
        private int pointerId = int.MinValue;
        private bool pressed, dragged;
        private Vector2 pressPosition, previousPosition;

        private RawImage Image => image ? image : image = GetComponent<RawImage>();
        private bool CanInteract => presentation && presentation.CanInteractWithWorld;

        private void OnDisable() => ResetGesture();

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !CanInteract ||
                !TryViewportPoint(eventData.position, eventData.pressEventCamera, out _)) return;
            pointerId = eventData.pointerId;
            pressed = true;
            dragged = false;
            pressPosition = previousPosition = eventData.position;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || eventData.pointerId != pointerId) return;
            // Keep the gesture's drag flag until OnPointerClick/OnEndDrag has had a chance to reject it.
            pressed = false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || eventData.pointerId != pointerId) return;
            float threshold = EventSystem.current ? EventSystem.current.pixelDragThreshold : 5;
            bool moved = (eventData.position - pressPosition).sqrMagnitude > threshold * threshold;
            if (!dragged && !moved && CanInteract &&
                TryViewportPoint(eventData.position, eventData.pressEventCamera, out var uv))
                presentation.SelectWorldAt(uv);
            ResetGesture();
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) eventData.useDragThreshold = true;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || eventData.pointerId != pointerId ||
                !pressed || !CanInteract) return;
            dragged = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || eventData.pointerId != pointerId || !pressed) return;
            if (!CanInteract) { ResetGesture(); return; }
            float threshold = EventSystem.current ? EventSystem.current.pixelDragThreshold : 5;
            if (!dragged && (eventData.position - pressPosition).sqrMagnitude <= threshold * threshold) return;
            dragged = true;
            var rect = Image.rectTransform;
            // A gesture begun on the background remains valid when the pointer crosses its edge.
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, previousPosition,
                    eventData.pressEventCamera, out var previous) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position,
                    eventData.pressEventCamera, out var current) && rect.rect.width > 0 && rect.rect.height > 0)
                presentation.DragWorld(new Vector2((current.x - previous.x) / rect.rect.width,
                    (current.y - previous.y) / rect.rect.height));
            previousPosition = eventData.position;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (eventData.pointerId == pointerId && eventData.button == PointerEventData.InputButton.Left)
                ResetGesture();
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (CanInteract && TryViewportPoint(eventData.position, eventData.enterEventCamera, out _))
                presentation.ZoomWorld(eventData.scrollDelta.y);
        }

        public bool TryViewportPoint(Vector2 screenPoint, Camera eventCamera, out Vector2 uv)
        {
            uv = default;
            var rect = Image.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPoint, eventCamera, out var local) ||
                !rect.rect.Contains(local) || rect.rect.width <= 0 || rect.rect.height <= 0) return false;
            Vector2 point = new Vector2((local.x - rect.rect.xMin) / rect.rect.width,
                (local.y - rect.rect.yMin) / rect.rect.height);
            Rect textureRect = Image.uvRect;
            uv = textureRect.position + Vector2.Scale(point, textureRect.size);
            return uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1;
        }

        private void ResetGesture()
        {
            pointerId = int.MinValue;
            pressed = dragged = false;
            pressPosition = previousPosition = Vector2.zero;
        }
    }
}
