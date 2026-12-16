using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.UI.Flow.Screens;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static Noddsay.UI.Flow.Editor.UIFlowKit;

namespace Noddsay.UI.Flow.Editor
{
    /// <summary>
    /// 메뉴 noddsay ▸ UI Flow (3차) ▸ Build Sandbox
    /// 1) 화면 9개를 프리팹으로 만들어요 → Assets/_Project/Prefabs/UI/Screens/
    /// 2) 샌드박스 씬을 만들어요 → Assets/_Project/Scenes/Sandbox/Sandbox_UIFlow.unity
    /// 다시 실행하면 프리팹을 새로 그려요(덮어쓰기 전에 물어봐요).
    /// </summary>
    public static class UIFlowSandboxBuilder
    {
        private const string Menu = "noddsay/UI Flow (3차)/";
        private const string PrefabDir = Root + "/Prefabs/UI/Screens";
        private const string ScenePath = Root + "/Scenes/Sandbox/Sandbox_UIFlow.unity";
        private const string CharacterDir = Root + "/Art/Textures/Characters2D";
        private const int CharacterCount = MatchSession.CharacterCount;

        private static Sprite[] characters;
        private static string[] characterNames;
        private static Sprite logo, iconSoundOn, iconSoundOff, iconGear;

        [MenuItem(Menu + "Build Sandbox (프리팹 + 씬 만들기)", false, 10)]
        public static void Build()
        {
            if (!Application.isBatchMode && Directory.Exists(PrefabDir) && Directory.GetFiles(PrefabDir, "*.prefab").Length > 0 &&
                !EditorUtility.DisplayDialog("UI Flow 샌드박스", "Prefabs/UI/Screens 프리팹을 새로 그려서 덮어써요.\n프리팹에서 직접 고친 내용은 사라져요. 계속할까요?", "덮어쓰기", "취소"))
                return;
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            LoadAssets();
            LoadArt();
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildCameraAndEvents();
            var canvas = BuildCanvas();

            var built = new List<FlowScreen>
            {
                BuildSplash(canvas), BuildTitle(canvas), BuildLogin(canvas), BuildSignup(canvas),
                BuildCharacterSelect(canvas), BuildMapSelect(canvas), BuildMotionCheck(canvas),
                BuildRace(canvas), BuildResult(canvas)
            };
            var toast = BuildToast(canvas);

            // 프리팹으로 저장하되, UIFlow에는 씬 안의 인스턴스를 연결해요(프리팹 파일이 아니라).
            var screens = new List<FlowScreen>();
            for (int i = 0; i < built.Count; i++)
            {
                var screen = built[i];
                string path = PrefabDir + "/" + screen.gameObject.name + ".prefab";
                PrefabUtility.SaveAsPrefabAssetAndConnect(screen.gameObject, path, InteractionMode.AutomatedAction);
                screens.Add(screen);
                screen.gameObject.SetActive(i == 0); // 편집 모드에서는 00 스플래시만 보이게
            }

            var flowGo = new GameObject("UIFlow");
            var flow = flowGo.AddComponent<UIFlowController>();
            flow.screens = screens.ToArray();
            flow.toast = toast;
            var stage = flowGo.AddComponent<RiverStage>();
            stage.Stage = AssetDatabase.LoadAssetAtPath<Noddsay.Core.StageDefinition>(Root + "/Settings/Stages/Stage01_River.asset");
            flow.riverStage = stage;
            flow.useRiverMap = stage.Stage && File.Exists(stage.Stage.scenePath);
            flow.useServerAuth = false;
            flow.apiUrl = "http://localhost:8080/api/v1";
            flow.simulateGameplay = true;
            flow.sandboxShortcuts = false;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = flowGo;
            Debug.Log("[UIFlow] 샌드박스 완성: " + ScenePath + "  (프리팹 " + screens.Count + "개 → " + PrefabDir + ")");
            if (!Application.isBatchMode) EditorUtility.DisplayDialog("UI Flow 샌드박스", "Sandbox_UIFlow 씬과 화면 프리팹 9개를 만들었어요.\n▶ Play를 누르면 00 스플래시부터 시작해요.\n\n모의 인증 + 모의 경기. API 테스트는 로컬 서버 주소와 useServerAuth를 직접 설정하세요.", "좋아요");
        }

        [MenuItem(Menu + "Open Sandbox Scene", false, 11)]
        public static void Open()
        {
            if (!File.Exists(ScenePath)) { Build(); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        // ───────────────────────── 공통 ─────────────────────────

        private static void LoadArt()
        {
            var paths = AssetDatabase.FindAssets("t:Texture2D", new[] { CharacterDir })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.EndsWith(".png")).OrderBy(p => p).Take(CharacterCount).ToList();
            characters = new Sprite[CharacterCount];
            characterNames = new string[CharacterCount];
            for (int i = 0; i < CharacterCount; i++)
            {
                characters[i] = i < paths.Count ? LoadSprite(paths[i]) : null;
                characterNames[i] = "캐릭터 " + (i + 1);
            }
            logo = LoadSprite(Root + "/StartScreen/UI/Art/Logo-Final-Korean.png") ?? LoadSprite(Root + "/StartScreen/UI/Art/Logo.png");
            iconSoundOn = LoadSprite(Root + "/StartScreen/UI/Art/Icons/audioOn.png");
            iconSoundOff = LoadSprite(Root + "/StartScreen/UI/Art/Icons/audioOff.png");
            iconGear = LoadSprite(Root + "/StartScreen/UI/Art/Icons/gear.png");
        }

        private static void BuildCameraAndEvents()
        {
            var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cam.tag = "MainCamera";
            var camera = cam.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = NavyDeep;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        private static RectTransform BuildCanvas()
        {
            var go = new GameObject("UIFlowCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.layer = 5;
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;
            return (RectTransform)go.transform;
        }

        private static UIToast BuildToast(Transform canvas)
        {
            var panel = Panel(canvas, "Toast", 290, 600, 700, 52, Alpha(NavyDeep, .92f), 26f);
            var group = panel.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f; // 편집 모드에서는 안 보이게
            group.blocksRaycasts = false;
            var toast = panel.gameObject.AddComponent<UIToast>();
            toast.label = Fill(Label(panel.transform, "Label", "안내 문구", 0, 0, 700, 52, 18, White));
            return toast;
        }

        private static TextMeshProUGUI Title(Transform parent, string text, float y, float size = 32f, float x = 0f, float w = 1280f)
        {
            return Label(parent, "Title", text, x, y, w, 46, size, Navy, TextAlignmentOptions.Center, Headline);
        }

        private static Button BackButton(Transform parent, string text)
        {
            return Btn(parent, "BackButton", "← " + text, 20, 18, 150, 40, Style.Ghost, 17);
        }

        // ───────────────────────── 00 스플래시 ─────────────────────────

        private static FlowScreen BuildSplash(Transform canvas)
        {
            return JungleEntryScreenBuilder.BuildSplash(canvas);
        }

        // ───────────────────────── 01 타이틀 ─────────────────────────

        private static FlowScreen BuildTitle(Transform canvas)
        {
            TitleScreen s;
            var root = NewScreen(canvas, "01_Title", out s).transform;

            // 키아트 배경 (Art/Textures/UIFlow/TitleBackground.png). 없으면 예전 그라데이션.
            var keyArt = LoadSprite(Root + "/Art/Textures/UIFlow/TitleBackground.png");
            if (keyArt) Stretch(Img(root, "KeyArt", 0, 0, 1280, 720, keyArt, White).rectTransform);
            else Background(root, Hex("2E9BD0"), Hex("0E4C6D"));

            // 로고: 키아트 시안과 같은 자리 (위 가운데)
            if (logo) Img(root, "Logo", 420, 12, 440, 230, logo, White, true);
            else Label(root, "Logo", "NODYSSEY", 420, 12, 440, 230, 96, Cream, TextAlignmentOptions.Center, Headline);

            // 모험 시작 (노란 알약) + 아래 작은 흰 버튼 둘
            var start = Panel(root, "StartButton", 512, 388, 268, 68, Hex("FFD84D"), Hex("F2B21D"), 34f);
            start.raycastTarget = true;
            var outline = Panel(start.transform, "Outline", 0, 0, 0, 0, Hex("FFD84D"), Hex("F2B21D"), 31f);
            Stretch(outline.rectTransform, 3, 3, 3, 3);
            var shadow = Panel(start.transform, "Shadow", 0, 0, 0, 0, Alpha(Hex("8A5A00"), .25f), 34f);
            Stretch(shadow.rectTransform, 0, 6, 0, -6); // 6px 아래로 드리운 그림자
            shadow.transform.SetAsFirstSibling();
            s.startButton = start.gameObject.AddComponent<Button>();
            s.startButton.targetGraphic = start;
            Fill(Label(start.transform, "Label", "모험 시작  ▶", 0, 0, 268, 68, 28, Hex("1D3557"), TextAlignmentOptions.Center, Headline));

            s.rankingButton = Btn(root, "RankingButton", "랭킹 보기", 512, 468, 124, 44, Style.Light, 17, 22);
            s.howToPlayButton = Btn(root, "HowToPlayButton", "플레이 방법", 656, 468, 124, 44, Style.Light, 17, 22);

            // 오른쪽 위 소리·설정 (흰 동그라미 + 남색 아이콘)
            s.soundButton = RoundIcon(root, "SoundButton", 1126, 28, 58, iconSoundOn, "소리");
            var icon = s.soundButton.transform.Find("Icon");
            s.soundIcon = icon ? icon.GetComponent<Image>() : null;
            s.soundOnSprite = iconSoundOn;
            s.soundOffSprite = iconSoundOff;
            s.settingsButton = RoundIcon(root, "SettingsButton", 1198, 28, 58, iconGear, "설정");
            return s;
        }

        /// <summary>흰 원 배경 + 남색 아이콘 (키아트 위에 올리는 버튼).</summary>
        private static Button RoundIcon(Transform parent, string name, float x, float y, float d, Sprite icon, string fallback)
        {
            var button = Btn(parent, name, icon ? "" : fallback, x, y, d, d, Style.Light, 14f, d * .5f);
            if (icon) Img(button.transform, "Icon", d * .22f, d * .22f, d * .56f, d * .56f, icon, Hex("1D3557"), true);
            return button;
        }

        // ───────────────────────── 02 로그인 ─────────────────────────

        private static FlowScreen BuildLogin(Transform canvas)
        {
            return JungleEntryScreenBuilder.BuildLogin(canvas);
        }

        private static Button SocialButton(Transform card, string name, string label, float x, Color dot)
        {
            var b = Btn(card, name, "", x, 454, 140, 52, Style.Light, 16, 10);
            Circle(b.transform, "Logo", 22, 15, 22, dot);
            Label(b.transform, "Label", label, 50, 0, 80, 52, 17, Navy, TextAlignmentOptions.MidlineLeft, BodyBold);
            return b;
        }

        // ───────────────────────── 03 회원가입 ─────────────────────────

        private static FlowScreen BuildSignup(Transform canvas)
        {
            SignupScreen s;
            var root = NewScreen(canvas, "03_Signup", out s).transform;
            Background(root, Cream, CreamDeep);
            s.backButton = BackButton(root, "로그인");

            var card = Panel(root, "Card", 120, 66, 1040, 640, White, 24f).transform;
            Label(card, "Title", "회원가입", 0, 26, 1040, 46, 32, Navy, TextAlignmentOptions.Center, Headline);
            Label(card, "HaveAccount", "이미 계정이 있나요?", 730, 32, 180, 34, 15, Gray, TextAlignmentOptions.MidlineRight);
            s.loginButton = Btn(card, "LoginButton", "로그인", 912, 32, 90, 34, Style.Ghost, 16);

            // 왼쪽 칸: 아이디 · 닉네임 · 이메일
            Label(card, "IdLabel", "아이디", 48, 92, 300, 22, 15, Navy, TextAlignmentOptions.MidlineLeft, BodyBold);
            s.idInput = Field(card, "IdInput", "4자 이상", 48, 116, 330, 50);
            s.checkIdButton = Btn(card, "CheckIdButton", "중복 확인", 390, 116, 110, 50, Style.Dark, 16, 10);
            s.idMessage = Label(card, "IdMessage", "중복 확인을 눌러 주세요.", 48, 170, 452, 22, 14, Gray, TextAlignmentOptions.MidlineLeft);

            Label(card, "NicknameLabel", "닉네임", 48, 204, 300, 22, 15, Navy, TextAlignmentOptions.MidlineLeft, BodyBold);
            s.nicknameInput = Field(card, "NicknameInput", "2~10자", 48, 228, 452, 50);

            Label(card, "EmailLabel", "이메일", 48, 296, 300, 22, 15, Navy, TextAlignmentOptions.MidlineLeft, BodyBold);
            s.emailInput = Field(card, "EmailInput", "name@example.com", 48, 320, 452, 50);
            Label(card, "EmailHint", "이메일은 아이디·비밀번호 찾기에만 써요.", 48, 374, 452, 22, 14, Gray, TextAlignmentOptions.MidlineLeft);

            // 오른쪽 칸: 비밀번호 · 확인 · 동의
            Label(card, "PasswordLabel", "비밀번호", 540, 92, 300, 22, 15, Navy, TextAlignmentOptions.MidlineLeft, BodyBold);
            s.passwordInput = Field(card, "PasswordInput", "비밀번호", 540, 116, 452, 50, true);
            s.passwordMessage = Label(card, "PasswordMessage", "8자 이상, 영문과 숫자 포함", 540, 170, 452, 22, 14, Gray, TextAlignmentOptions.MidlineLeft);

            Label(card, "PasswordConfirmLabel", "비밀번호 확인", 540, 204, 300, 22, 15, Navy, TextAlignmentOptions.MidlineLeft, BodyBold);
            s.passwordConfirmInput = Field(card, "PasswordConfirmInput", "비밀번호 다시 입력", 540, 228, 452, 50, true);
            s.passwordConfirmMessage = Label(card, "PasswordConfirmMessage", "", 540, 282, 452, 22, 14, Gray, TextAlignmentOptions.MidlineLeft);

            s.agreements = new[]
            {
                Check(card, "AgreeTerms", "[필수] 이용약관에 동의합니다", 540, 312, 452, 30, 15),
                Check(card, "AgreePrivacy", "[필수] 개인정보 수집·이용에 동의합니다", 540, 346, 452, 30, 15),
                Check(card, "AgreeAge", "[필수] 만 14세 이상입니다", 540, 380, 452, 30, 15)
            };
            var notice = Panel(card, "CameraNotice", 540, 420, 452, 58, Hex("EAF4FD"), 10f).transform;
            Label(notice, "Text", "카메라 영상은 서버로 보내지 않아요.\n게임 중 찍힌 사진도 저장하지 않아요.", 14, 0, 424, 58, 14, Hex("1D4468"), TextAlignmentOptions.MidlineLeft);

            s.message = Label(card, "Message", "", 48, 500, 944, 26, 15, Red);
            s.submitButton = Btn(card, "SubmitButton", "가입하기", 340, 540, 360, 62, Style.Primary, 24);
            return s;
        }

        // ───────────────────────── 04 캐릭터 선택 ─────────────────────────

        private static FlowScreen BuildCharacterSelect(Transform canvas)
        {
            CharacterSelectScreen s;
            var root = NewScreen(canvas, "04_CharacterSelect", out s).transform;
            Background(root, Hex("E3F4FF"), Hex("BFE3FA"));
            Title(root, "캐릭터를 골라 주세요", 16);
            s.turnLabel = Label(root, "TurnLabel", "1P 차례예요 · 캐릭터를 눌러 주세요", 0, 62, 1280, 30, 18, Hex("1D4468"), TextAlignmentOptions.Center, BodyBold);
            s.team1Color = Team1;
            s.team2Color = Team2;
            s.characterSprites = characters;
            s.characterNames = characterNames;

            s.slots = new PlayerSlotView[4];
            TeamColumn(root, "Team1", "1팀 · 왼쪽 배", 24, Team1, s.slots, 0);
            TeamColumn(root, "Team2", "2팀 · 오른쪽 배", 1006, Team2, s.slots, 2);

            var grid = At(Node(root, "CharacterGrid"), 298, 108, 684, 492);
            s.cards = new CharacterCardView[CharacterCount];
            for (int i = 0; i < CharacterCount; i++)
            {
                int col = i % 4, row = i / 4; // 시트와 같은 배열: 윗줄 1~4, 아랫줄 5~8
                s.cards[i] = CharacterCard(grid, i, col * 174, row * 250, 162, 238);
            }
            Label(root, "Hint", "캐릭터를 누르면 차례인 사람에게 도장이 쾅!", 0, 604, 1280, 24, 15, Hex("1D4468"));

            s.mapButton = Btn(root, "MapButton", "", 440, 638, 400, 62, Style.Primary, 24);
            s.mapButtonLabel = Fill(Label(s.mapButton.transform, "Label", "맵 선택하기 (0/4명 선택)", 0, 0, 400, 62, 24, White, TextAlignmentOptions.Center, Headline));
            return s;
        }

        private static void TeamColumn(Transform root, string name, string title, float x, Color team, PlayerSlotView[] slots, int first)
        {
            var column = At(Node(root, name), x, 108, 250, 492);
            Label(column, "Header", title, 0, 0, 250, 30, 18, team, TextAlignmentOptions.Center, Headline);
            for (int k = 0; k < 2; k++) slots[first + k] = PlayerSlot(column, first + k, 0, 38 + k * 228, team);
        }

        private static PlayerSlotView PlayerSlot(Transform parent, int player, float x, float y, Color team)
        {
            var frame = Panel(parent, "Slot" + (player + 1) + "P", x, y, 250, 214, White, 20f);
            frame.raycastTarget = true;
            var view = frame.gameObject.AddComponent<PlayerSlotView>();
            view.button = frame.gameObject.AddComponent<Button>();
            view.button.targetGraphic = frame;
            view.frame = frame;
            view.playerLabel = Label(frame.transform, "PlayerLabel", (player + 1) + "P", 16, 10, 80, 32, 26, team, TextAlignmentOptions.MidlineLeft, Headline);
            var badge = Panel(frame.transform, "TurnBadge", 170, 14, 64, 28, Orange, 14f);
            Fill(Label(badge.transform, "Label", "차례", 0, 0, 64, 28, 15, White, TextAlignmentOptions.Center, BodyBold));
            view.turnBadge = badge.gameObject;
            Circle(frame.transform, "PortraitBack", 70, 44, 110, Alpha(team, .12f));
            view.portrait = Img(frame.transform, "Portrait", 60, 40, 130, 118, null, White, true);
            view.nameLabel = Label(frame.transform, "Name", "기다리는 중", 10, 160, 230, 28, 19, Navy, TextAlignmentOptions.Center, Headline);
            view.hintLabel = Label(frame.transform, "Hint", "", 10, 188, 230, 20, 13, Gray);
            return view;
        }

        private static CharacterCardView CharacterCard(Transform parent, int index, float x, float y, float w, float h)
        {
            var frame = Panel(parent, "Character" + (index + 1), x, y, w, h, White, 18f);
            frame.raycastTarget = true;
            var view = frame.gameObject.AddComponent<CharacterCardView>();
            view.button = frame.gameObject.AddComponent<Button>();
            view.button.targetGraphic = frame;
            var colors = view.button.colors;
            colors.highlightedColor = Hex("FFF1DE");
            view.button.colors = colors;
            view.frame = frame;
            // 시트 배경색과 같은 크림색 바탕 위에 그림 (세로 카드: 그림 위, 이름 아래)
            Panel(frame.transform, "PortraitBack", 10, 10, w - 20, w - 20, Hex("F6EFE6"), 14f);
            view.portrait = Img(frame.transform, "Portrait", 12, 12, w - 24, w - 24, characters[index], White, true);
            view.nameLabel = Label(frame.transform, "Name", characterNames[index], 6, w - 2, w - 12, 34, 19, Navy, TextAlignmentOptions.Center, Headline);
            Label(frame.transform, "No", "No." + (index + 1), 6, w + 30, w - 12, 22, 13, Gray, TextAlignmentOptions.Center);

            // "nP 선택함" 도장 — 캐릭터 그림 위에 비스듬히
            var stamp = Mid(Node(frame.transform, "Stamp"), 0, (h - w) * .5f + 4f, 112, 112);
            stamp.gameObject.AddComponent<CanvasGroup>();
            stamp.localRotation = Quaternion.Euler(0, 0, -14f);
            var ring = Img(stamp, "Ring", 0, 0, 112, 112, RingSprite, Alpha(Red, .92f));
            Stretch(ring.rectTransform);
            var inner = Img(stamp, "InnerRing", 0, 0, 94, 94, RingSprite, Alpha(Red, .8f));
            Mid(inner.rectTransform, 0, 0, 94, 94);
            view.stampLabel = Fill(Label(stamp, "Label", "1P\n선택함", 0, 0, 112, 112, 21, Red, TextAlignmentOptions.Center, Headline));
            view.stampLabel.lineSpacing = -18f;
            view.stamp = stamp;
            stamp.gameObject.SetActive(false);
            return view;
        }

        // ───────────────────────── 05 맵 선택 ─────────────────────────

        private static FlowScreen BuildMapSelect(Transform canvas)
        {
            MapSelectScreen s;
            var root = NewScreen(canvas, "05_MapSelect", out s).transform;
            Background(root, Hex("E3F4FF"), Hex("BFE3FA"));
            if (logo) Img(root, "Logo", 24, 14, 150, 76, logo, White, true);
            Title(root, "오늘은 어디로 떠날까요?", 22);
            Label(root, "Subtitle", "마음에 드는 땅을 골라 주세요", 0, 68, 1280, 26, 17, Hex("1D4468"));

            var teams = Panel(root, "Teams", 916, 24, 284, 44, White, 22f).transform;
            Label(teams, "Team1", "1팀 (1P·2P)", 10, 0, 112, 44, 15, Team1, TextAlignmentOptions.Center, BodyBold);
            Label(teams, "Vs", "vs", 122, 0, 40, 44, 15, Gray, TextAlignmentOptions.Center, Headline);
            Label(teams, "Team2", "2팀 (3P·4P)", 162, 0, 112, 44, 15, Team2, TextAlignmentOptions.Center, BodyBold);
            s.settingsButton = IconBtn(root, "SettingsButton", 1210, 24, 44, iconGear, "설정");

            // 강 (고를 수 있음)
            Panel(root, "RiverSelected", 144, 112, 482, 412, Orange, 28f);
            s.riverCard = Btn(root, "RiverCard", "", 150, 118, 470, 400, Style.Light, 20, 24);
            var river = s.riverCard.transform;
            var art = Panel(river, "Art", 20, 20, 430, 290, Hex("7ED3A0"), Hex("2E9E5B"), 18f).transform;
            Circle(art, "Island", 95, 40, 240, Alpha(Hex("A7E3B5"), .9f));
            Panel(art, "River", 190, 0, 50, 290, Hex("5BC0EB"), Hex("2E86C1"), 25f);
            Panel(art, "Boat", 196, 170, 38, 60, Hex("8B5A2B"), 14f);
            Panel(art, "Caption", 70, 248, 290, 32, Alpha(White, .85f), 16f);
            Label(art, "CaptionText", "강 섬 (폭포·숲·나룻배)", 70, 248, 290, 32, 15, Navy, TextAlignmentOptions.Center, BodyBold);
            Label(river, "Name", "강  ›", 20, 322, 430, 56, 32, Navy, TextAlignmentOptions.Center, Headline);

            // 사막 (잠김)
            s.desertCard = Btn(root, "DesertCard", "", 660, 118, 470, 400, Style.Light, 20, 24);
            var desert = s.desertCard.transform;
            var sand = Panel(desert, "Art", 20, 20, 430, 290, Hex("F6D58E"), Hex("E0A84A"), 18f).transform;
            Panel(sand, "Pyramid", 150, 120, 130, 110, Hex("C98A3A"), 10f);
            Panel(sand, "Cactus", 330, 150, 26, 90, Hex("5C9E4A"), 13f);
            Panel(sand, "Caption", 50, 248, 330, 32, Alpha(White, .85f), 16f);
            Label(sand, "CaptionText", "사막 섬 (피라미드·선인장·양탄자)", 50, 248, 330, 32, 15, Navy, TextAlignmentOptions.Center, BodyBold);
            Label(desert, "Name", "사막", 20, 322, 430, 56, 32, Navy, TextAlignmentOptions.Center, Headline);
            var shade = Panel(desert, "LockedShade", 0, 0, 470, 400, Alpha(Hex("111827"), .62f), 24f).transform;
            Padlock(shade, 185, 92);
            Label(shade, "Locked", "잠김", 0, 214, 470, 44, 30, White, TextAlignmentOptions.Center, Headline);
            Label(shade, "Soon", "곧 열려요", 0, 258, 470, 28, 18, Alpha(White, .85f));

            s.backButton = Btn(root, "BackButton", "← 캐릭터 다시 고르기", 150, 532, 240, 40, Style.Ghost, 17);

            var bar = Panel(root, "BottomBar", 24, 592, 1232, 108, Alpha(White, .95f), 22f).transform;
            Label(bar, "MapCaption", "선택한 맵", 36, 18, 180, 22, 14, Gray, TextAlignmentOptions.MidlineLeft);
            s.selectedMapLabel = Label(bar, "MapValue", "강", 36, 44, 180, 44, 30, Navy, TextAlignmentOptions.MidlineLeft, Headline);
            Box(bar, "Sep1", 230, 24, 2, 60, Line);
            Label(bar, "BestCaption", "1위 기록", 262, 18, 200, 22, 14, Gray, TextAlignmentOptions.MidlineLeft);
            s.bestRecordLabel = Label(bar, "BestValue", "01:38.12", 262, 44, 200, 44, 28, Navy, TextAlignmentOptions.MidlineLeft, Headline);
            Box(bar, "Sep2", 476, 24, 2, 60, Line);
            Label(bar, "CourseCaption", "코스 길이", 508, 18, 200, 22, 14, Gray, TextAlignmentOptions.MidlineLeft);
            s.courseLabel = Label(bar, "CourseValue", "약 2분", 508, 44, 200, 44, 28, Navy, TextAlignmentOptions.MidlineLeft, Headline);
            s.startButton = Btn(bar, "StartButton", "게임 시작하기  ▶", 912, 20, 296, 68, Style.Primary, 26);
            return s;
        }

        private static void Padlock(Transform parent, float x, float y)
        {
            var shackle = Img(parent, "Shackle", x + 16, y, 68, 68, RingSprite, White);
            shackle.color = White;
            Panel(parent, "Body", x, y + 40, 100, 80, White, 14f);
            Circle(parent, "KeyHole", x + 41, y + 64, 18, Hex("374151"));
            Box(parent, "KeySlot", x + 47, y + 76, 6, 22, Hex("374151"));
        }

        // ───────────────────────── 06 카메라·모션 연결 확인 ─────────────────────────

        private static FlowScreen BuildMotionCheck(Transform canvas)
        {
            MotionCheckScreen s;
            var root = NewScreen(canvas, "06_MotionCheck", out s).transform;
            var sc = Stretch(Node(root, "Scenery (2D only)"));
            s.scenery = sc.gameObject;
            Background(sc, Hex("3AA6DD"), Hex("125E8C"));
            Box(sc, "BankLeft", 0, 0, 120, 720, Alpha(Hex("2E9E5B"), .7f));
            Box(sc, "BankRight", 1160, 0, 120, 720, Alpha(Hex("2E9E5B"), .7f));
            Panel(sc, "Boat1", 430, 540, 120, 150, Hex("8B5A2B"), 40f);
            Panel(sc, "Boat2", 730, 540, 120, 150, Hex("8B5A2B"), 40f);
            Box(sc, "StartLine", 120, 520, 1040, 6, Alpha(White, .8f));

            var header = Panel(root, "Header", 24, 20, 380, 46, Alpha(White, .95f), 23f).transform;
            s.headerLabel = Fill(Label(header, "Label", "강  ·  연결 확인 0 / 2팀", 0, 0, 380, 46, 18, Navy, TextAlignmentOptions.Center, Headline));

            var status = Panel(root, "TeamStatus", 896, 20, 360, 132, Alpha(White, .95f), 18f).transform;
            Label(status, "Title", "팀별 연결 상태", 20, 10, 320, 28, 16, Navy, TextAlignmentOptions.MidlineLeft, Headline);
            s.teamStatusChips = new Graphic[2];
            s.teamStatusLabels = new TMP_Text[2];
            for (int t = 0; t < 2; t++)
            {
                s.teamStatusChips[t] = Circle(status, "Chip" + (t + 1), 20, 50 + t * 38, 18, Red);
                s.teamStatusLabels[t] = Label(status, "Label" + (t + 1), "", 48, 42 + t * 38, 300, 34, 16, Hex("27272A"), TextAlignmentOptions.MidlineLeft, BodyBold);
            }

            var prompt = Panel(root, "Prompt", 290, 140, 700, 346, Alpha(White, .95f), 24f);
            s.promptGroup = prompt.gameObject;
            var p = prompt.transform;
            Label(p, "Title", "카메라와 모션 연결을 확인할게요", 0, 20, 700, 30, 19, Hex("1D4468"), TextAlignmentOptions.Center, BodyBold);
            Label(p, "Big", "원을 그려 주세요", 0, 54, 700, 60, 42, Navy, TextAlignmentOptions.Center, Headline);
            Label(p, "Desc", "두 팔을 크게 돌려 원을 그리면 팔과 상반신이 화면 안에 있는지 확인해요", 40, 116, 620, 46, 16, Gray);
            s.playerButtons = new Button[4];
            s.playerChips = new Graphic[4];
            s.playerLabels = new TMP_Text[4];
            for (int i = 0; i < 4; i++)
            {
                float x = 40 + (i % 2) * 320, y = 176 + (i / 2) * 64;
                var b = Btn(p, "Player" + (i + 1), "", x, y, 300, 54, Style.Light, 16, 14);
                s.playerButtons[i] = b;
                s.playerChips[i] = Circle(b.transform, "Chip", 16, 15, 24, Red);
                s.playerLabels[i] = Label(b.transform, "Label", (i + 1) + "P  원을 그려 주세요", 52, 0, 240, 54, 18, Navy, TextAlignmentOptions.MidlineLeft, BodyBold);
            }
            Label(p, "SandboxHint", "샌드박스: 숫자 1~4 키 또는 칸을 누르면 그 사람이 완료돼요", 0, 308, 700, 24, 14, Alpha(Gray, .9f));

            var done = Panel(root, "AllDone", 390, 270, 500, 110, Green, Hex("23824A"), 26f);
            Fill(Label(done.transform, "Label", "모든 팀 확인 완료!", 0, 0, 500, 110, 40, White, TextAlignmentOptions.Center, Headline));
            s.allDoneBanner = done.gameObject;
            done.gameObject.SetActive(false);

            s.countdownLabel = Label(root, "Countdown", "3", 340, 170, 600, 300, 200, Orange, TextAlignmentOptions.Center, Headline);
            s.countdownLabel.rectTransform.pivot = new Vector2(.5f, .5f);
            s.countdownLabel.rectTransform.anchoredPosition = new Vector2(640, -320);
            s.countdownLabel.gameObject.SetActive(false);

            var camCard = Panel(root, "CameraCard", 896, 456, 360, 248, NavyDeep, 18f).transform;
            Webcam(camCard, 8, 8, 344, 194, "카메라가 연결되지 않았어요\n카메라 권한을 허용하고 켜 주세요");
            var guide = Img(camCard, "CircleGuide", 120, 45, 120, 120, RingSprite, Alpha(White, .45f));
            guide.raycastTarget = false;
            s.cameraToggle = Btn(camCard, "CameraToggle", "", 8, 208, 344, 34, Style.Dark, 15, 10);
            s.cameraToggleLabel = Fill(Label(s.cameraToggle.transform, "Label", "카메라 끄기", 0, 0, 344, 34, 15, White, TextAlignmentOptions.Center, BodyBold));
            s.backButton = Btn(root, "BackButton", "← 맵 다시 고르기", 24, 648, 250, 44, Style.Light, 18);
            return s;
        }

        private static WebcamView Webcam(Transform parent, float x, float y, float w, float h, string offline)
        {
            var frame = Panel(parent, "Webcam", x, y, w, h, Hex("1F2937"), 12f);
            frame.gameObject.AddComponent<RectMask2D>();
            var view = frame.gameObject.AddComponent<WebcamView>();
            var raw = At(Node(frame.transform, "Feed"), 0, 0, w, h).gameObject.AddComponent<RawImage>();
            Stretch(raw.rectTransform);
            raw.raycastTarget = false;
            view.target = raw;
            view.offlineNotice = Fill(Label(frame.transform, "Offline", offline, 0, 0, w, h, 15, Alpha(White, .8f))).gameObject;
            return view;
        }

        // ───────────────────────── 07 게임 플레이 ─────────────────────────

        private static FlowScreen BuildRace(Transform canvas)
        {
            RaceScreen s;
            var go = NewScreen(canvas, "07_Race", out s);
            var root = go.transform;
            s.characterSprites = characters;
            s.teams = new[] { RaceHalf(root, 0, 0), RaceHalf(root, 1, 642) };
            Box(root, "Divider", 638, 0, 4, 720, White);

            // 가운데 위 진행 바 (출발 → 집)
            var bar = At(Node(root, "Progress"), 340, 18, 600, 48);
            Label(bar, "Start", "출발", -46, 10, 42, 24, 14, White, TextAlignmentOptions.MidlineRight, BodyBold);
            Label(bar, "Home", "집", 604, 10, 42, 24, 14, White, TextAlignmentOptions.MidlineLeft, BodyBold);
            var track = Panel(bar, "Track", 0, 16, 600, 14, Alpha(White, .85f), 7f);
            for (int i = 1; i < 8; i++) Box(track.transform, "Checkpoint" + i, i * 75 - 1, 0, 2, 14, Alpha(Navy, .35f));
            s.progressTrack = track.rectTransform;
            s.progressMarkers = new RectTransform[2];
            string[] marks = { "너", "나" };
            Color[] colors = { Team1, Team2 };
            for (int t = 0; t < 2; t++)
            {
                var marker = Mid(Node(track.transform, "Marker" + (t + 1)), -300, 0, 32, 32);
                var dot = Img(marker, "Dot", 0, 0, 32, 32, CircleSprite, colors[t]);
                Stretch(dot.rectTransform);
                Fill(Label(marker, "Label", marks[t], 0, 0, 32, 32, 15, White, TextAlignmentOptions.Center, Headline));
                s.progressMarkers[t] = marker;
            }

            var pill = Panel(root, "PhotoPill", 500, 70, 280, 38, White, 19f);
            Fill(Label(pill.transform, "Label", "찰칵! 사진 찍는 구간", 0, 0, 280, 38, 17, Navy, TextAlignmentOptions.Center, Headline));
            s.photoPill = pill.gameObject;
            pill.gameObject.SetActive(false);

            var timer = Panel(root, "Timer", 540, 664, 200, 42, Alpha(NavyDeep, .85f), 21f);
            s.timerLabel = Fill(Label(timer.transform, "Label", "00:00:00", 0, 0, 200, 42, 24, White, TextAlignmentOptions.Center, Headline));
            Label(root, "KeyHint", "샌드박스 키  1P Q · 2P W · 3P O · 4P P   |   SOS A · L   |   B 2팀 자동 젓기   |   End 결승 직전", 260, 630, 760, 26, 13, Alpha(White, .85f));

            s.finishBanner = Label(root, "FinishBanner", "2팀 우승!", 240, 280, 800, 110, 72, Hex("FFE08A"), TextAlignmentOptions.Center, Headline);
            s.finishBanner.gameObject.SetActive(false);

            s.flash = Box(root, "Flash", 0, 0, 1280, 720, White);
            s.flash.gameObject.SetActive(false);

            var keys = go.AddComponent<RaceKeyboardInput>();
            keys.race = s;
            return s;
        }

        private static RaceTeamView RaceHalf(Transform root, int team, float x)
        {
            bool left = team == 0;
            Color color = left ? Team1 : Team2;
            var half = Panel(root, left ? "Team1Half" : "Team2Half", x, 0, 638, 720, Hex("5BC0EB"), Hex("1D6FA5"), 0f);
            half.gameObject.AddComponent<RectMask2D>();
            var view = half.gameObject.AddComponent<RaceTeamView>();
            view.background = half;
            var h = half.transform;

            // 2D 모드 전용 가짜 배경 (실제 강 맵이 켜지면 통째로 꺼요)
            var sc = Stretch(Node(h, "Scenery (2D only)"));
            view.scenery = sc.gameObject;

            // 물결 (위에서 아래로 흘러가요)
            var stripes = new List<RectTransform>();
            for (int i = 0; i < 9; i++)
            {
                var stripe = Img(sc, "Wave" + i, 0, 0, 120 + (i * 37) % 90, 5, White1, Alpha(White, .22f));
                Mid(stripe.rectTransform, ((i * 151) % 420) - 210, 360 - i * 80, stripe.rectTransform.sizeDelta.x, 5);
                stripes.Add(stripe.rectTransform);
            }
            view.waterStripes = stripes.ToArray();
            view.stripeSpan = 720;
            Box(sc, "BankLeft", 0, 0, 56, 720, Hex("3E8E4F"));
            Box(sc, "BankRight", 582, 0, 56, 720, Hex("3E8E4F"));

            // 배 (뒤에서 본 모습) + 두 사람 + 양쪽 노
            var boat = Mid(Node(sc, "Boat"), 0, 0, 300, 220);
            view.boat = boat;
            view.oars = new RectTransform[2];
            for (int side = 0; side < 2; side++)
            {
                var oar = Mid(Node(boat, side == 0 ? "OarLeft" : "OarRight"), side == 0 ? -70 : 70, -30, 120, 12);
                oar.pivot = new Vector2(side == 0 ? 1f : 0f, .5f);
                var stick = Img(oar, "Stick", 0, 0, 120, 12, White1, Hex("6B4423"));
                Stretch(stick.rectTransform);
                Img(oar, "Paddle", side == 0 ? 0 : 88, -4, 32, 20, White1, Hex("A0522D"));
                view.oars[side] = oar;
            }
            var hull = Panel(boat, "Hull", 0, 0, 220, 100, Hex("A0522D"), Hex("6B3A1E"), 40f);
            Mid(hull.rectTransform, 0, -60, 220, 100);
            view.rowers = new Image[2];
            for (int side = 0; side < 2; side++)
            {
                var back = Img(boat, "Seat" + (side + 1), 0, 0, 92, 92, CircleSprite, White);
                Mid(back.rectTransform, side == 0 ? -52 : 52, 30, 92, 92);
                var ring = Img(boat, "SeatRing" + (side + 1), 0, 0, 96, 96, RingSprite, color);
                Mid(ring.rectTransform, side == 0 ? -52 : 52, 30, 96, 96);
                var face = Img(boat, "Rower" + (side + 1), 0, 0, 84, 84, characters[side + team * 2], White, true);
                Mid(face.rectTransform, side == 0 ? -52 : 52, 30, 84, 84);
                view.rowers[side] = face;
                var tag = Label(boat, "Tag" + (side + 1), (team * 2 + side + 1) + "P", 0, 0, 44, 22, 14, White, TextAlignmentOptions.Center, Headline);
                Mid(tag.rectTransform, side == 0 ? -52 : 52, -22, 44, 22);
            }

            // 부스터 MAX 때 속도선
            var lines = Node(sc, "SpeedLines");
            Stretch(lines);
            for (int i = 0; i < 6; i++)
                Box(lines, "Line" + i, 90 + i * 85, 150 + (i % 3) * 40, 4, 120, Alpha(White, .55f));
            lines.gameObject.SetActive(false);

            // 순위 (바깥 위 구석)
            view.rankLabel = Label(h, "Rank", left ? "1st" : "2nd", left ? 70 : 418, 8, 150, 72, 58, White,
                left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight, Headline);
            view.rankLabel.fontStyle = FontStyles.Italic;

            // 아이템 3칸
            view.itemSlots = new Button[3];
            view.itemLabels = new TMP_Text[3];
            for (int i = 0; i < 3; i++)
            {
                float ix = left ? 70 + i * 86 : 638 - 70 - 78 - i * 86;
                var slot = Btn(h, "Item" + (i + 1), "", ix, 88, 78, 48, Style.Light, 14, 10);
                view.itemSlots[i] = slot;
                view.itemLabels[i] = Fill(Label(slot.transform, "Label", "아이템", 0, 0, 78, 48, 15, Navy, TextAlignmentOptions.Center, BodyBold));
            }

            // 부스터 게이지 + SOS (카메라 바로 위, 양쪽 대칭)
            float gx = left ? 70 : 638 - 70 - 128;
            float sosX = left ? 208 : 638 - 208 - 68;
            view.gauge = Gauge(h, gx, 400, lines.gameObject);
            view.gauge.caption = Label(h, "GaugeCaption", "부스터 콤보 0/10", left ? 70 : 638 - 70 - 300, 506, 300, 26, 16, White,
                left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight, Headline);
            view.sosButton = Btn(h, "SosButton", "SOS", sosX, 428, 68, 68, Style.Danger, 20, 34);

            // 팀 카메라
            var camX = left ? 70 : 638 - 70 - 200;
            view.cam = Webcam(h, camX, 540, 200, 156, (left ? "1팀" : "2팀") + " 카메라");

            view.callout = Label(h, "Callout", "", 69, 220, 500, 50, 30, Hex("FFE08A"), TextAlignmentOptions.Center, Headline);
            view.callout.gameObject.SetActive(false);
            return view;
        }

        private static BoosterGaugeView Gauge(Transform parent, float x, float y, GameObject speedLines)
        {
            var rt = At(Node(parent, "BoosterGauge"), x, y, 128, 100);
            var gauge = rt.gameObject.AddComponent<BoosterGaugeView>();
            var glow = Img(rt, "Glow", -16, -10, 160, 130, CircleSprite, Alpha(White, .5f));
            glow.gameObject.SetActive(false);
            gauge.glow = glow;
            Panel(rt, "Back", 0, 0, 128, 100, Alpha(NavyDeep, .55f), 18f);
            gauge.segments = new Image[10];
            const float radius = 46f;
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.Lerp(180f, 0f, (i + .5f) / 10f) * Mathf.Deg2Rad;
                var seg = Img(rt, "Seg" + (i + 1), 0, 0, 20, 10, White1, Hex("E4E4E7"));
                var sr = seg.rectTransform;
                sr.anchorMin = sr.anchorMax = new Vector2(.5f, 0f);
                sr.pivot = new Vector2(.5f, .5f);
                sr.anchoredPosition = new Vector2(Mathf.Cos(a) * radius, 22f + Mathf.Sin(a) * radius);
                sr.localRotation = Quaternion.Euler(0, 0, a * Mathf.Rad2Deg - 90f);
                gauge.segments[i] = seg;
            }
            gauge.valueLabel = Label(rt, "Value", "0", 24, 44, 80, 40, 26, White, TextAlignmentOptions.Center, Headline);
            gauge.speedLines = speedLines;
            return gauge;
        }

        // ───────────────────────── 08 결과 ─────────────────────────

        private static FlowScreen BuildResult(Transform canvas)
        {
            ResultScreen s;
            var root = NewScreen(canvas, "08_Result", out s).transform;
            var sc = Stretch(Node(root, "Scenery (2D only)"));
            s.scenery = sc.gameObject;
            Background(sc, Hex("8ED8F5"), Hex("2A8CC4"));
            Circle(sc, "Sun", 1090, -60, 220, Alpha(Hex("FFE08A"), .6f));
            Panel(sc, "Sand", -40, 610, 1360, 160, Hex("F6D58E"), Hex("E8B964"), 80f);
            Panel(sc, "House", 1120, 540, 110, 90, Hex("FFF6E6"), 8f);
            Box(sc, "Roof", 1110, 524, 130, 22, Hex("C0392B"));

            Label(root, "Header", "모두 집에 도착했어요!", 0, 20, 1280, 50, 34, White, TextAlignmentOptions.Center, Headline);

            var win = Panel(root, "WinnerCard", 60, 88, 540, 196, Cream, CreamDeep, 22f).transform;
            var medal = Circle(win, "Medal", 30, 38, 120, Hex("F5C542"));
            Fill(Label(medal.transform, "Label", "우승", 0, 0, 120, 120, 30, Hex("7A4B00"), TextAlignmentOptions.Center, Headline));
            s.winnerTeamLabel = Label(win, "WinnerTeam", "2팀", 180, 36, 340, 84, 66, Navy, TextAlignmentOptions.MidlineLeft, Headline);
            s.winnerTimeLabel = Label(win, "WinnerTime", "완주 01:38.12", 180, 122, 340, 36, 22, Hex("1D4468"), TextAlignmentOptions.MidlineLeft, BodyBold);

            var rank = Panel(root, "RankPanel", 60, 300, 540, 176, Alpha(White, .92f), 20f).transform;
            Label(rank, "Title", "이번 판 순위", 24, 12, 300, 30, 18, Navy, TextAlignmentOptions.MidlineLeft, Headline);
            s.rankTeamLabels = new TMP_Text[2];
            s.rankTimeLabels = new TMP_Text[2];
            for (int i = 0; i < 2; i++)
            {
                float ry = 52 + i * 60;
                var row = Panel(rank, "Row" + (i + 1), 16, ry, 508, 52, i == 0 ? Hex("1D4468") : Hex("F1F5F9"), 12f).transform;
                Color ink = i == 0 ? White : Navy;
                Label(row, "No", (i + 1).ToString(), 12, 0, 40, 52, 24, ink, TextAlignmentOptions.Center, Headline);
                s.rankTeamLabels[i] = Label(row, "Team", i == 0 ? "2팀 (3P·4P)" : "1팀 (1P·2P)", 60, 0, 260, 52, 19, ink, TextAlignmentOptions.MidlineLeft, BodyBold);
                s.rankTimeLabels[i] = Label(row, "Time", i == 0 ? "01:38.12" : "01:42.36", 320, 0, 172, 52, 22, ink, TextAlignmentOptions.MidlineRight, Headline);
            }

            var chem = Panel(root, "Chemistry", 60, 490, 540, 92, Alpha(White, .92f), 20f).transform;
            s.chemistryLabel = Label(chem, "Label", "1팀 케미  “눈빛만 봐도 통하는 사이!”\n2팀 케미  “조금만 더 맞추면 완벽해요!”", 24, 0, 492, 92, 17, Navy, TextAlignmentOptions.MidlineLeft, BodyBold);

            // 사진 (폴라로이드)
            var polaroid = Panel(root, "Polaroid", 700, 88, 480, 420, White, 10f).transform;
            var photoBack = Box(polaroid, "PhotoBack", 20, 20, 440, 248, Hex("1F2937"));
            var raw = At(Node(photoBack.transform, "Photo"), 0, 0, 440, 248).gameObject.AddComponent<RawImage>();
            Stretch(raw.rectTransform);
            raw.raycastTarget = false;
            s.photo = raw;
            s.noPhoto = Fill(Label(photoBack.transform, "NoPhoto", "찍힌 사진이 없어요", 0, 0, 440, 248, 18, Alpha(White, .7f))).gameObject;
            s.photoCaption = Label(polaroid, "Caption", "찰칵! [구간 이름]", 20, 278, 440, 34, 22, Navy, TextAlignmentOptions.Center, Headline);
            s.photoMeta = Label(polaroid, "Meta", "[맵 이름] · [구간 이름] 통과!", 20, 314, 440, 24, 14, Gray);
            s.prevButton = Btn(polaroid, "PrevButton", "‹", 20, 356, 64, 46, Style.Light, 28, 10);
            s.pageLabel = Label(polaroid, "Page", "1 / 2장", 180, 356, 120, 46, 18, Navy, TextAlignmentOptions.Center, BodyBold);
            s.nextButton = Btn(polaroid, "NextButton", "›", 396, 356, 64, 46, Style.Light, 28, 10);

            s.downloadButton = Btn(root, "DownloadButton", "사진 다운로드", 700, 520, 480, 58, Style.Primary, 22);
            Label(root, "DownloadNote", "이 화면을 나가면 사진이 사라져요", 700, 580, 480, 26, 15, Hex("0B2236"), TextAlignmentOptions.Center, BodyBold);

            s.retryButton = Btn(root, "RetryButton", "다시하기", 410, 636, 220, 60, Style.Dark, 22);
            s.homeButton = Btn(root, "HomeButton", "처음으로", 650, 636, 220, 60, Style.Light, 22);
            return s;
        }
    }
}
