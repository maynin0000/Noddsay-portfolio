using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow
{
    /// <summary>
    /// 07 부스터 콤보 게이지(10단계). 박자가 맞을 때마다 한 칸, 어긋나면 한 칸 줄어요.
    /// 10칸이 다 차면 무지개빛으로 빛나요.
    /// </summary>
    public sealed class BoosterGaugeView : MonoBehaviour
    {
        public Image[] segments;
        public TMP_Text valueLabel;
        public TMP_Text caption;
        public Image glow;
        public GameObject speedLines;
        public Color emptyColor = new Color(.89f, .89f, .91f, .9f);
        public Color fillColor = new Color(.25f, .25f, .27f, 1f);

        private static readonly Color[] Rainbow =
        {
            new Color(.94f, .27f, .27f), new Color(.98f, .45f, .09f), new Color(.98f, .8f, .08f), new Color(.52f, .8f, .09f),
            new Color(.13f, .77f, .37f), new Color(.08f, .72f, .65f), new Color(.02f, .71f, .83f), new Color(.23f, .51f, .96f),
            new Color(.39f, .4f, .95f), new Color(.66f, .33f, .97f)
        };

        private bool max;

        public void Set(int value, bool boosting)
        {
            max = boosting;
            for (int i = 0; i < segments.Length; i++)
                segments[i].color = boosting ? Rainbow[i % Rainbow.Length] : (i < value ? fillColor : emptyColor);
            valueLabel.text = boosting ? "MAX" : value.ToString();
            if (caption) caption.text = boosting ? "부스터 MAX · 휘리릭!" : "부스터 콤보 " + value + "/" + segments.Length;
            if (glow) glow.gameObject.SetActive(boosting);
            if (speedLines) speedLines.SetActive(boosting);
        }

        private void Update()
        {
            if (!max || !glow) return;
            float t = Time.unscaledTime;
            glow.color = Color.HSVToRGB(Mathf.Repeat(t * .6f, 1f), .6f, 1f) * new Color(1f, 1f, 1f, .55f + Mathf.Sin(t * 10f) * .2f);
            for (int i = 0; i < segments.Length; i++)
                segments[i].color = Rainbow[(i + Mathf.FloorToInt(t * 12f)) % Rainbow.Length];
        }
    }
}
