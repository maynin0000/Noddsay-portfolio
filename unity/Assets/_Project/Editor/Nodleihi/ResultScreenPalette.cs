using System;
using System.Linq;
using Noddsay.Nodleihi.MapSelection;
using Noddsay.Nodleihi.UI;
using Noddsay.StartScreen;
using Noddsay.UI.Flow;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using TextBox = Noddsay.Nodleihi.UI.ResultPresentationSettings.TextBox;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>
    /// Dresses the result page in the shared Hyper Casual pack used by the title, character and map pages.
    /// Every box, size, colour and sprite comes from <see cref="ResultPresentationSettings"/>; this class only
    /// knows the page structure. Panel contents are placed inside each panel's padded area and checked
    /// against it, so text keeps its margin. Bindings (ResultTeamMediaView, NodleihiVictoryStage, Retry/Home
    /// listeners) and the label paths NodleihiFlow writes at runtime are preserved, so the page restyles in place.
    /// </summary>
    public static class ResultScreenPalette
    {
        public const string PagePath = "Assets/_Project/Prefabs/UI/Nodleihi/Screens/07_Result.prefab";
        public const string SettingsPath = "Assets/_Project/Settings/UI/ResultPresentation.asset";
        private const string RootPath = "Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab";
        private const string Pack = "Assets/Hyper_Casual_UI/Sprites/";
        private const string MapFonts = MapSelectionBuilder.Art + "/Fonts/";

        [MenuItem("noddsay/UI/Apply Result Hyper Casual UI")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            var root = PrefabUtility.LoadPrefabContents(RootPath);
            try
            {
                var flow = root.GetComponent<NodleihiFlow>();
                Configure(flow);
                PrefabUtility.SaveAsPrefabAsset(root, RootPath);
                SaveScreenCopy(flow.pages[(int)NodleihiPage.Result]);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            Debug.Log("[Nodleihi] Result screen restyled with the Hyper Casual UI pack: " + PagePath);
        }

        /// <summary>Restyles the flow's result page from its settings asset. Safe to run again.</summary>
        public static void Configure(NodleihiFlow flow)
        {
            var page = flow.pages[(int)NodleihiPage.Result];
            if (PrefabUtility.IsAnyPrefabInstanceRoot(page))
                PrefabUtility.UnpackPrefabInstance(page, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Configure(page, Settings(flow));
            EditorUtility.SetDirty(flow);
        }

        public static void Configure(GameObject page, ResultPresentationSettings settings)
        {
            var root = page.transform;
            NodleihiUi.Heading = root.Find("Retry").GetComponentInChildren<TMP_Text>(true).font;
            NodleihiUi.Font = root.Find("Chemistry/Text").GetComponent<TMP_Text>().font;
            Backdrop(root, settings);
            Header(root, settings);
            RecordBoard(root, settings);
            for (int team = 0; team < MatchSession.TeamCount; team++) Album(root, team, settings);
            Celebration(root, settings);
            MapRanking(root, settings);
            MemoriesAndHall(root, settings);
            WarmGlassInk(root.Find("MapRanking")); WarmGlassInk(root.Find("HallOfFame")); WarmGlassInk(root.Find("RematchHint"));
            PodiumLabelInk(root.Find("HallOfFame/Podium"));
            Reveal(root, settings);
            Order(root);
            RegisterGlyphs(root);
        }

        /// <summary>The flow's settings asset, created on first use, with empty artwork slots filled from the pack.</summary>
        public static ResultPresentationSettings Settings(NodleihiFlow flow)
        {
            var settings = flow.resultPresentation ? flow.resultPresentation : AssetDatabase.LoadAssetAtPath<ResultPresentationSettings>(SettingsPath);
            if (!settings)
            {
                settings = ScriptableObject.CreateInstance<ResultPresentationSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            flow.resultPresentation = settings;
            EnsureArtwork(settings);
            return settings;
        }

        private static void EnsureArtwork(ResultPresentationSettings settings)
        {
            if (!settings.boardSprite) settings.boardSprite = Sprite("Panel_Sprites/Claim reward popup.png", 20);
            if (!settings.cardSprite) settings.cardSprite = Sprite("Panel_Sprites/New Loot! box.png", 15);
            if (!settings.crownIcon) settings.crownIcon = Sprite("Icons/crown.png", 0);
            if (!settings.retryIcon) settings.retryIcon = Sprite("Icons/codicon_debug-restart.png", 0);
            if (!settings.homeIcon) settings.homeIcon = Sprite("Icons/home_icon.png", 0);
            if (!settings.headingFont) settings.headingFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MapFonts + "MapTitle.asset");
            if (!settings.headingMaterial) settings.headingMaterial = AssetDatabase.LoadAssetAtPath<Material>(MapFonts + "MapHeadingOutline.mat");
            if (!settings.disabledControlMaterial) settings.disabledControlMaterial = CharacterSelectionLayout.MutedButtonMaterial();
            if (!settings.celebrationBackground) settings.celebrationBackground = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/UI/Nodleihi/Result/warm-studio-v1.png");
            if (!settings.celebrationBackgroundMaterial) settings.celebrationBackgroundMaterial = StudioTone();
            if (!settings.headingFont) throw new InvalidOperationException("Map title font is missing: " + MapFonts + "MapTitle.asset");
            EditorUtility.SetDirty(settings);
        }

        /// <summary>Keeps the standalone screen prefab in step with the page inside the shared UI root.</summary>
        public static void SaveScreenCopy(GameObject page)
        {
            // The copy stays beside the page (prefab contents or scene) so the open scene is never dirtied.
            var copy = Object.Instantiate(page, page.transform.parent);
            try
            {
                copy.name = "Result";
                if (PrefabUtility.IsPartOfPrefabInstance(copy))
                    PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                PrefabUtility.SaveAsPrefabAsset(copy, PagePath);
            }
            finally { Object.DestroyImmediate(copy); }
        }

        // ------------------------------------------------------------------ sections

        private static void Backdrop(Transform root, ResultPresentationSettings s)
        {
            Remove(root, "Result background base");
            var fill = NodleihiUi.Panel(root, "Result background base", 0, 0, 1280, 720, s.backgroundBase, 0);
            fill.bottomColor = s.backgroundBase; fill.raycastTarget = false;
            Remove(root, "Winner spotlights");
            var lights = Face(root, "Celebration studio", new Rect(0, 0, 1280, 720), s.celebrationBackground, Color.white);
            lights.type = Image.Type.Simple;
            lights.material = s.celebrationBackgroundMaterial;
            Ensure<CanvasGroup>(lights).blocksRaycasts = false;
            var river = root.Find("Quiet riverbank");
            if (river)
            {
                var group = Ensure<CanvasGroup>(river);
                group.alpha = s.backgroundOpacity; group.blocksRaycasts = group.interactable = false;
            }
        }

        /// <summary>
        /// Overline, then the winner heading straight on the riverbank: crown and outlined white "TEAM 2 우승!", no backdrop.
        /// The old WINNER title, team line, finish time and divider stay in the page, hidden, so the label paths NodleihiFlow
        /// writes keep working. A banner left by an earlier layout is removed.
        /// </summary>
        private static void Header(Transform root, ResultPresentationSettings s)
        {
            var overline = Caption(root, "Overline", "경기 결과", s.overline, s.overlineColor);
            overline.font = s.headingFont; overline.fontSharedMaterial = s.headingFont.material;
            overline.alignment = TextAlignmentOptions.MidlineLeft; overline.characterSpacing = s.overlineSpacing;
            var shadow = Ensure<Shadow>(overline);
            shadow.effectColor = s.overlineShadow; shadow.effectDistance = s.overlineShadowOffset;
            Remove(root, "WinnerBanner");

            // NodleihiFlow keeps writing "VictoryBadge/Label" and re-arms auto sizing from this font size.
            var badge = (RectTransform)root.Find("VictoryBadge");
            SetRect(badge, s.heading.rect);
            var heading = Place(badge.Find("Label"), Fill(s.heading), Color.white);
            Outlined(heading, s);
            heading.alignment = TextAlignmentOptions.MidlineLeft;
            heading.textWrappingMode = TextWrappingModes.NoWrap; heading.overflowMode = TextOverflowModes.Truncate;

            var winner = Section(root, "Winner", s.winnerRect, s.headerRect);
            var crownRect = (RectTransform)winner.Find("Crown");
            Remove<ResultCrownGraphic>(crownRect);
            var crown = Ensure<Image>(crownRect);
            crown.sprite = s.crownIcon; crown.color = Color.white; crown.preserveAspect = true; crown.raycastTarget = false;
            SetRect(crownRect, s.crownRect);
            foreach (var retired in new[] { "Title", "Team", "Time", "Divider" })
            {
                var node = winner.Find(retired);
                if (node) node.gameObject.SetActive(false);
            }
        }

        /// <summary>White map-title type with the navy outline, as on the map and character headings.</summary>
        private static void Outlined(TMP_Text text, ResultPresentationSettings s)
        {
            text.font = s.headingFont; text.fontStyle = FontStyles.Normal;
            if (s.headingMaterial) { text.fontSharedMaterial = s.headingMaterial; text.UpdateMeshPadding(); }
            else MapSelectionBuilder.ConfigureHeadingOutline(text);
        }

        /// <summary>
        /// This race under the heading: two chips side by side, each a lane in its team's colour (NodleihiFlow recolours them
        /// fastest first) with its row text, then the chemistry and save-status lines in outlined white. The old record board
        /// panel stays in the page, hidden.
        /// </summary>
        private static void RecordBoard(Transform root, ResultPresentationSettings s)
        {
            var board = root.Find("RecordBoard");
            if (board) board.gameObject.SetActive(false);

            var ranks = (RectTransform)root.Find("Ranks");
            SetRect(ranks, s.ranksRect);
            ranks.Find("Title").gameObject.SetActive(false);
            for (int row = 0; row < MatchSession.TeamCount; row++)
            {
                var step = s.rankRowStep * row;
                var box = Offset(s.rankRow, step);
                Remove(ranks, "RecordLane" + row);
                var lane = NodleihiUi.Panel(ranks, "RecordLane" + row, step.x, step.y, s.rankChipWidth, s.ranksRect.height, s.recordLane, s.rankChipRadius);
                lane.bottomColor = new Color(s.recordLane.r, s.recordLane.g, s.recordLane.b, s.recordLane.a * .78f);
                var laneNode = lane.transform;
                Surface(laneNode, s, "Record", 12, 0, .62f, new Color(1,.86f,.42f), new Color(1,.94f,.65f), true);
                var recordRim = NodleihiUi.Panel(laneNode, "Glass rim", 0, 0, 1, 1, new Color(1,1,1,.8f), 12);
                Stretch(recordRim.rectTransform, Vector2.zero); recordRim.bottomColor = new Color(1,1,1,.8f);
                Surface(recordRim.transform, s, "Record rim", 12, 1, 0, Color.white, Color.white, true);
                var text = Place(ranks.Find("Row" + row), box, s.inkColor);
                laneNode.SetSiblingIndex(text.transform.GetSiblingIndex());
                text.richText = true; text.textWrappingMode = TextWrappingModes.NoWrap; text.alignment = TextAlignmentOptions.MidlineLeft;
            }

            var chemistry = (RectTransform)root.Find("Chemistry");
            chemistry.gameObject.SetActive(false);
            SetRect(chemistry, s.chemistry.rect);
            var line = Place(chemistry.Find("Text"), Fill(s.chemistry), s.chemistryColor);
            Outlined(line, s);
            line.alignment = TextAlignmentOptions.TopLeft;
        }

        /// <summary>
        /// One team's album: pack card in the team's light tint with a large padded photo well, the team name in its colour
        /// and the controls. Save is the yellow primary face so it reads as this card's main action.
        /// </summary>
        private static void Album(Transform root, int team, ResultPresentationSettings s)
        {
            Remove(root, "Photo shadow " + team);
            var paper = (RectTransform)root.Find("TeamPhoto" + team);
            var cardRect = new Rect(s.albumOrigin + new Vector2(team * s.albumStride, 0), s.albumSize);
            var face = Face(root, paper.name, cardRect, s.cardSprite, s.paperColor);
            face.sprite = null; face.type = Image.Type.Simple;
            face.enabled = false;
            Remove(paper, "Paper finish");
            var paperFinish = NodleihiUi.Panel(paper, "Paper finish", 0, 0, 1, 1, Color.white, 7);
            Stretch(paperFinish.rectTransform, Vector2.zero);
            paperFinish.transform.SetAsFirstSibling();
            Surface(paperFinish.transform, s, "Paper", 7, 2, 1, new Color(1,.995f,.97f), new Color(1,.975f,.915f));
            var shadow = Ensure<Shadow>(face); shadow.effectColor = new Color(.04f, .10f, .14f, .25f); shadow.effectDistance = new Vector2(2, -4);
            paper.localRotation = Quaternion.Euler(0, 0, team == 0 ? 1.2f : -1.2f);
            var padding = Vector2.one * s.albumPadding;
            var content = new Rect(padding, s.albumSize - 2 * padding);

            var wellRect = new Rect(0, 0, content.width, s.photoWellHeight);
            var well = Face(paper, "Image area", Inside(wellRect, content, "Image area"), s.cardSprite, s.photoWellTint);
            well.sprite = null; well.type = Image.Type.Simple;
            Ensure<RectMask2D>(well);
            Place(paper.Find("Image area/Empty"), s.emptyNotice, s.emptyNoticeColor);
            Place(paper.Find("TeamLabel"), Inside(s.teamLabel, content, "TeamLabel"), s.inkColor);
            var page = Place(paper.Find("Page"), Inside(s.pageLabel, content, "Page"), s.inkColor);
            page.alignment = TextAlignmentOptions.MidlineRight;
            var album = paper.GetComponent<ResultTeamMediaView>();
            Control(album.previous, Inside(s.previousRect, content, "Previous"), false, s); Arrow(album.previous, true, s);
            Control(album.save, Inside(s.saveRect, content, "Save"), true, s);
            Control(album.next, Inside(s.nextRect, content, "Next"), false, s); Arrow(album.next, false, s);
            Remove(paper, "Paper tape");
            var tape = NodleihiUi.Node(paper, "Paper tape", s.albumSize.x * .5f - 46, -3, 92, 27);
            tape.localRotation = Quaternion.Euler(0, 0, team == 0 ? 11 : 8);
            var graphic = tape.gameObject.AddComponent<ResultPaperTapeGraphic>(); graphic.color = s.tapeColor; graphic.raycastTarget = false;
        }

        private static void MemoriesAndHall(Transform root, ResultPresentationSettings s)
        {
            foreach (var name in new[] { "MemoriesHeading", "ResultCountdown", "RankingHeading", "MemoriesBack", "RankingContinue", "HallOfFame" }) Remove(root, name);
            var heading = s.memoriesHeading;
            var memoriesTitle = NodleihiUi.Text(root, "MemoriesHeading", "우리들의 추억", heading.rect.x, heading.rect.y, heading.rect.width, heading.rect.height, heading.fontSize, s.inkColor, true);
            var titleShadow = Ensure<Shadow>(memoriesTitle); titleShadow.effectColor = new Color(1, 1, 1, .9f); titleShadow.effectDistance = new Vector2(1, -1);
            var box = s.countdownRect;
            var countdown = NodleihiUi.Node(root, "ResultCountdown", box.x, box.y, box.width, box.height);
            NodleihiUi.Text(countdown, "Title", "명예의 전당까지", 0, 0, box.width, 24, 18, s.inkColor, true);
            var number = NodleihiUi.Text(countdown, "Number", "5", 0, 24, box.width, 58, 48, Color.white, true);
            Outlined(number, s);
            var title = NodleihiUi.Text(root, "RankingHeading", "명예의 전당", 98, 22, 1100, 70, 48, Color.white, true, TextAlignmentOptions.MidlineLeft);
            Outlined(title, s);
            Remove(root, "Ranking crown");
            var rankingCrown = Face(root, "Ranking crown", new Rect(28, 25, 62, 58), s.crownIcon, Color.white); rankingCrown.type = Image.Type.Simple; rankingCrown.preserveAspect = true;
            var next = NodleihiUi.Button(root, "RankingContinue", "명예의 전당 보기", 0, 0, 1, 1);
            Action(next.transform, s.rankingButtonRect, true, s.retryIcon, s);

            var hall = Face(root, "HallOfFame", s.hallOfFameRect, s.cardSprite, Color.white).transform;
            Glass(hall, s);
            float width = s.hallOfFameRect.width;
            var winnerBadge = NodleihiUi.Button(hall, "Winner badge", "우승팀", width / 2 - 58, -17, 116, 38);
            FrontendSettingsSkin.Action(winnerBadge, true); winnerBadge.GetComponent<MapButtonFeedback>().enabled = false; winnerBadge.enabled = false;
            winnerBadge.GetComponentInChildren<TMP_Text>().fontSize = 23;
            var view = root.Find("MapRanking").GetComponent<ResultRankingView>();
            view.championTeam = NodleihiUi.Text(hall, "ChampionTeam", "", 16, 28, width - 32, 48, 35, s.glassInk, true);
            view.championTeam.richText = false;
            view.championTeam.enableAutoSizing = true; view.championTeam.fontSizeMin = 18; view.championTeam.fontSizeMax = 35;
            view.championTime = NodleihiUi.Text(hall, "ChampionTime", "", 16, 74, width - 32, 36, 28, s.glassInk, true);
            var wreath = NodleihiUi.Node(hall, "Champion laurels", width / 2 - 114, 6, 228, 100).gameObject.AddComponent<ResultLaurelGraphic>(); wreath.color = new Color(1, .82f, .22f); wreath.raycastTarget = false;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(RankingScreenInstaller.PagePath).GetComponentInChildren<RankingBoardView>(true);
            var podium = Object.Instantiate(source.podium, hall).transform;
            podium.name = "Podium";
            SetRect((RectTransform)podium, new Rect(12, 148, 560, 279));
            podium.localScale = Vector3.one * ((width - 24) / 560f);
            var board = hall.gameObject.AddComponent<RankingBoardView>();
            var moving = hall.gameObject.AddComponent<ResultHallOfFameStage>();
            moving.crewViews = new RawImage[6]; moving.stillFigures = new Image[6];
            board.podium = podium.gameObject; board.crown = podium.Find("Crown").gameObject;
            ((RectTransform)board.crown.transform).anchoredPosition += Vector2.up * 20;
            board.steps = new RankingBoardView.Step[3];
            for (int i = 0; i < 3; i++)
            {
                var step = podium.Find("Step" + i);
                board.steps[i] = new RankingBoardView.Step { team = step.Find("Team").GetComponent<TMP_Text>(), time = step.Find("Time").GetComponent<TMP_Text>(), first = step.Find("Crew0").GetComponent<Image>(), second = step.Find("Crew1").GetComponent<Image>() };
                var plate = step.Find("Plate").GetComponent<RoundedPanel>();
                plate.color = new Color(1, 1, 1, .20f); plate.bottomColor = new Color(1, 1, 1, .12f);
                board.steps[i].team.color = s.glassInk; board.steps[i].time.color = s.glassMutedInk;
                for (int side = 0; side < 2; side++)
                {
                    var still = side == 0 ? board.steps[i].first : board.steps[i].second;
                    var figure = (RectTransform)still.transform;
                    var growth = figure.sizeDelta * .65f;
                    figure.sizeDelta += growth;
                    figure.anchoredPosition += new Vector2((figure.pivot.x - .5f) * growth.x, figure.pivot.y * growth.y);
                    var raw = NodleihiUi.Raw(still.transform, "Moving character", 0, 0, 1, 1);
                    Stretch(raw.rectTransform, Vector2.zero); raw.raycastTarget = false;
                    var aspect = raw.gameObject.AddComponent<AspectRatioFitter>(); aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent; aspect.aspectRatio = .8f;
                    moving.crewViews[i * 2 + side] = raw; moving.stillFigures[i * 2 + side] = still;
                }
            }
            board.rows = new RankingBoardView.Row[0];
            board.notice = NodleihiUi.Text(hall, "Notice", "랭킹을 가져오는 중…", 24, 182, width - 48, 180, 22, s.glassMutedInk, true);
            board.ShowNotice("랭킹을 가져오는 중…");
            view.hallOfFame = board;
            view.animatedHall = moving;
        }

        /// <summary>
        /// Podium full shot (faded by the reveal), the rematch line above the actions (NodleihiFlow fills it with the
        /// runner-up's gap) and the page actions with their pack icons.
        /// </summary>
        private static void Celebration(Transform root, ResultPresentationSettings s)
        {
            var viewport = (RectTransform)root.Find("VictoryViewport");
            SetRect(viewport, s.viewportRect);
            viewport.GetComponent<RawImage>().raycastTarget = false;
            Ensure<CanvasGroup>(viewport).blocksRaycasts = false;

            Remove(root, "RematchHint");
            var r = s.rematchHint.rect;
            var hint = NodleihiUi.Panel(root, "RematchHint", r.x, r.y, r.width, r.height, s.rematchHintColor, 14);
            Glass(hint.transform, s);
            var text = NodleihiUi.Text(hint.transform, "Text", "TEAM 1, 3.29초만 줄이면 역전!", 12, 0, r.width - 24, r.height, s.rematchHint.fontSize, s.glassInk, true);
            // Team names are typed by players: show them as written and never as markup.
            text.richText = false; text.textWrappingMode = TextWrappingModes.NoWrap;
            Ensure<ResultSecondsEmphasis>(text);
            text.enableAutoSizing = true; text.fontSizeMax = s.rematchHint.fontSize; text.fontSizeMin = 13;

            Action(root.Find("Retry"), s.retryRect, true, s.retryIcon, s);
            Action(root.Find("Home"), s.homeRect, false, s.homeIcon, s);
        }

        /// <summary>
        /// Hall of fame card, right column: the map's leading teams (the first three on gold, silver and bronze lanes with
        /// larger type), then the race just played where it stands, and a line naming the next team to beat. Rebuilt on every
        /// run. The card stacks its lines and grows downwards from its top edge.
        /// </summary>
        private static void MapRanking(Transform root, ResultPresentationSettings s)
        {
            Remove(root, "MapRanking");
            var card = Face(root, "MapRanking", new Rect(s.rankingTopLeft, new Vector2(s.rankingWidth, 1)), s.cardSprite, Color.white).rectTransform;
            Glass(card, s);
            var stack = Ensure<VerticalLayoutGroup>(card);
            int sides = Mathf.RoundToInt(s.rankingPadding.x), ends = Mathf.RoundToInt(s.rankingPadding.y);
            stack.padding = new RectOffset(sides, sides, ends, ends); stack.spacing = s.rankingRowGap;
            stack.childAlignment = TextAnchor.UpperLeft;
            stack.childControlWidth = stack.childControlHeight = stack.childForceExpandWidth = true; stack.childForceExpandHeight = false;
            Ensure<ContentSizeFitter>(card).verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            float width = s.rankingWidth - 2 * sides;

            var view = card.gameObject.AddComponent<ResultRankingView>();
            view.titleFormat = s.rankingTitleFormat;
            var title = NodleihiUi.Text(card, "Title", string.Format(s.rankingTitleFormat, "맵"), 0, 0, width, s.rankingTitleHeight, s.rankingTitleFontSize, s.glassInk, true, TextAlignmentOptions.MidlineLeft);
            Outlined(title, s);
            Line(title, s.rankingTitleHeight);
            // The flow puts the raced map's name into the title; a long name shrinks to stay on one line.
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.enableAutoSizing = true; title.fontSizeMax = s.rankingTitleFontSize; title.fontSizeMin = 12;
            view.title = title;
            view.rows = new ResultRankingView.Row[s.rankingRows];
            // The authored card previews a full ranking: the leaders, then the race just played further down.
            int leaders = 3;
            for (int i = 0; i < view.rows.Length; i++)
            {
                bool medal = s.rankingMedalTints != null && i < s.rankingMedalTints.Length;
                float height = medal ? s.rankingMedalRowHeight : s.rankingRowHeight;
                float size = medal ? s.rankingMedalFontSize : s.rankingRowFontSize;
                var skip = NodleihiUi.Node(card, "Skip" + i, 0, 0, width, s.rankingSkipHeight);
                Line(skip, s.rankingSkipHeight);
                for (int dot = -1; dot <= 1; dot++)
                    NodleihiUi.Panel(skip, "Dot", width / 2 + dot * 9 - 2, s.rankingSkipHeight / 2 - 2, 4, 4, s.glassMutedInk, 2).bottomColor = s.glassMutedInk;
                skip.gameObject.SetActive(i == leaders);

                var row = NodleihiUi.Node(card, "Row" + i, 0, 0, width, height);
                Line(row, height);
                var laneTint = s.rankingLaneTint;
                var rim = NodleihiUi.Panel(row, "Lane frame", 0, 0, width, height, i == 0 ? new Color(1, .84f, .29f, .95f) : new Color(1, .96f, .82f, .35f), 13);
                rim.bottomColor = i == 0 ? new Color(1, .70f, .12f, .9f) : new Color(1, .90f, .70f, .18f);
                var lane = NodleihiUi.Panel(row, "Lane", 0, 0, width, height, laneTint, 12);
                Stretch(lane.rectTransform, Vector2.one * 1.3f);
                lane.color = i == 0 ? new Color(.80f, .67f, .36f, .96f) : new Color(.73f, .70f, .60f, .82f);
                lane.bottomColor = i == 0 ? new Color(.73f, .56f, .24f, .96f) : new Color(.68f, .64f, .53f, .80f);
                Surface(lane.transform, s, i == 0 ? "Gold row" : "Rank row", 12, 0, i == 0 ? .50f : .64f,
                    i == 0 ? new Color(.78f,.69f,.43f) : new Color(.83f,.79f,.68f), i == 0 ? new Color(.91f,.79f,.47f) : new Color(.88f,.80f,.69f));
                var rimNode = rim.transform;
                Surface(rimNode, s, i == 0 ? "Gold rim" : "Row rim", 13, 1, 0, Color.white, Color.white);
                rimNode.SetAsLastSibling();
                var own = NodleihiUi.Panel(row, "Own lane", 0, 0, width, height, s.rankingOwnLaneTint, 12);
                own.bottomColor = s.rankingOwnLaneTint; own.gameObject.SetActive(i >= leaders);
                var ownNode = own.gameObject;
                Surface(own.transform, s, "Own row", 12, 0, .65f, new Color(.67f,.92f,.87f), new Color(.79f,.94f,.85f));
                if (i < leaders)
                {
                    var medalCrown = Face(row, "Medal crown", new Rect(9, height / 2 - 17, 34, 34), s.crownIcon, Color.white);
                    medalCrown.type = Image.Type.Simple; medalCrown.preserveAspect = true;
                    if (i > 0) medalCrown.material = MedalMaterial(i);
                }
                var rank = NodleihiUi.Text(row, "Rank", (i < leaders ? i + 1 : i + 6).ToString(), i < leaders ? 45 : 0, 0, s.rankingRankWidth - (i < leaders ? 45 : 0), height, size + 2, i == 0 ? new Color32(255, 222, 122, 255) : s.glassInk, true);
                rank.textWrappingMode = TextWrappingModes.NoWrap; rank.overflowMode = TextOverflowModes.Overflow;
                float teamLeft = s.rankingRankWidth + 4, timeLeft = width - s.rankingTimeWidth - 10;
                var team = NodleihiUi.Text(row, "Team", "TEAM", teamLeft, 0, timeLeft - teamLeft - 4, height, size, s.glassInk, true, TextAlignmentOptions.MidlineLeft);
                // Team names are typed by players: show them as written and never as markup.
                team.richText = false; team.textWrappingMode = TextWrappingModes.NoWrap;
                team.enableAutoSizing = true; team.fontSizeMax = size; team.fontSizeMin = 12;
                var time = NodleihiUi.Text(row, "Time", "00:00.00", timeLeft, 0, s.rankingTimeWidth, height, size, s.glassInk, true, TextAlignmentOptions.MidlineRight);
                time.textWrappingMode = TextWrappingModes.NoWrap;
                view.rows[i] = new ResultRankingView.Row { root = row.gameObject, skip = skip.gameObject, ownLane = ownNode, rank = rank, team = team, time = time };
            }
            var tail = NodleihiUi.Node(card, "MorePlaces", 0, 0, width, s.rankingSkipHeight);
            Line(tail, s.rankingSkipHeight);
            for (int dot = -1; dot <= 1; dot++)
                NodleihiUi.Panel(tail, "Dot", width / 2 + dot * 9 - 2, s.rankingSkipHeight / 2 - 2, 4, 4, s.glassMutedInk, 2).bottomColor = s.glassMutedInk;
            view.trailingSkip = tail.gameObject;
            tail.gameObject.SetActive(false);
            view.notice = NodleihiUi.Text(card, "Notice", "", 0, 0, width, s.rankingNoticeHeight, s.rankingNoticeFontSize, s.glassMutedInk, true);
            Line(view.notice, s.rankingNoticeHeight);
            view.notice.gameObject.SetActive(false);

            var callout = NodleihiUi.Panel(card, "Callout", 0, 0, width, s.rankingCalloutHeight, s.rankingCalloutColor, 12);
            callout.bottomColor = s.rankingCalloutColor;
            Line(callout, s.rankingCalloutHeight);
            view.callout = NodleihiUi.Text(callout.transform, "Text", "다음 목표: 5위 TEAM까지 0.05초!", 10, 0, width - 20, s.rankingCalloutHeight, s.rankingCalloutFontSize, s.rankingCalloutInk, true);
            view.callout.richText = false; view.callout.textWrappingMode = TextWrappingModes.NoWrap;
            Ensure<ResultSecondsEmphasis>(view.callout);
            view.callout.enableAutoSizing = true; view.callout.fontSizeMax = s.rankingCalloutFontSize; view.callout.fontSizeMin = 13;
        }

        /// <summary>
        /// The page entrance: the podium viewport fades out after its full shot and the board comes in group by group
        /// (records → hall of fame → albums → actions). Each part gets a CanvasGroup the director fades; authored, they stay shown.
        /// </summary>
        private static void Reveal(Transform root, ResultPresentationSettings s)
        {
            var reveal = Ensure<ResultRevealDirector>(root);
            reveal.podium = Ensure<CanvasGroup>(root.Find("VictoryViewport"));
            reveal.riverbank = Ensure<CanvasGroup>(root.Find("Quiet riverbank"));
            reveal.riverbankOpacity = s.backgroundOpacity;
            reveal.celebrationLight = Ensure<CanvasGroup>(root.Find("Celebration studio"));
            reveal.podiumSeconds = s.podiumSeconds; reveal.fadeSeconds = s.revealFadeSeconds; reveal.stagger = s.revealStagger;
            reveal.memoryParts = RevealGroup(root, "memories", "Winner", "VictoryBadge", "Overline", "Ranks", "TeamPhoto0", "TeamPhoto1", "MemoriesHeading", "ResultCountdown", "RankingContinue").parts;
            reveal.countdownRoot = root.Find("ResultCountdown").gameObject;
            reveal.countdown = root.Find("ResultCountdown/Number").GetComponent<TMP_Text>();
            reveal.memoriesButton = null;
            reveal.rankingButton = root.Find("RankingContinue").GetComponent<Button>();
            reveal.rankingMotion = new[] { (RectTransform)root.Find("MapRanking"), (RectTransform)root.Find("HallOfFame") };
            reveal.groups = new[]
            {
                RevealGroup(root, "title", "RankingHeading", "Ranking crown"),
                RevealGroup(root, "rankings", "MapRanking"),
                RevealGroup(root, "podium", "HallOfFame"),
                RevealGroup(root, "actions", "RematchHint", "Retry", "Home"),
            };
            EditorUtility.SetDirty(reveal);
        }

        private static ResultRevealDirector.Group RevealGroup(Transform root, string name, params string[] parts)
        {
            return new ResultRevealDirector.Group
            {
                name = name,
                parts = parts.Select(part =>
                {
                    var group = Ensure<CanvasGroup>(root.Find(part));
                    group.alpha = 1; group.interactable = group.blocksRaycasts = true;
                    return group;
                }).ToArray(),
            };
        }

        /// <summary>Gives a stacked line of the ranking card its height.</summary>
        private static void Line(Component node, float height)
        {
            var element = Ensure<LayoutElement>(node);
            element.minHeight = element.preferredHeight = height; element.flexibleHeight = 0;
        }

        /// <summary>
        /// Riverbank first, the podium viewport above it (under everything, so the heading reads over the full shot), then the
        /// records and the hall of fame card. Everything else keeps its order above.
        /// </summary>
        private static void Order(Transform root)
        {
            var riverbank = root.Find("Quiet riverbank");
            root.Find("Result background base").SetAsFirstSibling();
            if (riverbank) riverbank.SetSiblingIndex(1);
            int index = riverbank ? 2 : 1;
            foreach (var name in new[] { "Celebration studio", "VictoryViewport", "RecordBoard", "Ranks", "Chemistry", "MapRanking" })
                root.Find(name).SetSiblingIndex(index++);
        }

        /// <summary>Dynamic fonts add glyphs on demand; registering authored text keeps the atlases ready for first show.</summary>
        private static void RegisterGlyphs(Transform root)
        {
            // Hidden labels (the arrow buttons' glyph fallbacks) are never rendered, so they need no glyphs.
            var texts = root.GetComponentsInChildren<TMP_Text>(true).Where(t => t.gameObject.activeSelf).ToArray();
            string authored = string.Concat(texts.Select(t => t.text));
            foreach (var font in texts.Select(t => t.font).Where(f => f).Distinct())
            {
                string needed = new string(authored.Where(c => !char.IsWhiteSpace(c) && !font.HasCharacter(c)).Distinct().ToArray());
                if (needed.Length == 0) continue;
                font.TryAddCharacters(needed, out string missing);
                if (!string.IsNullOrWhiteSpace(missing)) Debug.LogWarning("[Nodleihi] Result font " + font.name + " lacks glyphs: " + missing);
                AssetDatabase.SaveAssetIfDirty(font);
            }
        }

        // ------------------------------------------------------------------ controls

        private static Material StudioTone()
        {
            const string path = "Assets/_Project/Art/UI/Nodleihi/Result/ResultStudioGold.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                var shader = Shader.Find("Nodleihi/UI/Result Studio Tone");
                if (!shader) throw new InvalidOperationException("Result studio tone shader is missing.");
                material = new Material(shader); AssetDatabase.CreateAsset(material, path);
                material.SetVector("_WarmTint", new Vector4(1.12f, 1.04f, .84f, 0)); material.SetFloat("_Lift", .80f);
            }
            return material;
        }

        private static void WarmGlassInk(Transform panel)
        {
            foreach (var label in panel.GetComponentsInChildren<TMP_Text>(true))
            {
                if (!label.font || label.GetComponentInParent<Button>() || label.name == "Title") continue;
                string fontId = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(label.font));
                string path = "Assets/_Project/Art/UI/Nodleihi/Result/GlassInk-" + fontId + ".mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material) { material = new Material(label.font.material); AssetDatabase.CreateAsset(material, path); }
                material.SetColor("_OutlineColor", new Color(.25f, .19f, .12f, 1));
                material.SetFloat("_OutlineWidth", .24f); material.EnableKeyword("OUTLINE_ON");
                EditorUtility.SetDirty(material); label.fontSharedMaterial = material; label.UpdateMeshPadding();
            }
        }

        /// <summary>Only the six captions below the podium need a thin navy underlay against the bright glass.</summary>
        public static void PodiumLabelInk(Transform podium)
        {
            for (int place = 0; place < 3; place++)
            foreach (string caption in new[] { "Team", "Time" })
            {
                var label = podium.Find("Step" + place + "/" + caption).GetComponent<TMP_Text>();
                string fontId = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(label.font));
                string path = "Assets/_Project/Art/UI/Nodleihi/Result/PodiumInk-" + fontId + ".mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material) { material = new Material(label.font.material); AssetDatabase.CreateAsset(material, path); }
                material.SetFloat("_OutlineWidth", 0); material.DisableKeyword("OUTLINE_ON");
                material.SetColor("_UnderlayColor", new Color(.04f, .10f, .20f, 1));
                material.SetFloat("_UnderlayOffsetX", 0); material.SetFloat("_UnderlayOffsetY", -.08f);
                material.SetFloat("_UnderlayDilate", .65f); material.SetFloat("_UnderlaySoftness", 0);
                material.DisableKeyword("UNDERLAY_INNER"); material.EnableKeyword("UNDERLAY_ON");
                EditorUtility.SetDirty(material); label.fontSharedMaterial = material; label.UpdateMeshPadding();
            }
        }

        private static Material MedalMaterial(int place)
        {
            string path = "Assets/_Project/Art/UI/Nodleihi/Result/Medal" + place + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(Shader.Find("Nodleihi/UI/Pack Button Palette")); AssetDatabase.CreateAsset(material, path); }
            material.SetColor("_ShadowColor", place == 1 ? new Color(.33f, .43f, .56f) : new Color(.57f, .24f, .08f));
            material.SetColor("_FaceColor", place == 1 ? new Color(.77f, .84f, .94f) : new Color(1, .62f, .30f));
            material.SetColor("_HighlightColor", place == 1 ? Color.white : new Color(1, .88f, .58f));
            material.SetVector("_LuminanceRange", new Vector4(.42f, .91f, 0, 0)); EditorUtility.SetDirty(material); return material;
        }

        private static ResultGlassSurface Surface(Transform node, ResultPresentationSettings s, string style, float radius, int kind, float frost, Color top, Color bottom, bool studio = false)
        {
            var old = node.GetComponent<Graphic>();
            Color a = old ? old.color : Color.white;
            Color b = old is RoundedPanel rounded ? rounded.bottomColor : a;
            if (old) Object.DestroyImmediate(old);
            var surface = node.gameObject.AddComponent<ResultGlassSurface>();
            surface.color = a; surface.bottomColor = b; surface.raycastTarget = false;
            string path = "Assets/_Project/Art/UI/Nodleihi/Result/Glass-" + style.Replace(' ', '-') + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(Shader.Find("Nodleihi/UI/Result Frosted Glass")); AssetDatabase.CreateAsset(material, path); }
            material.SetTexture("_SceneTex", (studio ? s.celebrationBackground : s.riverbankBackground).texture);
            material.SetVector("_TintTop", top); material.SetVector("_TintBottom", bottom);
            material.SetVector("_EdgeColor", style.Contains("Gold") || studio ? new Vector4(1,.92f,.43f,1) : new Vector4(1,.98f,.84f,1));
            material.SetVector("_BaseGamma", s.backgroundBase); material.SetFloat("_SceneOpacity", studio ? 1 : s.backgroundOpacity);
            material.SetFloat("_Radius", radius); material.SetFloat("_Kind", kind); material.SetFloat("_Frost", frost); material.SetFloat("_BlurPixels", 24);
            EditorUtility.SetDirty(material); surface.material = material; return surface;
        }

        private static void Glass(Transform node, ResultPresentationSettings s)
        {
            var baked = node.GetComponent<Graphic>(); if (baked) baked.enabled = false;
            Remove(node, "Glass frame"); Remove(node, "Glass fill");
            var frame = NodleihiUi.Panel(node, "Glass frame", 0, 0, 1, 1, s.glassFrame, 18);
            Ensure<LayoutElement>(frame).ignoreLayout = true;
            frame.bottomColor = new Color(s.glassFrame.r, s.glassFrame.g, s.glassFrame.b, s.glassFrame.a * .4f);
            Stretch(frame.rectTransform, Vector2.zero); frame.raycastTarget = false;
            frame.transform.SetSiblingIndex(0);
            var frameNode = frame.transform;
            Surface(frameNode, s, "Panel rim", 18, 1, 0, Color.white, Color.white);
            var fill = NodleihiUi.Panel(node, "Glass fill", 0, 0, 1, 1, s.glassTop, 17);
            Ensure<LayoutElement>(fill).ignoreLayout = true;
            fill.bottomColor = s.glassBottom; fill.raycastTarget = false;
            Stretch(fill.rectTransform, Vector2.one * 1.1f);
            fill.transform.SetSiblingIndex(1);
            var fillNode = fill.transform;
            Surface(fillNode, s, "Panel", 17, 0, .62f, new Color(.74f,.75f,.72f), new Color(.92f,.83f,.68f));
            fillNode.SetSiblingIndex(0); frameNode.SetSiblingIndex(1);
        }

        /// <summary>Album control: the common pack face (yellow for save, cream otherwise), muted light grey while the album has nothing to show.</summary>
        private static void Control(Button button, Rect rect, bool primary, ResultPresentationSettings s)
        {
            SetRect((RectTransform)button.transform, rect);
            FrontendSettingsSkin.Action(button, primary);
            var feedback = button.GetComponent<MapButtonFeedback>();
            feedback.face.enabled = true;
            Remove(feedback.content, "Result action face");
            feedback.disabledMaterial = s.disabledControlMaterial;
            feedback.disabledForeground = s.disabledControlForeground;
            feedback.disabledFace = Color.white;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.fontSize = s.controlFontSize; label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
        }

        private static void Arrow(Button button, bool left, ResultPresentationSettings s)
        {
            FrontendSettingsSkin.Arrow(button, left);
            var arrow = (RectTransform)button.GetComponent<MapButtonFeedback>().content.Find("Arrow");
            arrow.sizeDelta = Vector2.one * s.arrowSize;
        }

        /// <summary>Page action: pack face plus a pack icon beside the label, like the character page's random action.</summary>
        private static void Action(Transform node, Rect rect, bool primary, Sprite icon, ResultPresentationSettings s)
        {
            SetRect((RectTransform)node, rect);
            var button = node.GetComponent<Button>();
            var oldVisual = node.Find("Visual");
            if (oldVisual) Remove(oldVisual, "Result action face");
            FrontendSettingsSkin.Action(button, primary);
            var feedback = node.GetComponent<MapButtonFeedback>();
            feedback.face.enabled = true;
            var label = feedback.content.GetComponentInChildren<TMP_Text>(true);
            var row = IconRow(feedback.content, icon, s);
            label.transform.SetParent(row, false); label.transform.SetAsLastSibling();
            label.fontSize = s.actionFontSize; label.color = feedback.normalForeground;
            label.alignment = TextAlignmentOptions.Center; label.enableAutoSizing = false; label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Overflow;
            Ensure<LayoutElement>(label).flexibleWidth = 0;
            EditorUtility.SetDirty(button); EditorUtility.SetDirty(feedback);
        }

        /// <summary>Centred icon + label row inside the animated visual; the layout group keeps any label text centred.</summary>
        private static RectTransform IconRow(RectTransform visual, Sprite icon, ResultPresentationSettings s)
        {
            var row = Child(visual, "Content");
            Stretch(row, s.actionInset);
            row.SetAsLastSibling();
            var layout = Ensure<HorizontalLayoutGroup>(row);
            layout.childAlignment = TextAnchor.MiddleCenter; layout.spacing = s.actionSpacing;
            layout.padding = new RectOffset();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            layout.childScaleWidth = layout.childScaleHeight = false;
            var iconRect = Child(row, "Pack icon");
            var image = Ensure<Image>(iconRect);
            image.sprite = icon; image.color = Color.white; image.preserveAspect = true; image.raycastTarget = false;
            var element = Ensure<LayoutElement>(iconRect);
            element.minWidth = element.preferredWidth = s.actionIconSize;
            element.minHeight = element.preferredHeight = s.actionIconSize;
            iconRect.SetAsFirstSibling();
            return row;
        }

        // ------------------------------------------------------------------ layout helpers

        /// <summary>Places a page-level section inside a panel's padded content area (page space).</summary>
        private static RectTransform Section(Transform root, string name, Rect box, Rect content)
        {
            var node = (RectTransform)root.Find(name);
            SetRect(node, Inside(box, content, name));
            return node;
        }

        /// <summary>Converts a box relative to the padded content area into the parent's space, warning when it breaks the margin.</summary>
        private static Rect Inside(Rect box, Rect content, string name)
        {
            var placed = new Rect(box.position + content.position, box.size);
            if (box.xMin < -.5f || box.yMin < -.5f || box.xMax > content.width + .5f || box.yMax > content.height + .5f)
                Debug.LogWarning("[Nodleihi] Result '" + name + "' " + box + " leaves the padded panel area " + content.size + ".");
            return placed;
        }

        private static TextBox Inside(TextBox box, Rect content, string name) => new TextBox(0, 0, 0, 0, box.fontSize) { rect = Inside(box.rect, content, name) };
        private static TextBox Offset(TextBox box, Vector2 delta) => new TextBox(0, 0, 0, 0, box.fontSize) { rect = new Rect(box.rect.position + delta, box.rect.size) };
        /// <summary>A text box filling its container.</summary>
        private static TextBox Fill(TextBox container) => new TextBox(0, 0, container.rect.width, container.rect.height, container.fontSize);

        private static Image Face(Transform parent, string name, Rect rect, Sprite sprite, Color color)
        {
            var node = Child(parent, name);
            SetRect(node, rect);
            Remove<RoundedPanel>(node);
            var image = Ensure<Image>(node);
            image.sprite = sprite; image.type = Image.Type.Sliced; image.color = color;
            image.pixelsPerUnitMultiplier = 1; image.preserveAspect = false; image.raycastTarget = false;
            return image;
        }

        private static TMP_Text Caption(Transform parent, string name, string text, TextBox box, Color color)
        {
            var node = parent.Find(name);
            TMP_Text label = node ? node.GetComponent<TMP_Text>()
                : NodleihiUi.Text(parent, name, text, box.rect.x, box.rect.y, box.rect.width, box.rect.height, box.fontSize, color, true);
            label.text = text;
            Place(label.transform, box, color);
            label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Truncate;
            return label;
        }

        private static TMP_Text Place(Transform node, TextBox box, Color color)
        {
            var text = node.GetComponent<TMP_Text>();
            SetRect(text.rectTransform, box.rect);
            // NodleihiFlow re-arms auto sizing from this size when the page is shown.
            text.enableAutoSizing = false; text.fontSize = box.fontSize; text.color = color; text.raycastTarget = false;
            return text;
        }

        private static RectTransform Child(Transform parent, string name)
        {
            var node = parent.Find(name) as RectTransform;
            return node ? node : NodleihiUi.Node(parent, name, 0, 0, 1, 1);
        }

        private static T Ensure<T>(Component node) where T : Component
        {
            var component = node.GetComponent<T>();
            return component ? component : node.gameObject.AddComponent<T>();
        }

        private static void Remove<T>(Component node) where T : Component
        {
            var component = node.GetComponent<T>();
            if (component) Object.DestroyImmediate(component);
        }

        private static void Remove(Transform root, string name)
        {
            var child = root.Find(name);
            if (child) Object.DestroyImmediate(child.gameObject);
        }

        /// <summary>Loads a pack sprite, importing it once with the slice border the pack art expects.</summary>
        private static Sprite Sprite(string relative, int border)
        {
            string path = Pack + relative;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new InvalidOperationException("Missing Hyper Casual UI asset: " + path);
            var slice = Vector4.one * border;
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteBorder != slice || importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.spriteBorder = slice; importer.mipmapEnabled = false; importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Top-left anchored box in canvas units (y grows downwards), the NodleihiUi convention.</summary>
        private static void SetRect(RectTransform rect, Rect box)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(box.x, -box.y); rect.sizeDelta = box.size;
            rect.localScale = Vector3.one; rect.localRotation = Quaternion.identity;
        }

        private static void Stretch(RectTransform rect, Vector2 inset)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = inset; rect.offsetMax = -inset;
            rect.localScale = Vector3.one; rect.localRotation = Quaternion.identity;
        }
    }
}
