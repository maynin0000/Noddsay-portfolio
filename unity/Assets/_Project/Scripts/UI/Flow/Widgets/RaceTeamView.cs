using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow
{
    /// <summary>07 게임 플레이 화면의 한쪽 절반(한 팀). 배·순위·아이템·부스터·SOS·카메라.</summary>
    public sealed class RaceTeamView : MonoBehaviour
    {
        public TMP_Text rankLabel;
        [Tooltip("2D 모드에서만 보이는 가짜 배경(물·강둑·배). 실제 맵 위에서는 꺼요.")]
        public GameObject scenery;
        public Graphic background;
        public RectTransform boat;
        public Image[] rowers = new Image[2];
        public RectTransform[] oars = new RectTransform[2];
        public RectTransform[] waterStripes;
        public Button[] itemSlots = new Button[3];
        public TMP_Text[] itemLabels = new TMP_Text[3];
        public BoosterGaugeView gauge;
        public Button sosButton;
        public WebcamView cam;
        public TMP_Text callout;
        public float stripeSpan = 520f;

        private float calloutUntil;
        private float boatBaseY = float.NaN;
        private readonly float[] oarKick = new float[2];

        public void ShowCallout(string text, float seconds = 1.1f)
        {
            callout.text = text;
            callout.gameObject.SetActive(true);
            calloutUntil = Time.time + seconds;
        }

        public void KickOar(int side) { if (side >= 0 && side < oarKick.Length) oarKick[side] = 1f; }

        public void SetItem(int slot, string item)
        {
            itemLabels[slot].text = string.IsNullOrEmpty(item) ? "아이템" : item;
            itemLabels[slot].alpha = string.IsNullOrEmpty(item) ? .45f : 1f;
            itemSlots[slot].interactable = !string.IsNullOrEmpty(item);
        }

        /// <summary>속도(0~1 정도)에 맞춰 물결이 흘러가고 배가 살짝 흔들려요.</summary>
        public void SetScenery(bool visible)
        {
            if (scenery) scenery.SetActive(visible);
            if (background) background.enabled = visible;
        }

        public void Animate(float speed01, float dt)
        {
            if (callout.gameObject.activeSelf && Time.time > calloutUntil) callout.gameObject.SetActive(false);
            if (scenery && !scenery.activeSelf) return;
            if (float.IsNaN(boatBaseY)) boatBaseY = boat.anchoredPosition.y;
            float t = Time.time;
            boat.anchoredPosition = new Vector2(boat.anchoredPosition.x, boatBaseY + Mathf.Sin(t * 2.2f) * 3f);
            boat.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.7f) * 1.5f);
            if (waterStripes != null)
                foreach (var stripe in waterStripes)
                {
                    var p = stripe.anchoredPosition;
                    p.y -= (60f + speed01 * 900f) * dt;
                    if (p.y < -stripeSpan * .5f) p.y += stripeSpan;
                    stripe.anchoredPosition = p;
                }
            for (int i = 0; i < oars.Length; i++)
            {
                if (!oars[i]) continue;
                oarKick[i] = Mathf.MoveTowards(oarKick[i], 0f, dt * 3.5f);
                float sign = i == 0 ? 1f : -1f;
                oars[i].localRotation = Quaternion.Euler(0f, 0f, sign * (20f - oarKick[i] * 45f));
            }
        }
    }
}
