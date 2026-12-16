using Noddsay.Gameplay;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    public sealed class RaceWrongWayHud : MonoBehaviour
    {
        public RaceWrongWayMonitor monitor;
        public RectTransform[] signs = new RectTransform[2];
        public CanvasGroup[] groups = new CanvasGroup[2];
        private RaceStageRoot stage;
        private RectTransform area;
        private Canvas canvas;
        public void Bind(RaceStageRoot root) { stage = root; if (monitor) monitor.Bind(root); }
        private void Awake() { area = GetComponent<RectTransform>(); canvas = GetComponentInParent<Canvas>(); Clear(); }
        private void OnDisable() => Clear();
        private void Clear() { foreach (var group in groups) if (group) group.alpha = 0; }
        private void LateUpdate()
        {
            if (!area || !canvas || !monitor || !monitor.settings) return;
            var style = monitor.settings;
            for (int t = 0; t < signs.Length; t++)
            {
                var boat = stage ? stage.Boat(t) : null; var camera = stage ? stage.Camera(t) : null;
                bool visible = boat && camera && monitor.IsWrongWay(t);
                if (visible)
                {
                    Vector3 point = camera.WorldToScreenPoint(boat.Body.position + Vector3.up * style.worldHeight);
                    visible = point.z > 0;
                    if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle(area, point,
                        canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out var position))
                    {
                        var viewport = camera.rect; var rect = area.rect;
                        float half = style.signSize.x * .6f;
                        position.x = Mathf.Clamp(position.x, rect.xMin + viewport.xMin * rect.width + half,
                            rect.xMin + viewport.xMax * rect.width - half);
                        position.y += Mathf.Sin(Time.unscaledTime * Mathf.PI * 2 * style.bobCyclesPerSecond) * style.bobPixels;
                        position.y = Mathf.Clamp(position.y, rect.yMin + style.signSize.y, rect.yMax - style.signSize.y);
                        signs[t].anchoredPosition = position;
                    }
                }
                groups[t].alpha = Mathf.MoveTowards(groups[t].alpha, visible ? 1 : 0, Time.unscaledDeltaTime / style.fadeSeconds);
                signs[t].localScale = Vector3.one * (1 + .035f * Mathf.Sin(Time.unscaledTime * 5));
            }
        }
    }
}
