using System;
using TMPro;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>
    /// Result page data: finish timing, background and the authoring layout plus pack artwork that
    /// <c>ResultScreenPalette</c> applies in the editor. Boxes are 1280×720 canvas units with a top-left
    /// origin, as on the other page settings. Boxes inside a panel are relative to that panel's padded
    /// content area, so text keeps the panel margin whatever the panel size. Tune the asset, not the code.
    /// </summary>
    /// <remarks>
    /// Layout (2026-11-20): a quiet riverbank behind the winner heading, both race records, the winning/crying
    /// cast and two memories albums. After the 5–1 countdown, a large ranking and the existing top-three podium
    /// take their place. Returning to memories keeps the selected media and holds the countdown.
    /// </remarks>
    [CreateAssetMenu(menuName = "Noddsay/UI/Result Presentation Settings")]
    public sealed class ResultPresentationSettings : ScriptableObject
    {
        /// <summary>A text element's box and type size.</summary>
        [Serializable]
        public struct TextBox
        {
            public Rect rect;
            public float fontSize;
            public TextBox(float x, float y, float width, float height, float size)
            {
                rect = new Rect(x, y, width, height);
                fontSize = size;
            }
        }

        [Min(0), Tooltip("Keep the completed race visible for a brief happy finish before opening results.")]
        public float finishCelebrationSeconds = 2.2f;
        public Sprite riverbankBackground;
        public Sprite celebrationBackground;
        public Material celebrationBackgroundMaterial;
        [Range(0, 1)] public float backgroundOpacity = .82f;
        public Color backgroundBase = new Color(.94f, .97f, 1, 1);
        [Header("Warm champagne glass and white polaroids")]
        public Color glassTop = new Color(.60f, .60f, .47f, .90f);
        public Color glassBottom = new Color(.83f, .76f, .58f, .82f);
        public Color glassFrame = new Color(1, .98f, .82f, .52f);
        public Color glassInk = Color.white;
        public Color glassMutedInk = new Color(1, .96f, .86f, 1);
        public Color recordLane = new Color(1, .84f, .46f, .86f);
        public Color tapeColor = new Color(.64f, .71f, .48f, .70f);
        public Color paperColor = new Color32(252, 252, 249, 255);

        [Header("Pack artwork (empty slots are filled from the Hyper Casual UI pack by the installer)")]
        public Sprite boardSprite, cardSprite, crownIcon, retryIcon, homeIcon;
        public TMP_FontAsset headingFont;
        public Material headingMaterial;
        [Tooltip("Light pack palette for disabled album controls, shared with the character page's muted actions.")]
        public Material disabledControlMaterial;
        public Color disabledControlForeground = new Color32(125, 137, 146, 255);

        [Header("Teams")]
        [Tooltip("Team 1 · Team 2, as the camera frames of the race: record chips and album names.")]
        public Color[] teamColors = { new Color32(46, 128, 222, 255), new Color32(226, 76, 74, 255) };
        [Tooltip("Light team tints laid over the album cards (team 1 · team 2).")]
        public Color[] albumTints = { new Color32(196, 222, 255, 255), new Color32(255, 222, 216, 255) };
        [Tooltip("Colour for anything outside the two teams.")]
        public Color noWinnerColor = new Color32(16, 44, 72, 255);

        [Header("Reveal (celebration and memories → ranking)")]
        [Min(1), Tooltip("Unscaled seconds before the automatic ranking reveal. Album clicks do not skip the countdown.")]
        public float podiumSeconds = 5f;
        [Min(.05f)] public float revealFadeSeconds = .35f;
        [Min(0), Tooltip("Delay between the board's groups: records → hall of fame → albums → actions.")]
        public float revealStagger = .15f;

        [Header("Header (outlined winner heading, no backdrop)")]
        public TextBox overline = new TextBox(40, 2, 270, 16, 12);
        public Color overlineColor = new Color32(228, 255, 237, 255);
        public float overlineSpacing = 3;
        public Color overlineShadow = new Color(.03f, .17f, .22f, .42f);
        public Vector2 overlineShadowOffset = new Vector2(1, -2);
        [Tooltip("Area of the crown and heading, page space.")]
        public Rect headerRect = new Rect(26, 14, 768, 80);
        [Tooltip("Page space. NodleihiFlow writes '{team} 우승!' here.")]
        public TextBox heading = new TextBox(96, 16, 640, 76, 54);
        [Tooltip("Relative to the header area; holds the crown.")]
        public Rect winnerRect = new Rect(0, 0, 768, 80);
        public Rect crownRect = new Rect(0, 8, 70, 62);

        [Header("Records (this race, two chips under the heading)")]
        public Color inkColor = new Color32(16, 44, 72, 255);
        [Tooltip("Page space. Each chip is a team-coloured lane with its row text.")]
        public Rect ranksRect = new Rect(26, 98, 768, 46);
        [Tooltip("Relative to the records box; the second chip is offset by the step.")]
        public TextBox rankRow = new TextBox(14, 0, 352, 46, 22);
        public Vector2 rankRowStep = new Vector2(390, 0);
        public float rankChipWidth = 378, rankChipRadius = 12;
        [Range(0, 1)] public float winnerLaneAlpha = .34f, runnerUpLaneAlpha = .22f;
        [Tooltip("Page space. Chemistry line, then the save status on a second line.")]
        public TextBox chemistry = new TextBox(30, 148, 760, 44, 15);
        public Color chemistryColor = Color.white;

        [Header("Team albums (right, under Our Memories)")]
        public Vector2 albumOrigin = new Vector2(26, 198);
        public float albumStride = 391;
        public Vector2 albumSize = new Vector2(377, 500);
        [Tooltip("Margin kept between the card edge and its photo well, labels and controls. The boxes below are relative to the padded area.")]
        public float albumPadding = 14;
        public float photoWellHeight = 352;
        public Color photoWellTint = new Color32(217, 231, 230, 255);
        [Tooltip("Relative to the photo well.")]
        public TextBox emptyNotice = new TextBox(20, 120, 309, 110, 22);
        public Color emptyNoticeColor = new Color32(49, 77, 89, 255);
        public TextBox teamLabel = new TextBox(4, 360, 210, 34, 26);
        public TextBox pageLabel = new TextBox(224, 364, 125, 28, 18);
        public Rect previousRect = new Rect(0, 412, 56, 56);
        public Rect saveRect = new Rect(66, 412, 217, 56);
        public Rect nextRect = new Rect(293, 412, 56, 56);
        public float controlFontSize = 22, arrowSize = 20;

        [Header("Map ranking (large left column in the second view)")]
        [Tooltip("Top-left corner. The card is as tall as the lines it shows and grows downwards, towards the rematch call.")]
        public Vector2 rankingTopLeft = new Vector2(820, 14);
        public float rankingWidth = 434;
        public Vector2 rankingPadding = new Vector2(18, 12);
        [Tooltip("{0} is the name of the map just raced.")]
        public string rankingTitleFormat = "명예의 전당 · {0}";
        public float rankingTitleHeight = 40, rankingTitleFontSize = 24;
        [Min(5), Tooltip("Three leaders plus up to two teams from the race just played. Duplicate top-three teams occupy one row.")]
        public int rankingRows = 6;
        [Tooltip("The first three rows: taller, larger type on gold · silver · bronze lanes.")]
        public float rankingMedalRowHeight = 60, rankingMedalFontSize = 28;
        public Color[] rankingMedalTints = { new Color32(255, 205, 64, 150), new Color32(178, 196, 216, 170), new Color32(226, 150, 96, 140) };
        public float rankingRowHeight = 48, rankingRowGap = 5, rankingRowFontSize = 24;
        [Tooltip("Widths of the rank and finish time columns; the team name takes the rest.")]
        public float rankingRankWidth = 54, rankingTimeWidth = 166;
        [Tooltip("Height of the dots that stand for the places left out between two lines.")]
        public float rankingSkipHeight = 10;
        public float rankingNoticeHeight = 58, rankingNoticeFontSize = 18;
        [Tooltip("Line under the ranking: the next team to beat (\"다음 목표: 5위 ○○까지 0.05초!\") or a new record.")]
        public float rankingCalloutHeight = 56, rankingCalloutFontSize = 21;
        public Color rankingCalloutColor = new Color32(255, 226, 220, 255);
        public Color rankingCalloutInk = new Color32(150, 36, 36, 255);
        public Color rankingLaneTint = new Color(16 / 255f, 44 / 255f, 72 / 255f, .06f);
        [Tooltip("Lane behind a team of the race just played.")]
        public Color rankingOwnLaneTint = new Color32(255, 213, 79, 255);

        [Header("Rematch and actions")]
        [Tooltip("Line above the actions telling the runner-up how much time turns the result around.")]
        public TextBox rematchHint = new TextBox(820, 538, 434, 58, 21);
        public Color rematchHintColor = new Color32(255, 239, 196, 255);
        [Tooltip("Winner dance and crying runners-up beside the memory albums, keeping the render texture's 1340×980 aspect.")]
        public Rect viewportRect = new Rect(148, 0, 984, 720);
        public Rect retryRect = new Rect(820, 610, 254, 88);
        public Rect homeRect = new Rect(1084, 610, 170, 88);
        public float actionIconSize = 28, actionSpacing = 8, actionFontSize = 24;
        [Tooltip("Margin kept between the action face and its icon + label row.")]
        public Vector2 actionInset = new Vector2(10, 4);

        [Header("Memories and countdown")]
        public TextBox memoriesHeading = new TextBox(750, 108, 504, 42, 30);
        public Rect countdownRect = new Rect(800, 584, 404, 84);
        public Rect memoriesButtonRect = new Rect(30, 630, 244, 68);
        public Rect rankingButtonRect = new Rect(840, 606, 334, 60);
        public Rect hallOfFameRect = new Rect(812, 116, 442, 434);

        /// <summary>A team's colour, or the neutral navy for anything outside the two teams.</summary>
        public Color TeamColor(int team) => team >= 0 && teamColors != null && team < teamColors.Length ? teamColors[team] : noWinnerColor;
    }
}
