using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>Scroll only when destinations exceed the available height; keep keyboard focus visible.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(ScrollRect))]
    public sealed class MapDestinationScroll : MonoBehaviour
    {
        public ScrollRect scroll;
        private GameObject lastFocus;
        public bool HasOverflow => scroll && scroll.content && scroll.viewport &&
            scroll.content.rect.height > scroll.viewport.rect.height + .5f;

        private void Awake() { if (!scroll) scroll = GetComponent<ScrollRect>(); }
        private void OnEnable()
        {
            if (!scroll) scroll = GetComponent<ScrollRect>();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1;
            lastFocus = null;
        }
        private void LateUpdate()
        {
            Refresh();
            var focus = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (focus != lastFocus)
            {
                lastFocus = focus;
                if (focus && focus.transform.IsChildOf(scroll.content))
                    EnsureVisible(focus.transform as RectTransform);
            }
        }
        public void Refresh()
        {
            if (!scroll || !scroll.content || !scroll.viewport) return;
            bool overflow = HasOverflow;
            scroll.vertical = overflow;
            if (!overflow)
            {
                scroll.StopMovement();
                scroll.content.anchoredPosition = Vector2.zero;
            }
        }
        public void EnsureVisible(RectTransform item)
        {
            if (!item || !HasOverflow) return;
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, item);
            var rect = scroll.viewport.rect;
            const float margin = 28;
            float shift = bounds.max.y > rect.yMax - margin ? rect.yMax - margin - bounds.max.y :
                bounds.min.y < rect.yMin + margin ? rect.yMin + margin - bounds.min.y : 0;
            if (Mathf.Abs(shift) < .01f) return;
            scroll.StopMovement();
            Vector2 position = scroll.content.anchoredPosition;
            position.y = Mathf.Clamp(position.y + shift, 0, scroll.content.rect.height - rect.height);
            scroll.content.anchoredPosition = position;
        }
    }
}
