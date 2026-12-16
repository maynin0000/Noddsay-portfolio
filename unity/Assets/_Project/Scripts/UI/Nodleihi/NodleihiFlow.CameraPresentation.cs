using System.Linq;
using Noddsay.Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi
{
    /// <summary>Camera cards: the stage's shared preview texture (IMotionPreviewSource) cropped per team/player; no webcam is opened here.</summary>
    public sealed partial class NodleihiFlow
    {
        public RaceCameraUiSettings cameraUiSettings;
        public bool CameraDocked { get; private set; }
        public float CameraDockProgress { get; private set; }
        private CanvasGroup[] cameraCheckChrome;
        private float completedPreviewTime;
        private readonly System.Collections.Generic.Dictionary<NodleihiPage, RawImage[]> feedCache = new System.Collections.Generic.Dictionary<NodleihiPage, RawImage[]>();

        private readonly System.Collections.Generic.Dictionary<RawImage, UI.CameraPlayerDivider> dividerCache = new System.Collections.Generic.Dictionary<RawImage, UI.CameraPlayerDivider>();

        private RawImage[] Feeds(NodleihiPage page)
        {
            if (!feedCache.TryGetValue(page, out var feeds) || feeds.Any(f => !f))
                feedCache[page] = feeds = pages[(int)page].GetComponentsInChildren<RawImage>(true).Where(r => r.name == "Feed").ToArray();
            return feeds;
        }

        private void UpdateCameraDock()
        {
            if (raceIntro) raceIntro.Tick(CameraCheckReady, Time.unscaledDeltaTime);
            CameraDocked = raceIntro && raceIntro.IsReady;
            SetCameraDockLayout(raceIntro ? raceIntro.DockProgress : 0);
            if (!CameraCheckReady)
            {
                Set(NodleihiPage.Camera, "Header/Heading", "머리 위로 큰 원을 그려주세요");
                Set(NodleihiPage.Camera, "Instruction/Hint", "손·팔꿈치·어깨가 화면 안에 들어오게 해주세요");
                return;
            }
            Set(NodleihiPage.Camera, "Header/Heading", "모두 확인 완료!");
            Set(NodleihiPage.Camera, "Instruction/Hint", "출발 준비가 끝났어요\n잠시 후 경기가 시작됩니다");
        }

        private float PreviewAspect
        {
            get
            {
                var texture = Stage && Stage.Feed != null ? Stage.Feed.Current : null;
                return texture && texture.height > 0 ? texture.width / (float)texture.height
                    : cameraUiSettings ? cameraUiSettings.fallbackAspect : 16f / 9;
            }
        }

        private void SetCameraDockLayout(float t)
        {
            CameraDockProgress = t;
            if (!cameraUiSettings) return;
            var page = (RectTransform)pages[(int)NodleihiPage.Camera].transform;
            bool recognizing = !raceIntro || raceIntro.Phase == Gameplay.RaceIntroPhase.WaitingForRecognition || raceIntro.Phase == Gameplay.RaceIntroPhase.Inactive;
            if (cameraCheckChrome == null || cameraCheckChrome.Any(group => !group))
            {
                cameraCheckChrome = new[] { "Header", "Instruction", "LoadState", "Recognition shade", "CheckPractice" }
                    .Select(name => page.Find(name)).Where(node => node)
                    .Select(node =>
                    {
                        if (!node.TryGetComponent<CanvasGroup>(out var group)) group = node.gameObject.AddComponent<CanvasGroup>();
                        return group;
                    }).ToArray();
                var count = Find<TMP_Text>(NodleihiPage.Camera, "Countdown");
                count.rectTransform.anchoredPosition = cameraUiSettings.countdownPosition;
                count.rectTransform.sizeDelta = cameraUiSettings.countdownSize;
                count.fontSize = cameraUiSettings.countdownFontSize; count.color = cameraUiSettings.countdownColor;
                count.outlineColor = cameraUiSettings.countdownOutlineColor; count.outlineWidth = cameraUiSettings.countdownOutlineWidth;
            }
            // Show the completed, team-coloured full frame briefly, then hide it during the existing intro.
            // Once the intro has split the screen, the team cameras return in the same bottom corners the race page uses,
            // so the players see themselves during the rowing check and the countdown (no moving/resizing video).
            float aspect = PreviewAspect;
            completedPreviewTime = recognizing ? 0 : completedPreviewTime + Time.unscaledDeltaTime;
            bool showPreview = recognizing || completedPreviewTime < cameraUiSettings.completedPreviewHold;
            bool corner = raceIntro && raceIntro.IsReady;
            foreach (var group in cameraCheckChrome)
            {
                bool visible = group.name == "CheckPractice" ? recognizing : showPreview;
                group.alpha = visible ? 1 : 0; group.blocksRaycasts = visible; group.interactable = visible;
            }
            for (int team = 0; team < 2; team++)
            {
                var panel = Find<RectTransform>(NodleihiPage.Camera, "TeamCamera" + team);
                UI.CameraPreviewLayout.Place(panel, page.rect.size, cameraUiSettings, aspect, team, corner);
                if (panel.TryGetComponent<CanvasGroup>(out var panelGroup)) panelGroup.alpha = showPreview || corner ? 1 : 0;
                var border = panel.Find("Team border");
                if (border && border.TryGetComponent<CanvasGroup>(out var borderGroup)) borderGroup.alpha = recognizing ? 0 : 1;
                for (int side = 0; side < 2; side++)
                {
                    int player = team * 2 + side;
                    var badge = Find<RectTransform>(NodleihiPage.Camera, "Ready" + player);
                    var group = badge.GetComponent<CanvasGroup>();
                    if (group) { group.alpha = showPreview && !corner ? 1 : 0; group.blocksRaycasts = false; }
                    var token = badge.Find("Token");
                    if (token) token.gameObject.SetActive(ready[player]);
                    float x = side == 0 ? .25f : .75f;
                    var region = Router != null ? Router.PlayerRegionMirrorView(player) : null;
                    if (region.HasValue) x = Mathf.Clamp((region.Value.center.x - team * .5f) * 2, .12f, .88f);
                    badge.anchorMin = badge.anchorMax = new Vector2(0, 1);
                    badge.pivot = new Vector2(.5f, .5f);
                    badge.sizeDelta = new Vector2(64, 64);
                    badge.localScale = Vector3.one;
                    badge.anchoredPosition = panel.anchoredPosition + new Vector2(panel.rect.width * x, -panel.rect.height * .6f);
                }
            }
            var seam = page.Find("Center seam") as RectTransform;
            if (seam)
            {
                var left = Find<RectTransform>(NodleihiPage.Camera, "TeamCamera0");
                seam.anchoredPosition = left.anchoredPosition + new Vector2(left.rect.width - 1, 0);
                seam.sizeDelta = new Vector2(2, left.rect.height);
                seam.gameObject.SetActive(recognizing);
            }
            LayoutRacePreviews(aspect);
        }

        private void LayoutRacePreviews(float aspect)
        {
            if (!cameraUiSettings) return;
            var page = (RectTransform)pages[(int)NodleihiPage.Race].transform;
            for (int team = 0; team < 2; team++)
                UI.CameraPreviewLayout.Place(Find<RectTransform>(NodleihiPage.Race, "RaceCamera" + team),
                    page.rect.size, cameraUiSettings, aspect, team, true);
        }

        private void RefreshCameraFeeds()
        {
            foreach (var page in new[] { NodleihiPage.Camera, NodleihiPage.Race })
                foreach (var raw in Feeds(page)) ApplyCameraFeed(raw, page);
        }

        private void UpdateLiveCameraViews()
        {
            if (Current != NodleihiPage.Camera && Current != NodleihiPage.Race) return;
            if (Current == NodleihiPage.Race) LayoutRacePreviews(PreviewAspect);
            foreach (var raw in Feeds(Current)) ApplyCameraFeed(raw, Current);
        }

        /// <summary>Practice{p} cards show one player, TeamCamera{t}/RaceCamera{t} cards show a team pair of the shared preview.</summary>
        private void ApplyCameraFeed(RawImage raw, NodleihiPage page)
        {
            string parent = raw.transform.parent.name;
            int first = page == NodleihiPage.Tutorial ? int.Parse(parent.Substring(parent.Length - 1)) : parent.EndsWith("1") ? 2 : 0;
            int team = first / 2;
            var feed = Stage ? Stage.Feed : null;
            var router = Router;
            Texture source = stageReady && feed != null ? feed.Current : null;
            bool live = source != null && router != null;
            raw.gameObject.SetActive(live); raw.texture = live ? source : null;
            // No stick-figure placeholder while the webcam is not live yet: the card stays an empty dark panel until video arrives.
            foreach (var pose in raw.transform.parent.GetComponentsInChildren<UI.NodleihiPoseGraphic>(true))
                pose.gameObject.SetActive(false);
            if (!dividerCache.TryGetValue(raw, out var divider))
                dividerCache[raw] = divider = raw.transform.parent.GetComponentInChildren<UI.CameraPlayerDivider>(true);
            if (divider)
            {
                // The preparation card animates from a large viewport into the team HUD.
                var rect = divider.rectTransform; var sourceRect = raw.rectTransform;
                rect.anchorMin = sourceRect.anchorMin; rect.anchorMax = sourceRect.anchorMax;
                rect.pivot = sourceRect.pivot; rect.anchoredPosition = sourceRect.anchoredPosition; rect.sizeDelta = sourceRect.sizeDelta;
                float boundary = .5f;
                if (router != null)
                {
                    var area = UI.CameraPreviewLayout.Region(team);
                    var left = router.PlayerRegionMirrorView(first);
                    var right = router.PlayerRegionMirrorView(first + 1);
                    if (left.HasValue && right.HasValue && area.width > 0)
                        boundary = ((left.Value.xMax + right.Value.xMin) * .5f - area.xMin) / area.width;
                }
                divider.SetSplit(boundary);
            }
            if (!live) return;
            // A team card never shows the other team's half: the router pads team regions, so clamp to this team's exact half.
            Rect teamRegion = router.TeamRegionMirrorView(team);
            teamRegion = Rect.MinMaxRect(Mathf.Max(teamRegion.xMin, team * .5f), teamRegion.yMin, Mathf.Min(teamRegion.xMax, team * .5f + .5f), teamRegion.yMax);
            Rect region = teamRegion;
            if (page == NodleihiPage.Tutorial)
            {
                var own = router.PlayerRegionMirrorView(first);
                region = own ?? new Rect(teamRegion.x + (first % 2) * teamRegion.width * .5f, teamRegion.y, teamRegion.width * .5f, teamRegion.height);
            }
            // Preparation and race display the same full-height half of the shared texture.
            // Tutorial keeps its existing per-player crop. Capture and recognition regions are untouched.
            var crop = page == NodleihiPage.Tutorial ? FitToCard(region, raw, source) : UI.CameraPreviewLayout.Region(team);
            raw.uvRect = VisionCameraFeed.ToUv(crop, feed.IsMirrored);
            raw.color = Color.white;
            // The team divider (CameraPlayerDivider) was split over the padded team region above; re-split it over the crop actually shown.
            if (divider && page != NodleihiPage.Tutorial && crop.width > 0)
            {
                var left = router.PlayerRegionMirrorView(first);
                var right = router.PlayerRegionMirrorView(first + 1);
                if (left.HasValue && right.HasValue) divider.SetSplit(Mathf.Clamp01(((left.Value.xMax + right.Value.xMin) * .5f - crop.xMin) / crop.width));
            }
        }

        /// <summary>
        /// Crops the region around its center to the card's on-screen aspect (cover), so the webcam is never stretched.
        /// Used only by the tutorial's fixed per-player cards.
        /// </summary>
        private static Rect FitToCard(Rect region, RawImage raw, Texture source)
        {
            var corners = new Vector3[4];
            raw.rectTransform.GetWorldCorners(corners);
            float width = Vector3.Distance(corners[0], corners[3]), height = Vector3.Distance(corners[0], corners[1]);
            if (width <= 0 || height <= 0 || region.width <= 0 || region.height <= 0 || source.height <= 0) return region;
            float card = width / height, current = region.width * source.width / (region.height * source.height);
            if (current > card)
            {
                float w = region.width * card / current;
                return new Rect(region.center.x - w / 2, region.y, w, region.height);
            }
            float h = region.height * current / card;
            return new Rect(region.x, region.center.y - h / 2, region.width, h);
        }
    }
}
