using TMPro;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Presentation only. The flow owns countdown timing and authorizes the start.</summary>
    public sealed class RaceStartSignalView : MonoBehaviour
    {
        public RaceStartSignalStyle style;
        public RectTransform housing;
        public CanvasGroup housingGroup, startGroup;
        public RaceStartSignalGraphic signal;
        public TMP_Text startLabel;
        private enum Phase { Hidden, Countdown, Start }
        private Phase phase;
        private float elapsed, beatElapsed;

        public int Remaining { get; private set; }
        public bool IsVisible => phase != Phase.Hidden;
        public bool IsShowingStart => phase == Phase.Start && startGroup && startGroup.alpha > 0;

        private void Awake()
        {
            ApplyStyle();
            Hide();
        }

        public void ApplyStyle()
        {
            if (!style) return;
            housing.sizeDelta = style.housingSize;
            signal.style = style;
            startLabel.text = style.startText;
            startLabel.fontSize = style.startFontSize;
            startLabel.color = Color.white;
            startLabel.enableVertexGradient = true;
            startLabel.colorGradient = new VertexGradient(style.startColor, style.startColor, style.startBottomColor, style.startBottomColor);
            ResetTransforms();
        }

        public void ShowStep(int remaining)
        {
            if (!style || !signal || !housingGroup || !startGroup) return;
            if (phase != Phase.Countdown)
            {
                elapsed = 0;
                ResetTransforms();
                transform.SetAsLastSibling();
            }
            phase = Phase.Countdown;
            Remaining = Mathf.Clamp(remaining, 1, 3);
            beatElapsed = 0;
            housing.gameObject.SetActive(true);
            startLabel.gameObject.SetActive(false);
            startGroup.alpha = 0;
            Render();
        }

        public void ShowStart()
        {
            if (!style || !signal || !housingGroup || !startGroup) return;
            phase = Phase.Start;
            Remaining = 0;
            elapsed = beatElapsed = 0;
            ResetTransforms();
            housing.gameObject.SetActive(true);
            startLabel.gameObject.SetActive(true);
            // Apply after the initially inactive TMP object has initialized its material.
            // Own material instance keeps the outline independent of the shared title font.
            startLabel.outlineColor = style.outlineColor;
            startLabel.outlineWidth = style.outlineWidth;
            startLabel.fontMaterial.EnableKeyword("OUTLINE_ON");
            startLabel.extraPadding = true;
            startLabel.UpdateMeshPadding();
            transform.SetAsLastSibling();
            Render();
        }

        public void Hide()
        {
            phase = Phase.Hidden;
            Remaining = 0;
            elapsed = beatElapsed = 0;
            if (housingGroup) housingGroup.alpha = 0;
            if (startGroup) startGroup.alpha = 0;
            if (housing) housing.gameObject.SetActive(false);
            if (startLabel) startLabel.gameObject.SetActive(false);
            if (signal) signal.Present(0, 0);
        }

        private void ResetTransforms()
        {
            housing.anchoredPosition = style.position;
            housing.localScale = Vector3.one;
            startLabel.rectTransform.anchoredPosition = style.position;
            startLabel.rectTransform.localScale = Vector3.one;
        }

        private void Update()
        {
            if (phase == Phase.Hidden || !style) return;
            elapsed += Time.unscaledDeltaTime;
            beatElapsed += Time.unscaledDeltaTime;
            Render();
        }

        private void Render()
        {
            if (phase == Phase.Countdown)
            {
                float enter = Ease(elapsed / Mathf.Max(.001f, style.enterSeconds));
                housingGroup.alpha = enter;
                housing.anchoredPosition = style.position + Vector2.up * (1 - enter) * style.exitRise;
                housing.localScale = Vector3.one * Mathf.Lerp(.94f, 1, enter);
                signal.Present(4 - Remaining, Mathf.Max(Mathf.Exp(-beatElapsed * 5),
                    .12f * (1 + Mathf.Sin(elapsed * style.pulseCyclesPerSecond * Mathf.PI * 2))));
                return;
            }
            float exit = Ease(elapsed / Mathf.Max(.001f, style.exitSeconds));
            housingGroup.alpha = 1 - exit;
            housing.anchoredPosition = style.position + Vector2.up * exit * style.exitRise;
            signal.Present(3, 0);
            if (exit >= 1) housing.gameObject.SetActive(false);

            float startTime = elapsed - style.exitSeconds;
            if (startTime < 0) { startGroup.alpha = 0; return; }
            float pop = Mathf.Clamp01(startTime / Mathf.Max(.001f, style.startPopSeconds));
            float settled = 1 + 2.70158f * Mathf.Pow(pop - 1, 3) + 1.70158f * Mathf.Pow(pop - 1, 2);
            startLabel.rectTransform.localScale = Vector3.one * Mathf.LerpUnclamped(.65f, 1, settled);
            float fade = Mathf.Clamp01((startTime - style.startPopSeconds - style.startHoldSeconds) / Mathf.Max(.001f, style.startFadeSeconds));
            startGroup.alpha = Mathf.Clamp01(pop * 3) * (1 - fade);
            if (fade >= 1) Hide();
        }

        private static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
        private void OnDisable() => Hide();
    }
}
