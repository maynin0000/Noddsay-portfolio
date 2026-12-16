using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Five seconds of celebration and memories, then the map's hall of fame. Albums stay alive across both views.</summary>
    public sealed class ResultRevealDirector : MonoBehaviour
    {
        [Serializable]
        public struct Group
        {
            public string name;
            public CanvasGroup[] parts;
        }

        public CanvasGroup podium;
        public CanvasGroup riverbank, celebrationLight;
        [Range(0, 1)] public float riverbankOpacity = .48f;
        public Group[] groups = new Group[0];
        public CanvasGroup[] memoryParts = new CanvasGroup[0];
        public TMP_Text countdown;
        public GameObject countdownRoot;
        public Button memoriesButton, rankingButton;
        public RectTransform[] rankingMotion = new RectTransform[0];
        public float podiumSeconds = 5, fadeSeconds = .45f, stagger = .08f;
        private float startedAt = -1;
        private int beginFrame;
        private bool awaitingFirstFrame;
        private bool heldMemories, podiumHiddenRaised;
        private Vector2[] origins;
        public event Action PodiumHidden;
        public bool Running => startedAt >= 0;
        public bool RankingVisible { get; private set; }
        public float Elapsed => Running ? (awaitingFirstFrame ? 0 : Time.unscaledTime - startedAt) : float.PositiveInfinity;
        public int RemainingSeconds => Running ? Mathf.Clamp(Mathf.CeilToInt(podiumSeconds - Elapsed), 1, Mathf.CeilToInt(podiumSeconds)) : 0;
        private float Duration => podiumSeconds + Mathf.Max(0, groups.Length - 1) * stagger + fadeSeconds;

        private void Awake()
        {
            if (memoriesButton) memoriesButton.onClick.AddListener(ShowMemories);
            if (rankingButton) rankingButton.onClick.AddListener(Skip);
            CacheOrigins();
        }

        private void CacheOrigins()
        {
            if (origins != null && origins.Length == rankingMotion.Length) return;
            origins = new Vector2[rankingMotion.Length];
            for (int i = 0; i < rankingMotion.Length; i++) if (rankingMotion[i]) origins[i] = rankingMotion[i].anchoredPosition;
        }

        public void Begin()
        {
            CacheOrigins(); startedAt = Time.unscaledTime;
            beginFrame = Time.frameCount; awaitingFirstFrame = true;
            heldMemories = podiumHiddenRaised = RankingVisible = false;
            var stage = GetComponent<NodleihiVictoryStage>();
            if (stage) stage.Rendering = true;
            if (countdownRoot) countdownRoot.SetActive(true);
            if (rankingButton) rankingButton.gameObject.SetActive(false);
            Apply(0);
        }

        /// <summary>Return without repopulating either album or starting another automatic countdown.</summary>
        public void ShowMemories()
        {
            heldMemories = true; startedAt = -1; RankingVisible = podiumHiddenRaised = false;
            awaitingFirstFrame = false;
            var stage = GetComponent<NodleihiVictoryStage>();
            if (stage) stage.Rendering = true;
            Apply(0);
            if (countdownRoot) countdownRoot.SetActive(false);
            if (rankingButton) rankingButton.gameObject.SetActive(true);
        }

        public void Skip()
        {
            heldMemories = false;
            awaitingFirstFrame = false;
            if (rankingButton) rankingButton.gameObject.SetActive(false);
            startedAt = Time.unscaledTime - podiumSeconds;
            Apply(podiumSeconds);
        }

        public void Finish()
        {
            heldMemories = awaitingFirstFrame = false; CacheOrigins(); Apply(float.PositiveInfinity); startedAt = -1;
        }

        private void Update()
        {
            if (!Running || heldMemories) return;
            // Let the first result frame render before its five seconds start; cold shader/model work must not consume "5".
            if (awaitingFirstFrame)
            {
                if (Time.frameCount <= beginFrame) return;
                awaitingFirstFrame = false; startedAt = Time.unscaledTime;
            }
            float time = Elapsed; Apply(time);
            if (time >= Duration) startedAt = -1;
        }

        private void Apply(float time)
        {
            float memoryAlpha = 1 - Mathf.Clamp01((time - podiumSeconds) / fadeSeconds);
            if (riverbank) riverbank.alpha = riverbankOpacity * (1 - memoryAlpha);
            if (celebrationLight) celebrationLight.alpha = memoryAlpha;
            foreach (var part in memoryParts) Set(part, memoryAlpha);
            Set(podium, memoryAlpha);
            if (podium) podium.blocksRaycasts = false;
            if (countdown) countdown.text = Mathf.Clamp(Mathf.CeilToInt(podiumSeconds - time), 1, Mathf.CeilToInt(podiumSeconds)).ToString();
            RankingVisible = time >= Duration;
            if (memoryAlpha <= 0 && !podiumHiddenRaised) { podiumHiddenRaised = true; PodiumHidden?.Invoke(); }
            for (int i = 0; i < groups.Length; i++)
            {
                float alpha = Mathf.Clamp01((time - podiumSeconds - i * stagger) / fadeSeconds);
                alpha = alpha * alpha * (3 - 2 * alpha);
                if (groups[i].parts != null) foreach (var part in groups[i].parts) Set(part, alpha);
            }
            CacheOrigins();
            float slide = 1 - Mathf.Clamp01((time - podiumSeconds) / (fadeSeconds + stagger));
            slide = slide * slide * (3 - 2 * slide);
            for (int i = 0; i < rankingMotion.Length; i++)
                if (rankingMotion[i]) rankingMotion[i].anchoredPosition = origins[i] + new Vector2(i % 2 == 0 ? -28 : 28, -12) * slide;
        }

        private static void Set(CanvasGroup group, float alpha)
        {
            if (!group) return;
            group.alpha = alpha; group.interactable = group.blocksRaycasts = alpha >= .999f;
        }

        private void OnDisable() { startedAt = -1; heldMemories = awaitingFirstFrame = false; }
    }
}
