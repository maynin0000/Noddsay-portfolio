using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    [CreateAssetMenu(menuName = "noddsay/UI/Frontend Settings Layout")]
    public sealed class FrontendSettingsLayoutSettings : ScriptableObject
    {
        public float panelWidth = 620;
        public int paddingLeft = 40, paddingRight = 40, paddingTop = 24, paddingBottom = 28;
        public float sectionSpacing = 16;
        public float titleHeight = 52;
        public float subtitleHeight = 28;
        public float headingSpacing = 6;
        public float rowHeight = 58;
        public float cameraHeadingHeight = 32;
        public float cameraHintHeight = 28;
        public float cameraSpacing = 10;
        public float buttonGap = 12;
        public float textInset = 8;
        public float soundButtonWidth = 120;
        public float volumeLabelWidth = 150;
        public float volumeValueWidth = 72;
        public float cameraArrowWidth = 54;
        public float gameButtonWidth = 176;
        public float tutorialButtonWidth = 240;
        public float closeSize = 50;
        public Vector2 closeInset = new Vector2(20, 20);
        [Header("Launcher")]
        public Vector2 menuInset = new Vector2(18, 20);
        public float raceProgressGap = 12;
    }
}
