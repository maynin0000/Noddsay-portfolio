using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    [CreateAssetMenu(menuName = "noddsay/UI/Race Action Style")]
    public sealed class RaceActionStyle : ScriptableObject
    {
        [Header("HUD sprite accents")]
        public Sprite comboCaptionSprite;
        public Sprite sosWarningSprite;
        [Header("Booster labels")]
        public string comboCaption = "부스터 콤보";
        public string maxCaption = "부스터 MAX";
        public string maxValue = "MAX";
        public string syncValue = "SYNC";
        public string countFormat = "{0}<size=55%>/{1}</size>";
        public Color ink = new Color(.035f, .12f, .22f);
        public Color cream = new Color(1f, .96f, .84f);
        public Color gold = new Color(1f, .69f, .18f);
        public Color empty = new Color(.15f, .27f, .36f);
        public Color charged = new Color(.04f, .85f, 1f);
        public Gradient maxSpectrum = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(Color.cyan, 0), new GradientColorKey(new Color(.45f,.25f,1), .2f),
                new GradientColorKey(Color.magenta,.4f), new GradientColorKey(new Color(1,.3f,.1f),.6f),
                new GradientColorKey(Color.yellow,.8f), new GradientColorKey(Color.green,1) },
            alphaKeys = new[] { new GradientAlphaKey(1,0), new GradientAlphaKey(1,1) }
        };
        [Range(.1f,.5f)] public float ringWidth = .24f;
        [Range(0,10)] public float segmentGapDegrees = 3f;
        [Min(0)] public float maxShimmerSpeed = .18f;
        [Header("MAX aura (behind the gauge)")]
        public bool maxGlowEnabled = true;
        [Range(0, 1)] public float maxGlowOpacity = .48f;
        [Min(0)] public float maxGlowSpread = 32f;
        [Min(0)] public float maxGlowCyclesPerSecond = .65f;
        [Min(.01f)] public float maxGlowFadeSeconds = .35f;
        [Header("SOS")]
        public string sosLabel = "SOS";
        public string sosCooldownCaption = "재사용";
        public string sosRecoveryNoticeFormat = "복귀 중 · {0}초 후 노 젓기 재개";
        public Color sosRed = new Color(.9f,.055f,.08f);
        public Color sosPressed = new Color(.7f,.03f,.05f);
        public Color sosHighlight = new Color(1f,.16f,.12f);
        public Color sosDisabled = new Color(.56f,.32f,.32f);
        public string sosSecondsFormat = "{0}<size=55%>초</size>";
        public Color sosCooldownFace = new Color(.21f, .12f, .14f);
        public Color sosCooldownShade = new Color(.02f, .04f, .08f, .65f);
        public Color sosRecoveryColor = new Color(1f, .48f, .12f);
        [Min(.01f)] public float sosReadyFlashSeconds = .7f;
        [Header("SOS warning beacon")]
        public Color sosBeaconBase = new Color(.11f, .16f, .21f);
        public Color sosBeaconLight = new Color(1f, .86f, .5f);
        [Range(0, 1)] public float sosReadyGlowOpacity = .65f;
        [Min(0)] public float sosBeaconCyclesPerSecond = .55f;
        [Min(0)] public float sosRimCyclesPerSecond = .18f;
        [Header("Camera separator (canvas units)")]
        public Color dividerColor = new Color(.9f, .98f, 1f, .9f);
        public Color dividerShadow = new Color(.02f,.08f,.14f,.85f);
        [Min(1)] public float dividerWidth = 2f;
        [Min(1)] public float dashLength = 7f;
        [Min(1)] public float dashGap = 5f;
    }
}
