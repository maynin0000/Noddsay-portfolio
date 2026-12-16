using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>
    /// Positions a team's actions around the actual outer camera frame, in page coordinates.
    /// Only presentation is driven here; preview ownership, cooldown and combo state stay elsewhere.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public sealed class RaceTeamHudLayout : MonoBehaviour
    {
        public RaceHudLayoutSettings settings;
        public RaceActionStyle actionStyle;
        public RectTransform page, cameraCard, combo, comboGraphic, sos, headerBottom;
        public RaceActionGraphic comboVisual;
        public SosCooldownGraphic sosVisual;
        public RectTransform sosAccent;
        public bool rightTeam;
        public Vector3 comboScale = Vector3.one, sosScale = Vector3.one;
        private readonly Vector3[] corners = new Vector3[4];

        private void OnEnable() => Canvas.willRenderCanvases += RefreshLayout;
        private void OnDisable() => Canvas.willRenderCanvases -= RefreshLayout;
        private void LateUpdate() => RefreshLayout();

        public void RefreshLayout()
        {
            if (!settings || !page || !cameraCard || !combo || !sos) return;
            // An unloaded prefab's screen-space Canvas has zero scale until it is rendered.
            if (Mathf.Abs(page.lossyScale.x) < .0001f || Mathf.Abs(page.lossyScale.y) < .0001f) return;
            Rect frame = Bounds(cameraCard);
            float rowBottom = frame.yMax + settings.cameraGap;
            float top = headerBottom ? Bounds(headerBottom).yMin - settings.cameraGap : page.rect.yMax - settings.edgeInset;
            var comboBody = BodyBounds(combo, comboScale, true);
            var sosBody = BodyBounds(sos, sosScale, true);
            float bodyWidth = comboBody.width + sosBody.width;
            float bodyHeight = Mathf.Max(comboBody.height, sosBody.height);
            // Shrink the two icons together only when necessary. Gaps remain in canvas units.
            // Never resize the camera here: the preview owns its aspect-preserving geometry.
            float fit = Mathf.Min(1, Mathf.Max(0, frame.width - settings.actionGap) / Mathf.Max(.01f, bodyWidth),
                Mathf.Max(0, top - rowBottom) / Mathf.Max(.01f, bodyHeight));
            fit = Mathf.Max(.01f, fit);
            float rowWidth = bodyWidth * fit + settings.actionGap;
            float x = rightTeam ? frame.xMax - rowWidth : frame.xMin;
            // Align the visible bottoms, with SYNC on the team's outside edge.
            Place(rightTeam ? sos : combo, rightTeam ? sosScale : comboScale, fit, new Vector2(x, rowBottom));
            x += (rightTeam ? sosBody.width : comboBody.width) * fit + settings.actionGap;
            Place(rightTeam ? combo : sos, rightTeam ? comboScale : sosScale, fit, new Vector2(x, rowBottom));
        }

        private void Place(RectTransform target, Vector3 authoredScale, float fit, Vector2 bodyMin)
        {
            Vector3 scale = authoredScale * fit;
            if ((target.localScale - scale).sqrMagnitude > .000001f) target.localScale = scale;
            Vector2 delta = bodyMin - BodyBounds(target, scale, false).min;
            if (delta.sqrMagnitude < .000001f) return;
            Vector3 local = target.parent.InverseTransformVector(page.TransformVector(delta));
            target.anchoredPosition += new Vector2(local.x, local.y);
        }

        private Rect BodyBounds(RectTransform target, Vector3 scale, bool unpositioned)
        {
            var rootMatrix = unpositioned
                ? page.worldToLocalMatrix * target.parent.localToWorldMatrix * Matrix4x4.TRS(Vector3.zero, target.localRotation, scale)
                : page.worldToLocalMatrix * target.localToWorldMatrix;
            RectTransform graphic = target;
            Rect body = target.rect;
            if (target == combo && comboGraphic)
            {
                graphic = comboGraphic;
                body = comboVisual ? comboVisual.LayoutBounds : graphic.rect;
            }
            else if (target == sos)
            {
                if (sosVisual) { graphic = sosVisual.rectTransform; body = sosVisual.LayoutBounds; }
            }
            var matrix = rootMatrix * target.worldToLocalMatrix * graphic.localToWorldMatrix;
            Rect bounds = TransformBounds(body, matrix);
            if (target == sos)
            {
                var accent = sosAccent;
                if (accent)
                {
                    var icon = TransformBounds(accent.rect, rootMatrix * target.worldToLocalMatrix * accent.localToWorldMatrix);
                    bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, icon.xMin), Mathf.Min(bounds.yMin, icon.yMin),
                        Mathf.Max(bounds.xMax, icon.xMax), Mathf.Max(bounds.yMax, icon.yMax));
                }
            }
            return bounds;
        }

        private Rect TransformBounds(Rect rect, Matrix4x4 matrix)
        {
            corners[0] = new Vector3(rect.xMin, rect.yMin);
            corners[1] = new Vector3(rect.xMin, rect.yMax);
            corners[2] = new Vector3(rect.xMax, rect.yMax);
            corners[3] = new Vector3(rect.xMax, rect.yMin);
            Vector2 min = matrix.MultiplyPoint3x4(corners[0]), max = min;
            for (int i = 1; i < corners.Length; i++)
            {
                Vector2 point = matrix.MultiplyPoint3x4(corners[i]);
                min = Vector2.Min(min, point); max = Vector2.Max(max, point);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private Rect Bounds(RectTransform target)
        {
            target.GetWorldCorners(corners);
            Vector2 min = page.InverseTransformPoint(corners[0]), max = min;
            for (int i = 1; i < corners.Length; i++)
            {
                Vector2 point = page.InverseTransformPoint(corners[i]);
                min = Vector2.Min(min, point); max = Vector2.Max(max, point);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
