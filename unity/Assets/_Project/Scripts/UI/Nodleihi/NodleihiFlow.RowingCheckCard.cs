using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi
{
    /// <summary>
    /// Centre card of the camera-check rowing check (S15P31A206-284): after the circle check and the split-screen intro,
    /// the tutorial's own rowing board (forward / backward demo, "1 / 3" stroke counter, progress bar) is shown in the middle
    /// of the screen so the players row along while the camera logs the cue. Built once by cloning the tutorial VideoBoard.
    /// </summary>
    public sealed partial class NodleihiFlow
    {
        private const float RowingCardScale = .78f;
        private RectTransform rowingCard;
        private UI.TutorialRowingSequence[] rowingCardSteps;
        private Slider rowingCardProgress;
        private TMP_Text rowingCardStatus, rowingCardLabel;
        private int rowingPreviewStep = -1;
        private float rowingPreviewStartedAt;

        /// <summary>
        /// Development / screen capture only: plays the card with simulated players who row along with the demo, so each step
        /// moves on right after three strokes (forward → backward → forward …). -1 hides it. Holds the countdown while shown.
        /// </summary>
        public void PreviewRowingCheckCard(int step, float seconds = 0)
        {
            rowingPreviewStep = step;
            rowingPreviewStartedAt = Time.unscaledTime - Mathf.Max(0, seconds) - (step == 1 ? RowingPreviewStepSeconds : 0);
            UpdateRowingCheckCard();
        }
        // Preview step: the demo's three strokes plus a short beat on "3 / 3" before the next step.
        private float RowingPreviewStepSeconds => rowingCardSteps != null && rowingCardSteps[0] ? rowingCardSteps[0].Duration + .6f : 6.6f;

        private bool EnsureRowingCard()
        {
            if (rowingCard) return true;
            var board = TryFind<RectTransform>(NodleihiPage.Tutorial, "VideoBoard");
            if (!board || !board.Find("TutorialStep0") || !board.Find("TutorialStep1")) return false;
            var page = (RectTransform)pages[(int)NodleihiPage.Camera].transform;
            var copy = Instantiate(board.gameObject, page, false);
            copy.name = "RowingCheckCard";
            rowingCard = (RectTransform)copy.transform;
            rowingCard.anchorMin = rowingCard.anchorMax = rowingCard.pivot = new Vector2(.5f, .5f);
            rowingCard.anchoredPosition = new Vector2(0, 30);
            rowingCard.localScale = Vector3.one * RowingCardScale;
            // Keep only the two rowing steps, the label, the hint line and the progress bar; the card never takes input.
            foreach (Transform child in rowingCard)
            {
                bool keep = child.name == "Face" || child.name == "TutorialStep0" || child.name == "TutorialStep1"
                    || child.name == "DemoLabel" || child.name == "TutorialHint" || child.name == "Progress";
                if (!keep) Destroy(child.gameObject);
            }
            // Drop the video and pose fallbacks: only the balloon animation plays here, and the camera page's own pose lookups stay unaffected.
            foreach (var video in copy.GetComponentsInChildren<UnityEngine.Video.VideoPlayer>(true)) Destroy(video.gameObject);
            foreach (var pose in copy.GetComponentsInChildren<UI.NodleihiPoseGraphic>(true)) Destroy(pose.gameObject);
            var group = copy.AddComponent<CanvasGroup>(); group.blocksRaycasts = true; group.interactable = true;
            foreach (var graphic in copy.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false; // only the skip button takes input
            // Skip button (same look as the tutorial's skip), top-right of the card; Space does the same (UpdateRowingCheck).
            var tutorialSkip = TryFind<Button>(NodleihiPage.Tutorial, "Skip");
            if (tutorialSkip)
            {
                var skip = Instantiate(tutorialSkip.gameObject, rowingCard, false).GetComponent<Button>();
                skip.name = "RowingSkip";
                skip.onClick = new Button.ButtonClickedEvent();
                skip.onClick.AddListener(SkipRowingCheck);
                foreach (var graphic in skip.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                // One clear hit area over the whole button.
                if (!skip.TryGetComponent<Graphic>(out var hit)) { hit = skip.gameObject.AddComponent<Image>(); hit.color = Color.clear; }
                hit.raycastTarget = true;
                var rect = (RectTransform)skip.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
                rect.anchoredPosition = new Vector2(-26, -20);
                rect.sizeDelta = new Vector2(190, 52);
                var label = skip.GetComponentInChildren<TMP_Text>(true);
                if (label) label.text = "스킵 (Space)";
            }
            rowingCardSteps = new[]
            {
                rowingCard.Find("TutorialStep0").GetComponent<UI.TutorialRowingSequence>(),
                rowingCard.Find("TutorialStep1").GetComponent<UI.TutorialRowingSequence>(),
            };
            rowingCardProgress = rowingCard.Find("Progress").GetComponent<Slider>();
            rowingCardProgress.interactable = false;
            rowingCardLabel = rowingCard.Find("DemoLabel").GetComponent<TMP_Text>();
            rowingCardStatus = rowingCard.Find("TutorialHint").GetComponent<TMP_Text>();
            copy.SetActive(false);
            return true;
        }

        /// <summary>Every camera-check frame: show the card for the running check (or the development preview), hide it otherwise.</summary>
        private void UpdateRowingCheckCard()
        {
            bool running = RowingCheckRunning && rowingCheckSource;
            int step = running ? rowingCheckStep : rowingPreviewStep;
            if (step < 0 || step > 1 || Current != NodleihiPage.Camera || !CameraDocked)
            {
                if (rowingCard) rowingCard.gameObject.SetActive(false);
                return;
            }
            if (!EnsureRowingCard()) return;
            float seconds;
            System.Func<int, int> count; System.Func<int, bool> done, seen;
            if (running)
            {
                var source = rowingCheckSource; var router = Router;
                seconds = source.RowingCueSeconds;
                count = source.RowingCueCount; done = source.RowingCueDone;
                seen = slot => router == null || router.IsRecognized(router.Player(slot - 1));
            }
            else
            {
                // Simulated players row along with the demo: one stroke counted per demo stroke.
                float stepSeconds = RowingPreviewStepSeconds;
                float elapsed = Mathf.Repeat(Time.unscaledTime - rowingPreviewStartedAt, stepSeconds * 2);
                step = elapsed < stepSeconds ? 0 : 1;
                seconds = elapsed - step * stepSeconds;
                float strokeSeconds = rowingCardSteps[step].Duration / RowingStrokes;
                int simulated = Mathf.Min(RowingStrokes, Mathf.FloorToInt(seconds / Mathf.Max(.01f, strokeSeconds)));
                count = _ => simulated; done = _ => simulated >= RowingStrokes; seen = _ => true;
            }
            rowingCard.gameObject.SetActive(true);
            rowingCard.SetAsLastSibling();
            for (int s = 0; s < rowingCardSteps.Length; s++) rowingCardSteps[s].gameObject.SetActive(s == step);
            rowingCardSteps[step].Sample(seconds); // exactly three demo strokes, then the rest pose
            rowingCardLabel.text = (step == 1 ? "뒤로" : "앞으로") + " " + RowingStrokes + "번 따라 저어 보세요 · " + (step + 1) + " / 2";
            // Progress = strokes rowed by the players the camera sees (not time): full when every visible player has three.
            int rowed = 0, needed = 0;
            for (int slot = 1; slot <= 4; slot++)
            {
                if (!seen(slot) && !done(slot)) continue;
                needed += RowingStrokes; rowed += done(slot) ? RowingStrokes : Mathf.Clamp(count(slot), 0, RowingStrokes);
            }
            rowingCardProgress.SetValueWithoutNotify(needed > 0 ? rowed / (float)needed : 0);
            rowingCardStatus.text = RowingSeatLine(count, done, seen);
        }
    }
}
