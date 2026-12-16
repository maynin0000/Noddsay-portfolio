using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>UI geometry only: two constant half-frame viewports join into the original camera image.</summary>
    public static class CameraPreviewLayout
    {
        public static Rect Region(int team) => new Rect(team * .5f, 0, .5f, 1);

        public static Vector2 Fit(float aspect, Vector2 bounds)
        {
            float height = Mathf.Min(bounds.y, bounds.x / Mathf.Max(.01f, aspect));
            return new Vector2(height * aspect, height);
        }

        public static void Place(RectTransform card, Vector2 pageSize, RaceCameraUiSettings settings,
            float sourceAspect, int team, bool docked)
        {
            var full = Fit(sourceAspect, Vector2.Min(settings.recognitionBounds, pageSize - new Vector2(40, 260)));
            var joined = new Vector2(full.x * .5f, full.y);
            var cornerSize = Fit(sourceAspect * .5f, settings.dockedBounds);
            var center = Vector2.Scale(pageSize, settings.recognitionCenter);
            var origin = center - full * .5f + new Vector2(team * joined.x, 0);
            var destination = new Vector2(team == 0 ? settings.dockedInset.x : pageSize.x - settings.dockedInset.x - cornerSize.x,
                pageSize.y - settings.dockedInset.y - cornerSize.y);
            var position = docked ? destination : origin;
            var size = docked ? cornerSize : joined;
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0, 1);
            card.localScale = Vector3.one;
            card.anchoredPosition = new Vector2(position.x, -position.y);
            card.sizeDelta = size;
            NodleihiUi.LayoutTeamCamera(card, team * 2);
        }
    }
}
