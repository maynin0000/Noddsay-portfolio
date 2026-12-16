using System;
using System.Collections;
using Noddsay.Motion;
using Noddsay.Nodleihi.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi
{
    public sealed partial class NodleihiFlow
    {
        public RacePhotoSettings photoSettings;
        private readonly int[] photoCheckpoints = new int[VisionInputRouter.TeamCount];
        private int photosInFlight, photoGeneration, photoNoticeVersion;

        private void UpdateRacePhotoCheckpoints()
        {
            if (!photoSettings || photoSettings.checkpoints == null) return;
            for (int team = 0; team < photoCheckpoints.Length; team++)
            {
                int next = photoCheckpoints[team];
                if (next >= photoSettings.checkpoints.Length || !Stage.Boat(team)) continue;
                var point = photoSettings.checkpoints[next];
                if (point == null || Stage.Boat(team).Progress < point.progress) continue;
                photoCheckpoints[team]++;
                QueueTeamPhoto(team, point.title);
            }
        }
        /// <summary>Manual/event entry point; each team is photographed from the shared player preview.</summary>
        public void CaptureRacePhoto(string zone)
        {
            for (int team = 0; team < VisionInputRouter.TeamCount; team++) QueueTeamPhoto(team, zone);
        }
        private void QueueTeamPhoto(int team, string zone)
        {
            int capacity = photoSettings && photoSettings.checkpoints != null
                ? photoSettings.checkpoints.Length * VisionInputRouter.TeamCount : 0;
            if (!RaceRunning || !river.IsLoaded || !photoSettings || photos.Count + photosInFlight >= capacity) return;
            photosInFlight++;
            StartCoroutine(CapturePlayerPhoto(team, zone, pageVersion, photoGeneration));
        }
        private IEnumerator CapturePlayerPhoto(int team, string zone, int version, int generation)
        {
            Texture2D shot = null;
            try
            {
                // Wait for the module's next frame, but never create a webcam or fall back to the scene camera.
                yield return null;
                double until = Time.realtimeSinceStartupAsDouble + photoSettings.previewWaitSeconds;
                while (this && pageVersion == version && Current == NodleihiPage.Race && Stage
                    && (!Stage.Feed || !Stage.Feed.Current) && Time.realtimeSinceStartupAsDouble < until)
                    yield return null;
                if (!this || pageVersion != version || generation != photoGeneration || !Stage || Current != NodleihiPage.Race) yield break;
                var feed = Stage.Feed;
                if (feed && feed.Current && Router)
                {
                    Rect region = Router.TeamRegionMirrorView(team);
                    region = Rect.MinMaxRect(Mathf.Max(region.xMin, team * .5f),
                        photoSettings.includeFullHeight ? 0 : region.yMin,
                        Mathf.Min(region.xMax, (team + 1) * .5f),
                        photoSettings.includeFullHeight ? 1 : region.yMax);
                    try { shot = PlayerPhotoCapture.Capture(feed.Current, region, feed.IsMirrored, photoSettings.maximumDimension); }
                    catch (Exception error) { Debug.LogWarning("Player photo capture failed: " + error.Message); }
                }
                if (shot) { photos.Add(shot); photoTeams.Add(team); }
            }
            finally { if (generation == photoGeneration) photosInFlight = Mathf.Max(0, photosInFlight - 1); }
            if (version != pageVersion) yield break;
            int notice = ++photoNoticeVersion;
            Set(NodleihiPage.Race, "PhotoNotice/Text", shot ? photoSettings.capturedNotice : photoSettings.unavailableNotice);
            Find<RectTransform>(NodleihiPage.Race, "PhotoNotice").gameObject.SetActive(true);
            yield return new WaitForSecondsRealtime(photoSettings.noticeSeconds);
            if (this && version == pageVersion && notice == photoNoticeVersion)
                Find<RectTransform>(NodleihiPage.Race, "PhotoNotice").gameObject.SetActive(false);
        }
        private void ClearPhotos()
        {
            ClearTeamMemories();if(smileShutter)smileShutter.Clear();
            photoGeneration++; photosInFlight = 0; photoNoticeVersion++;
            Array.Clear(photoCheckpoints, 0, photoCheckpoints.Length);
            foreach (var shot in photos) if (shot) Destroy(shot);
            photos.Clear(); photoTeams.Clear();
        }
    }
}
