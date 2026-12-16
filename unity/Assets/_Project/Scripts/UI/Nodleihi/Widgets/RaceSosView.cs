using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Displays the boat's authoritative cooldown; never owns a timer or performs an escape.</summary>
    public sealed class RaceSosView : MonoBehaviour
    {
        public RaceActionStyle style;
        public SosCooldownGraphic graphic;
        public Button button;
        public TMP_Text label, hint;
        private int lastSeconds = -1;
        private bool lastAvailable;

        public void Present(float remaining, float duration, bool available)
        {
            if (!style || !graphic || !button || !label || !hint) return;
            int seconds = Mathf.CeilToInt(Mathf.Max(0, remaining));
            bool cooling = seconds > 0;
            button.interactable = available && !cooling;
            graphic.Present(remaining, duration, button.interactable);
            if (seconds == lastSeconds && available == lastAvailable) return;
            lastSeconds = seconds; lastAvailable = available;
            label.text = cooling ? string.Format(style.sosSecondsFormat, seconds) : style.sosLabel;
            label.color = available || cooling ? style.cream : style.sosDisabled;
            label.fontSize = cooling ? 16 : 21;
            label.rectTransform.anchoredPosition = new Vector2(0, cooling ? -20 : 1);
            hint.text = style.sosCooldownCaption;
            hint.fontSize = 12;
            hint.color = style.cream;
            hint.gameObject.SetActive(cooling);
        }
    }
}
