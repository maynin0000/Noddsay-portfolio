using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Look and timing of the "under attack" banner shown on the struck team's half of the screen.</summary>
    [CreateAssetMenu(menuName = "Noddsay/UI/Race Attack Alert Style")]
    public sealed class RaceAttackAlertStyle : ScriptableObject
    {
        [Header("Copy")]
        public string lightningText = "비상! 번개 공격!";
        public string sirenText = "비상! 세이렌 공격!";
        public string defendedText = "방어 성공!";
        public string failedText = "방어 실패!";
        [Header("Timing (seconds, unscaled)")]
        [Min(.3f)] public float duration = 1.8f;
        [Min(.01f)] public float slamSeconds = .18f;
        [Min(.01f)] public float fadeSeconds = .3f;
        [Min(0)] public float shakeSeconds = .5f;
        [Min(0)] public float shakePixels = 10f;
        [Min(.01f)] public float blinkSeconds = .12f;
        [Min(0)] public float edgeFlashes = 3f;
        [Tooltip("Lightning: after the opening slam the banner stays while the team is struck, with this gentle edge pulse.")]
        [Range(0, 1)] public float heldEdgeAlpha = .35f;
        [Min(0)] public float heldPulsePerSecond = 1.5f;
        [Min(.01f)] public float heldBlinkSeconds = .35f;
        [Min(.3f)] public float resultSeconds = 1.6f;
        [Header("Banner (1280 × 720 reference)")]
        [Range(0, 1)] public float bannerHeight01 = .89f;
        [Min(10)] public float bannerHeight = 78f;
        [Min(0)] public float stripeHeight = 6f;
        [Min(8)] public float fontSize = 44f;
        [Range(1, 3)] public float slamTextScale = 1.6f;
        public Color bannerColor = new Color(.62f, .02f, .1f, .92f);
        public Color stripeColor = new Color(1f, .82f, .1f, 1f);
        public Color textColor = Color.white;
        public Color textBlinkColor = new Color(1f, .9f, .2f, 1f);
        [Header("Defence result")]
        public Color defendedBannerColor = new Color(.04f, .5f, .22f, .94f);
        public Color defendedStripeColor = new Color(1f, .86f, .2f, 1f);
        public Color defendedEdgeColor = new Color(.2f, 1f, .45f, .8f);
        public Color failedBannerColor = new Color(.22f, .22f, .26f, .92f);
        public Color failedStripeColor = new Color(.6f, .6f, .65f, 1f);
        [Header("Screen edge flash")]
        [Min(0)] public float edgeThickness = 120f;
        public Color edgeColor = new Color(1f, .05f, .1f, .85f);
    }
}
