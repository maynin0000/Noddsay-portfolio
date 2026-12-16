using Noddsay.Core;
using Noddsay.Gameplay;
using Noddsay.Nodleihi.Characters;
using Noddsay.Nodleihi.UI;
using Noddsay.UI.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using static Noddsay.Nodleihi.UI.NodleihiUi;

namespace Noddsay.Nodleihi
{
    public sealed partial class NodleihiFlow
    {
        public TMP_FontAsset bodyFont, titleFont;
        public Sprite menuBackground, titleBackground, gameLogo, teamLogo;
        public Sprite soundOnIcon, soundOffIcon, settingsIcon;
        [Tooltip("Race HUD item slot icons (Art/UI/Items).")]
        public Sprite wingsItemIcon, sirenItemIcon, lightningArrowItemIcon;
        public NodleihiCharacter[] characters;
        public GameObject sharedVictoryTrophy;
        [Tooltip("Race raft prefab whose hull and paddles the title/result presentations copy (no physics). The stage scene owns the real rafts.")]
        public GameObject celebrationRaftPrefab;
        public VideoClip[] tutorialVideos = new VideoClip[MotionCodes.Length];
        public VideoClip titleVideoClip;
        public Texture2D titleVideoPoster;
        public RectTransform canvasRoot;
        public GameObject[] pages;
        public GameObject optionsPanel;
        public FrontendSettingsView frontendSettings;
        public TutorialPresentationView tutorialPresentation;
        public TMP_Text notification;
        public RaceRankStyle rankStyle;
        [Tooltip("Hide ranks and item slots until the race session records its first accepted stroke.")]
        public bool revealHudAfterFirstStroke = true;
        [SerializeField] private RaceRankView[] raceRanks;
        [SerializeField] private RaceComboView[] raceComboViews;
        [SerializeField] private RaceSosView[] raceSosViews;
        [SerializeField] private Button[] raceItemSlots;

        /// <summary>Called once by the editor builder. Scene and screen prefabs retain actual editable uGUI elements.</summary>
        public void BuildScreens()
        {
            NodleihiUi.Font = bodyFont; NodleihiUi.Heading = titleFont;
            pages = new GameObject[8];
            for (int i = 0; i < 8; i++)
            {
                var p = Node(canvasRoot, ((NodleihiPage)i).ToString(), 0, 0, 1280, 720);
                p.anchorMin = p.anchorMax = new Vector2(.5f, .5f); p.pivot = new Vector2(.5f, .5f); p.anchoredPosition = Vector2.zero;
                pages[i] = p.gameObject;
                if (i != (int)NodleihiPage.Race && i != (int)NodleihiPage.Camera)
                {
                    var bg = Image(p, "Background", i == 0 ? titleBackground : menuBackground, 0, 0, 1280, 720);
                    bg.preserveAspect = false;
                    if (i > 1) Panel(p, "Backdrop shade", 0, 0, 1280, 720, new Color(.04f, .17f, .22f, .24f), 0);
                }
            }
            BuildTitle(); BuildLogin(); BuildCharacters(); BuildMap(); BuildTutorial(); BuildCamera(); BuildRace(); BuildResult();
            BuildOptions();
            notification = Text(canvasRoot, "Notification", "", 240, 655, 800, 45, 18, Cream, true);
            var n = notification.rectTransform; n.anchorMin = n.anchorMax = new Vector2(.5f, .5f); n.anchoredPosition = new Vector2(-400, -285);
            PreviewPage(NodleihiPage.Title);
        }
        public void PreviewPage(NodleihiPage page)
        {
            if (page == NodleihiPage.Login) page = NodleihiPage.Character;
            // Release the outgoing page before the incoming page borrows the same scene world.
            // Array order must not let Map.OnDisable turn off Character's newly acquired camera.
            for (int i = 0; i < pages.Length; i++) if (pages[i] && i != (int)page) pages[i].SetActive(false);
            if (pages[(int)page]) pages[(int)page].SetActive(true);
            if (optionsPanel) optionsPanel.SetActive(false);
            if (frontendSettings) frontendSettings.SetPage(page);
        }
        private Transform Page(NodleihiPage p) => pages[(int)p].transform;
        private static void Header(Transform p, string value, float width = 720)
        {
            var b = Board(p, "Header", (1280 - width) / 2, 20, width, 72);
            Text(b, "Heading", value, 14, 9, width - 28, 54, 31, null, true);
        }
        private void BuildTitle()
        {
            var p = Page(NodleihiPage.Title);
            if (!titleVideoClip) EnsureAnimatedTitle(p.gameObject, characters, celebrationRaftPrefab, menuBackground, Shader.Find("Noddsay/Nodleihi/TitleWater"));
            Image(p, "GameLogo", gameLogo, 400, 20, 480, 240);
            Button(p, "Start", "게임 시작", 440, 592, 400, 75, true);
            IconButton(p, "Settings", settingsIcon, 1200, 20);
            if (titleVideoClip) NodleihiTitleVideo.ConfigurePage(p.gameObject, titleVideoClip, titleVideoPoster);
        }
        public static void EnsureAnimatedTitle(GameObject page, NodleihiCharacter[] catalog, GameObject raft, Sprite background, Shader water)
        {
            var backdrop = page.transform.Find("Background").GetComponent<UnityEngine.UI.Image>();
            backdrop.sprite = null; backdrop.color = new Color(.04f, .16f, .23f, 1);
            var existing = page.transform.Find("AnimatedCharacters");
            var rect = existing ? (RectTransform)existing : Node(page.transform, "AnimatedCharacters", 0, 0, 1280, 720);
            var view = rect.GetComponent<RawImage>();
            if (!view) view = rect.gameObject.AddComponent<RawImage>();
            view.raycastTarget = false; rect.SetSiblingIndex(1);
            var animation = page.GetComponent<NodleihiAnimatedTitle>();
            if (!animation) animation = page.AddComponent<NodleihiAnimatedTitle>();
            animation.characters = catalog; animation.raftPrefab = raft; animation.viewport = view; animation.waterShader = water;
        }
        private static void IconButton(Transform p, string name, Sprite sprite, float x, float y)
        {
            var b = Button(p, name, sprite ? "" : name, x, y, 60, 60);
            if (sprite) Image(b.transform, "Icon", sprite, 18, 18, 24, 24).color = Navy;
        }
        private void BuildLogin()
        {
            // Reserved slot keeps existing scene/prefab page indices compatible.
            DisableLegacyAccountPage(pages[(int)NodleihiPage.Login]);
        }
        private void BuildCharacters()
        {
            var p = Page(NodleihiPage.Character); Header(p, "캐릭터를 골라 주세요", 800);
            p.Find("Header/Heading").GetComponent<RectTransform>().SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 590);
            Panel(p, "TurnBadge", 865, 35, 150, 43, Hex("096DAD"), 18);
            Text(p, "Turn", "1P 차례", 871, 38, 138, 36, 22, Cream, true);
            for (int team = 0; team < 2; team++)
            {
                float x = team == 0 ? 25 : 870;
                var label = Board(p, "Team" + team, x, 130, 385, 56);
                Text(label, "Name", (team + 1) + "팀 · " + (team == 0 ? "왼쪽 배" : "오른쪽 배"), 10, 6, 365, 42, 23, null, true);
                for (int side = 0; side < 2; side++)
                {
                    int player = team * 2 + side;
                    var slot = Button(p, "Slot" + player, "", x + side * 195, 220, 190, 338);
                    Text(slot.transform, "Player", (player + 1) + "P", 10, 15, 170, 33, 22, null, true);
                    var portrait = Image(slot.transform, "Portrait", null, 15, 60, 160, 225);
                    var raw = Raw(slot.transform, "Model", 15, 60, 160, 225);
                    raw.raycastTarget = true;
                    var preview = raw.gameObject.AddComponent<NodleihiCharacterPreview>(); preview.portrait = portrait; preview.viewport = raw;
                    Text(slot.transform, "State", "기다리는 중", 8, 287, 174, 35, 16);
                }
            }
            var roster = Board(p, "Roster", 440, 121, 400, 463);
            for (int c = 0; c < 8; c++)
            {
                float x = 18 + (c % 2) * 182, y = 17 + c / 2 * 107;
                var b = Button(roster, "Card" + c, "", x, y, 180, 104);
                Image(b.transform, "Portrait", characters[c].portrait, 9, 7, 160, 89);
                Text(b.transform, "Owner", "", 10, 61, 160, 31, 16, Cream, true);
                Text(b.transform, "Number", (c + 1).ToString("00"), 10, 8, 32, 24, 15);
            }
            Button(p, "Confirm", "선택 완료", 480, 588, 320, 51, true).GetComponentInChildren<TMP_Text>().fontSize = 22;
            Text(p, "PreviewHint", "캐릭터를 선택해 미리 보세요", 28, 650, 400, 30, 15, Cream);
            Button(p, "Map", "맵 선택하기 (0/4명 선택)", 430, 647, 420, 55, true).GetComponentInChildren<TMP_Text>().fontSize = 22;
            Button(p, "Back", "처음으로", 1090, 640, 155, 50);
            EnsureCharacterActions(p.gameObject);
        }
        public static void EnsureCharacterActions(GameObject page)
        {
            var hint = page.transform.Find("PreviewHint");
            if (hint) hint.gameObject.SetActive(false);
            // Keep the two actions together above map navigation.
            var confirm = page.transform.Find("Confirm").GetComponent<RectTransform>();
            confirm.anchoredPosition = new Vector2(434, -599);
            confirm.sizeDelta = new Vector2(300, 51);
            // Board children use absolute sizes, so retain their original width.
            confirm.localScale = new Vector3(300f / 320f, 1, 1);
            confirm.sizeDelta = new Vector2(320, 51);
            var map = page.transform.Find("Map").GetComponent<RectTransform>();
            map.anchoredPosition = new Vector2(430, -669);
            map.localScale = new Vector3(1, 46f / 55f, 1);
            var old = page.transform.Find("Random");
            if (old && old.GetComponent<NodleihiRandomGraphic>())
            {
                StyleRandomButton(old);
                return;
            }
            if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var root = Node(page.transform, "Random", 746, 586, 100, 78);
            var arrows = root.gameObject.AddComponent<NodleihiRandomGraphic>();
            arrows.color = Color.white; arrows.raycastTarget = true;
            var button = root.gameObject.AddComponent<Button>(); button.targetGraphic = arrows;
            var colors = button.colors;
            colors.highlightedColor = new Color(1, 1, .8f);
            colors.pressedColor = new Color(.65f, .9f, 1);
            button.colors = colors;
            Panel(root, "Label backing", 7, 29, 86, 24, Cream, 12);
            Text(root, "Label", "랜덤배치", 5, 29, 90, 24, 18, Navy, true);
            StyleRandomButton(root);
        }
        private static void StyleRandomButton(Transform root)
        {
            var rect = (RectTransform)root;
            rect.anchoredPosition = new Vector2(757, -586);
            rect.sizeDelta = new Vector2(78, 78);
            var backing = root.Find("Label backing");
            if (backing) backing.gameObject.SetActive(false);
            var label = root.Find("Label").GetComponent<TMP_Text>();
            label.rectTransform.anchoredPosition = new Vector2(17, -21);
            label.rectTransform.sizeDelta = new Vector2(44, 36);
            label.text = "랜덤";
            label.fontSize = 15;
            label.color = Hex("FFF0B4");
            root.GetComponent<NodleihiRandomGraphic>().SetVerticesDirty();
        }
        private void BuildMap()
        {
            var p = Page(NodleihiPage.Map); Header(p, "오늘은 어디로 떠날까요?", 740);
            Text(p, "Subtitle", "마음에 드는 맵을 골라주세요", 360, 102, 560, 40, 23, Cream);
            var river = Button(p, "River", "", 100, 180, 500, 340, true);
            Image(river.transform, "RiverPicture", menuBackground, 15, 15, 470, 255).preserveAspect = false;
            Text(river.transform, "Caption", "강 · 선택됨", 20, 274, 460, 45, 29, null, true);
            var desert = Button(p, "Desert", "", 680, 180, 500, 340);
            Panel(desert.transform, "DesertTint", 15, 15, 470, 255, Hex("DDC69A"));
            Text(desert.transform, "Caption", "사막", 20, 66, 460, 170, 32, null, true);
            var info = Board(p, "Info", 330, 568, 850, 105);
            Text(info, "MapInfo", "선택한 맵  강\n1위 기록 --:--.--  ·  코스 길이 약 2분", 20, 17, 435, 70, 19);
            Button(info, "Begin", "게임 시작하기", 470, 18, 355, 68, true);
            Button(p, "Back", "캐릭터 다시 고르기", 25, 595, 280, 62);
            EnsureDesertLock(p.gameObject);
        }
        public static void EnsureDesertLock(GameObject page)
        {
            var desert = page.transform.Find("Desert");
            var caption = desert.Find("Caption").GetComponent<TMP_Text>();
            caption.text = "사막";
            caption.rectTransform.anchoredPosition = new Vector2(20, -274);
            caption.rectTransform.sizeDelta = new Vector2(460, 45);
            var chains = desert.Find("ChainsAndLock");
            if (!chains)
                Node(desert, "ChainsAndLock", 32, 25, 436, 232).gameObject.AddComponent<NodleihiLockedMapGraphic>().raycastTarget = false;
        }
        private void BuildTutorial()
        {
            var p = Page(NodleihiPage.Tutorial); Header(p, "영상을 보고 따라 해보세요", 810);
            var video = Board(p, "VideoBoard", 365, 104, 550, 278, true);
            string[] left = { "앞으로 3번 저어 보세요", "뒤로 3번 저어 보세요", "긴급 탈출 · SOS", "낮은 장애물", "악어를 만나면" };
            string[] right = { "1 / 3", "1 / 3", "두 사람이 함께\nX를 만들어요", "몸을 앞으로 숙여\n낮게 지나가요", "피해서 지나가거나\n악어 입 동작!" };
            for (int s = 0; s < MotionCodes.Length; s++)
            {
                var step = Node(video, "TutorialStep" + s, 14, 38, 522, 222);
                var raw = Raw(step, "Video" + s, 0, 0, 522, 222);
                var player = raw.gameObject.AddComponent<VideoPlayer>(); player.playOnAwake = false; player.isLooping = true; player.audioOutputMode = VideoAudioOutputMode.None;
                var guide = Pose(step, "DemoPose" + s, 0, Mathf.Max(0, s - 1), 171, 0, 180, 215); guide.animate = true; guide.balloon = true;
                Text(step, "Action", left[s], 3, 60, 165, 90, 21, Cream, true);
                Text(step, "Tip", right[s], 354, 60, 165, 100, 18, Cream);
                step.gameObject.SetActive(s == 0);
            }
            Text(video, "DemoLabel", "동작 가이드", 14, 7, 522, 30, 18, Cream, true);
            Panel(p, "HintSurface", 240, 383, 800, 36, Cream, 16);
            Text(p, "TutorialHint", "", 250, 383, 780, 35, 20, Navy, true);
            var stepBadge = Board(p, "StepBadge", 1118, 23, 135, 68);
            Text(stepBadge, "Step", "1 / " + MotionCodes.Length, 0, 0, 135, 68, 25, Cream, true);
            Button(p, "Previous", "", 25, 655, 64, 64);
            Button(p, "Skip", "스킵", 1000, 655, 255, 50);
            // TutorialPresentationInstaller authors the final layout and step controls in the editor.
        }
        private void BuildCamera()
        {
            var p = Page(NodleihiPage.Camera);
            Header(p, "머리 위로 큰 원을 그려주세요", 680);
            var instruction = Board(p, "Instruction", 265, 94, 750, 48);
            Text(instruction, "Hint", "손·팔꿈치·어깨가 화면 안에 들어오게 해주세요", 15, 0, 720, 48, 20).fontStyle = FontStyles.Bold;
            Text(p, "LoadState", "강 맵을 준비하고 있어요", 310, 215, 660, 42, 22, Cream, true);
            for (int t = 0; t < 2; t++)
            {
                var cam = CameraCard(p, "TeamCamera" + t, t * 2, 2, t == 0 ? 25 : 775, 385, 480, 250);
                for (int s = 0; s < 2; s++) Button(p, "Ready" + (t * 2 + s), (t * 2 + s + 1) + "P 확인 중", (t == 0 ? 25 : 775) + s * 240, 325, 235, 50);
            }
            Text(p, "InputMode", "", 250, 656, 780, 38, 17, Cream);
            Text(p, "Countdown", "", 540, 230, 200, 100, 70, Cream, true);
            Button(p, "Back", "튜토리얼", 25, 654, 190, 50);
            Button(p, "CheckPractice", "연습으로 모두 확인", 525, 470, 230, 62).GetComponentInChildren<TMP_Text>().fontSize = 17;
            Button(p, "StartRace", "게임 시작하기", 515, 555, 250, 70, true);
            EnsureCameraOverview(p.gameObject);
        }
        public static void EnsureCameraOverview(GameObject page)
        {
            var root = page.transform;
            if (!root.Find("Overview"))
            {
                var board = Board(root, "Overview", 55, 245, 1170, 365, true);
                board.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                board.SetAsFirstSibling();
                for (int i = 1; i < 4; i++)
                    for (int j = 0; j < 13; j++)
                        Panel(board, "Divider" + i + "_" + j, 25 + i * 280, 38 + j * 20, 2, 10, new Color(.7f, .9f, 1, .5f), 1);
            }
            root.Find("CheckPractice").GetComponent<RectTransform>().anchoredPosition = new Vector2(365, -625);
            root.Find("StartRace").GetComponent<RectTransform>().anchoredPosition = new Vector2(655, -625);
            root.Find("StartRace").localScale = new Vector3(1, .88f, 1);
            root.Find("InputMode").GetComponent<RectTransform>().anchoredPosition = new Vector2(250, -691);
            root.Find("Countdown").GetComponent<RectTransform>().anchoredPosition = new Vector2(540, -350);
        }
        private void BuildRace()
        {
            var p = Page(NodleihiPage.Race);
            raceRanks = new RaceRankView[MatchSession.TeamCount];
            raceItemSlots = new Button[MatchSession.TeamCount * RaceItems.MaximumHeld];
            Panel(p, "Divider", 638, 0, 4, 720, Navy, 0);
            var track = Board(p, "Progress", 345, 15, 590, 51);
            for (int i = 1; i < 8; i++) Panel(track, "Tick" + i, Mathf.Lerp(RaceProgressMarkerStartX, RaceProgressMarkerEndX, i / 8f) + 15, 16, 2, 21, Navy, 0);
            for (int t = 0; t < 2; t++)
            {
                var marker = Panel(track, "Marker" + t, RaceProgressMarkerStartX, t == 0 ? 4 : 22, 32, 25, t == 0 ? Cyan : Hex("FF8946"), 10);
                Text(marker.transform, "Name", (t + 1) + "팀", 0, 0, 32, 25, 13, Navy, true);
                float x = t == 0 ? 20 : 1050;
                var rank = Node(p, "Rank" + t, x, 14, 210, 100);
                var rankText = Text(rank, "Value", "", 6, 0, 192, 100, 1, Color.white, true);
                raceRanks[t] = rank.gameObject.AddComponent<RaceRankView>();
                var effectRoot = Node(rank, "Sparkles", 6, 0, 192, 100);
                var effect = effectRoot.gameObject.AddComponent<RaceRankSparkles>();
#if UNITY_EDITOR
                raceRanks[t].Configure(rankText, rankStyle, t != 0, t + 1, effect);
#endif
                for (int i = 0; i < RaceItems.MaximumHeld; i++)
                    raceItemSlots[t * RaceItems.MaximumHeld + i] = Button(p, "Item" + t + "_" + i, "—", x + i * 70, 120, 65, 60);
                var gauge = Board(p, "Gauge" + t, t == 0 ? 20 : 1135, 395, 125, 95, true);
                Text(gauge, "Value", "0/10", 10, 10, 105, 42, 29, Cream, true);
                Text(gauge, "Caption", "부스터 콤보", 10, 54, 105, 27, 14, Cream);
                Button(p, "Sos" + t, "SOS", t == 0 ? 155 : 1035, 430, 85, 55);
                // 팀 카메라: 노 젓는 캐릭터를 가리지 않게 낮게, 팀 몫(웹캠 화면 절반)의 머리~엉덩이를 늘이지 않고 보이게(영상 칸 202×152)
                CameraCard(p, "RaceCamera" + t, t * 2, 2, t == 0 ? 20 : 1030, 500, 230, 200);
                Text(p, "Callout" + t, "", t * 640 + 60, 190, 520, 50, 23, Cream, true);
            }
            var timer = Board(p, "Timer", 510, 620, 260, 80);
            Text(timer, "Caption", "경기 시간", 15, 9, 230, 23, 16);
            Text(timer, "Value", "00:00.00", 15, 31, 230, 40, 32, null, true);
            var photo = Board(p, "PhotoNotice", 470, 78, 340, 40);
            Text(photo, "Text", "찰칵! 사진 찍는 구간", 10, 4, 320, 32, 17);
            Text(p, "InputMode", "", 340, 575, 600, 32, 15, Cream);
            EnsureRaceTimer(p.gameObject);
        }
        public static void EnsureRaceTimer(GameObject page)
        {
            var timer = page.transform.Find("Timer");
            timer.GetComponent<Graphic>().enabled = false;
            foreach (Transform child in timer)
                if (child.name != "Value" && child.name != "TimerShadow") child.gameObject.SetActive(false);
            var value = timer.Find("Value").GetComponent<TMP_Text>();
            value.rectTransform.anchoredPosition = new Vector2(5, -15);
            value.rectTransform.sizeDelta = new Vector2(250, 60);
            value.color = Cream; value.fontSize = 42;
            var shadow = timer.Find("TimerShadow");
            if (!shadow)
            {
                shadow = UnityEngine.Object.Instantiate(value.gameObject, timer).transform;
                shadow.name = "TimerShadow";
            }
            var text = shadow.GetComponent<TMP_Text>(); text.color = Navy;
            text.rectTransform.anchoredPosition = value.rectTransform.anchoredPosition + new Vector2(2, -2);
            text.rectTransform.sizeDelta = value.rectTransform.sizeDelta; text.fontSize = value.fontSize;
            value.transform.SetAsLastSibling();
        }
        private void BuildResult()
        {
            var p = Page(NodleihiPage.Result);
            foreach(string name in new[]{"Background","Backdrop shade"}){var old=p.Find(name);if(old)old.gameObject.SetActive(false);}
            if(resultPresentation&&resultPresentation.riverbankBackground)
            {var backdrop=Image(p,"Quiet riverbank",resultPresentation.riverbankBackground,0,0,1280,720);backdrop.preserveAspect=false;backdrop.transform.SetAsFirstSibling();}
            else {var backdrop=Node(p,"Quiet riverbank",0,0,1280,720).gameObject.AddComponent<ResultRiverBackdrop>();backdrop.raycastTarget=false;backdrop.transform.SetAsFirstSibling();}
            var ink = Hex("102C48");
            // Typography floats directly over the riverbank; only the photographs retain paper frames.
            var winner = Node(p, "Winner", 38, 82, 525, 150);
            Node(winner,"Crown",0,5,39,34).gameObject.AddComponent<ResultCrownGraphic>().raycastTarget=false;
            Text(winner, "Title", "WINNER", 48, 8, 175, 30, 24, ink, true, TextAlignmentOptions.Left).fontStyle=FontStyles.Bold;
            Text(winner, "Team", "", 0, 44, 185, 57, 43, ink, true, TextAlignmentOptions.Left);
            Text(winner, "Time", "", 0, 112, 205, 28, 18, ink, true,TextAlignmentOptions.Left);
            Panel(winner,"Divider",225,10,2,126,new Color(.06f,.17f,.28f,.28f),0);
            var ranks = Node(p, "Ranks", 288, 94, 278, 130);
            Text(ranks, "Title", "이번 판 기록", 0, 0, 272, 30, 22, ink, true, TextAlignmentOptions.Left);
            for (int i = 0; i < 2; i++) Text(ranks, "Row" + i, "", 0, 44 + i * 41, 278, 34, 20, ink, true,TextAlignmentOptions.Left);
            var chemistry = Node(p, "Chemistry", 38, 248, 530, 55);
            Text(chemistry, "Text", "", 0, 0, 530, 55, 18, ink, true,TextAlignmentOptions.Left);
            for (int team=0;team<2;team++) BuildTeamPolaroid(p,team,30+team*280,330);
            var badge = Node(p, "VictoryBadge", 620, 65, 600, 85);
            var title=Text(badge, "Label", "우승!", 0, 0, 600, 85, 58, ink, true);
            title.fontStyle=FontStyles.Bold;
            var viewport = Raw(p, "VictoryViewport", 590, 138, 670, 490);
            viewport.color = Color.clear;
            var celebration = p.GetComponent<NodleihiVictoryStage>();
            if (!celebration) celebration = p.gameObject.AddComponent<NodleihiVictoryStage>();
            celebration.viewport = viewport; celebration.raftPrefab = celebrationRaftPrefab; celebration.characters = characters;
            celebration.trophyPrefab = sharedVictoryTrophy;
            celebration.stageShader = Shader.Find("Universal Render Pipeline/Unlit");
            Button(p, "Retry", "다시하기", 610, 642, 300, 58, true);
            Button(p, "Home", "선택으로", 930, 642, 300, 58);
        }

        private void BuildTeamPolaroid(Transform parent,int team,float x,float y)
        {
            Panel(parent,"Photo shadow "+team,x+4,y+6,266,330,new Color(.05f,.14f,.18f,.18f),3);
            var paper=Panel(parent,"TeamPhoto"+team,x,y,266,330,Hex("FFFEF8"),2).rectTransform;
            var album=paper.gameObject.AddComponent<ResultTeamMediaView>();album.teamIndex=team;
            var frame=Panel(paper,"Image area",12,12,242,225,Hex("D5E5E5"),0).rectTransform;
            album.picture=Raw(frame,"Picture",0,0,242,225);
            album.picture.rectTransform.anchorMin=album.picture.rectTransform.anchorMax=album.picture.rectTransform.pivot=new Vector2(.5f,.5f);
            album.picture.rectTransform.anchoredPosition=Vector2.zero;
            album.empty=Text(frame,"Empty","아직 담긴 순간이 없어요",12,70,218,85,18,Hex("314D59"));
            Text(paper,"TeamLabel",(team+1)+"팀",14,246,100,30,24,Navy,true,TextAlignmentOptions.Left);
            album.page=Text(paper,"Page","0 / 0",150,249,101,25,16,Navy);
            album.previous=ResultPaperButton(paper,"Previous","‹",12,285,45);
            album.save=ResultPaperButton(paper,"Save","저장 ↓",65,285,136);
            album.next=ResultPaperButton(paper,"Next","›",209,285,45);
        }
        private Button ResultPaperButton(Transform parent,string name,string label,float x,float y,float width)
        {
            var face=Panel(parent,name,x,y,width,34,Hex("E1ECEB"),8);face.raycastTarget=true;
            var button=face.gameObject.AddComponent<Button>();button.targetGraphic=face;
            var colors=button.colors;colors.highlightedColor=Hex("BEE8E7");colors.pressedColor=Hex("9DCFD0");colors.disabledColor=new Color(.65f,.69f,.7f,.65f);button.colors=colors;
            Text(face.transform,"Label",label,0,0,width,34,18,Navy,true);
            return button;
        }

        public void RebuildResultScreen()
        {
            if (Application.isPlaying) throw new System.InvalidOperationException("Rebuild the result screen in Edit mode.");
            var p = Page(NodleihiPage.Result);
            for (int i = p.childCount - 1; i >= 0; i--)
            {
                var child = p.GetChild(i);
                if (child.name != "Background" && child.name != "Backdrop shade") DestroyImmediate(child.gameObject);
            }
            NodleihiUi.Font = bodyFont; NodleihiUi.Heading = titleFont;
            BuildResult();
        }
        private void BuildOptions()
        {
            var root = Node(canvasRoot, "Options", 0, 0, 1280, 720);
            root.anchorMin = root.anchorMax = new Vector2(.5f, .5f); root.pivot = new Vector2(.5f, .5f); root.anchoredPosition = Vector2.zero;
            Panel(root, "Shade", 0, 0, 1280, 720, new Color(0, 0, 0, .65f), 0).raycastTarget = true;
            var board = Board(root, "Panel", 380, 170, 520, 325);
            Text(board, "Title", "설정", 20, 24, 480, 55, 34, null, true);
            Button(board, "Mute", "소리 켜기 / 끄기", 60, 100, 400, 62);
            Button(board, "Practice", "입력 전환", 60, 175, 400, 62);
            Button(board, "Close", "닫기", 180, 250, 160, 52, true);
            optionsPanel = root.gameObject;
        }

        /// <summary>The old page is retained only to preserve serialized page indices.</summary>
        public static void DisableLegacyAccountPage(GameObject page)
        {
            if (page) page.SetActive(false);
        }

        public static void EnsureOptionsControls(GameObject options)
        {
            if (!options) return;
            if (options.transform.Find("SettingsBoard")) return;
            foreach (var button in options.GetComponentsInChildren<Button>(true))
            {
                if (button.name == "Logout" || button.name == "Camera") button.gameObject.SetActive(false);
                if (button.name == "Close") ((RectTransform)button.transform).anchoredPosition = new Vector2(180, -250);
            }
            var panel = options.transform.Find("Panel") as RectTransform;
            if (panel) panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 325);
        }
    }
}
