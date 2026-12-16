using System;
using Noddsay.StartScreen;
using Noddsay.StartScreen.Editor;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using StartUI = Noddsay.StartScreen.Editor.StartScreenUIBuilder;

namespace Noddsay.Entry.Editor
{
    // Builds the 00 splash, 02 login, 02-1 signup and 03 team name screens over the StartScreen_River title.
    public static class EntryUIBuilder
    {
        private const string RootName = "Entry Screens";
        private static readonly Color Yellow = new Color(1f, .93f, .17f);
        private static readonly Color Amber = new Color(1f, .67f, .025f);
        private static readonly Color Edge = new Color(.12f, .23f, .27f);
        private static readonly Color Muted = new Color(.25f, .31f, .36f);
        private static readonly Color Teal = new Color(.05f, .62f, .7f);
        private static readonly Color Error = new Color(.72f, .15f, .08f);

        [MenuItem("noddsay/01 Entry/Build Entry Screens")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play mode before building the entry screens.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != StartScreenSceneBuilder.ScenePath) throw new InvalidOperationException("Open StartScreen_River first.");
            StartUI.PrepareFonts();
            StartScreenMenu menu = UnityEngine.Object.FindAnyObjectByType<StartScreenMenu>(FindObjectsInactive.Include);
            if (!menu) throw new InvalidOperationException("StartScreen UI is missing. Build the start screen first.");

            // Rebuilding replaces the previous entry screens instead of stacking a second copy.
            Transform parent = menu.mainMenu.transform.parent;
            Transform old = parent.Find(RootName);
            if (old) Undo.DestroyObjectImmediate(old.gameObject);

            RectTransform root = StartUI.FullRect(RootName, parent);
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Build entry screens");
            var flow = root.gameObject.AddComponent<EntryFlow>();
            flow.titleMenu = menu;
            flow.login = BuildLogin(root);
            flow.signup = BuildSignup(root);
            flow.teamName = BuildTeamName(root);
            flow.splash = BuildSplash(root);
            RouteStartButton(menu, flow);
            StartUI.EnsureEventSystem();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("NODDSAY_ENTRY_SCREENS_BUILT splash, login, signup, team name | " + scene.path);
        }

        private static SplashView BuildSplash(RectTransform root)
        {
            RectTransform splash = StartUI.FullRect("00 Splash", root);
            splash.gameObject.AddComponent<Image>().color = StartUI.Cream;
            var view = splash.gameObject.AddComponent<SplashView>();
            view.group = splash.gameObject.AddComponent<CanvasGroup>();

            RectTransform logo = StartUI.Rect("Logo", splash, new Vector2(0, 130), new Vector2(840, 426));
            Image logoImage = logo.gameObject.AddComponent<Image>();
            logoImage.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(StartScreenUIBuilder.LogoPath);
            logoImage.preserveAspect = true;
            logoImage.raycastTarget = false;

            RectTransform bar = StartUI.Rect("Progress Bar", splash, new Vector2(0, -150), new Vector2(620, 26));
            StartUI.Surface(bar, Edge, Edge, 13, false);
            RectTransform track = Inset(StartUI.FullRect("Track", bar), 3);
            StartUI.Surface(track, Color.white, Color.white, 10, false);
            view.progressFill = StartUI.FullRect("Fill", track);
            view.progressFill.anchorMax = new Vector2(0, 1);
            StartUI.Surface(view.progressFill, Teal, Teal, 10, false);
            view.progressLabel = StartUI.Label("Progress Label", splash, "불러오는 중… 0%", new Vector2(0, -200), new Vector2(500, 40), 24, Muted, false);

            TextMeshProUGUI team = StartUI.Label("Team Logo", splash, "SSAFY A206", Vector2.zero, new Vector2(300, 40), 22, Muted, true);
            team.rectTransform.anchorMin = team.rectTransform.anchorMax = new Vector2(.5f, 0);
            team.rectTransform.anchoredPosition = new Vector2(0, 56);
            return view;
        }

        private static LoginView BuildLogin(RectTransform root)
        {
            RectTransform panel = Panel("02 Login", root, new Vector2(760, 940), out RectTransform card);
            var view = panel.gameObject.AddComponent<LoginView>();
            StartUI.Label("Title", card, "로그인", new Vector2(0, 400), new Vector2(600, 60), 46, StartUI.Navy, true);
            StartUI.Label("Subtitle", card, "캐릭터 해금과 업적을 저장하려면 로그인해 주세요", new Vector2(0, 345), new Vector2(640, 40), 24, Muted, false);
            view.emailInput = Field(card, "Email", "이메일", "example@email.com", new Vector2(0, 240), 600, TMP_InputField.ContentType.EmailAddress);
            view.passwordInput = Field(card, "Password", "비밀번호", "비밀번호", new Vector2(0, 110), 600, TMP_InputField.ContentType.Password);
            view.keepLoginToggle = Check("Keep Login", card, "로그인 유지", new Vector2(-190, 30), 220);
            Button find = Link("Find Account", card, "아이디·비밀번호 찾기", new Vector2(185, 30), new Vector2(250, 48));
            Button login = StartUI.CreateButton("Login", card, "로그인", new Vector2(0, -60), new Vector2(600, 84), Yellow, Amber, 34);

            StartUI.Label("Social Divider", card, "간편 로그인", new Vector2(0, -145), new Vector2(200, 34), 21, Muted, false);
            Rule(card, new Vector2(-200, -145));
            Rule(card, new Vector2(200, -145));
            string[] providers = { "구글" };
            for (int i = 0; i < providers.Length; i++)
            {
                Button social = StartUI.CreateButton("Social " + providers[i], card, providers[i], new Vector2(0, -215),
                    new Vector2(190, 64), Color.white, new Color(.92f, .95f, .95f), 24);
                UnityEventTools.AddPersistentListener(social.onClick, view.SocialLogin);
            }
            StartUI.Label("No Account", card, "아직 계정이 없나요?", new Vector2(-70, -300), new Vector2(300, 40), 22, Muted, false);
            Button signup = Link("Open Signup", card, "회원가입", new Vector2(150, -300), new Vector2(160, 48));
            view.statusText = Status(card, new Vector2(0, -375), 640);
            Button back = BackButton(panel, "‹  처음으로");

            view.firstField = view.emailInput;
            UnityEventTools.AddPersistentListener(login.onClick, view.Submit);
            UnityEventTools.AddPersistentListener(view.passwordInput.onSubmit, new UnityAction<string>(view.SubmitFromField));
            UnityEventTools.AddPersistentListener(find.onClick, view.FindAccount);
            UnityEventTools.AddPersistentListener(signup.onClick, view.OpenSignup);
            UnityEventTools.AddPersistentListener(back.onClick, view.Back);
            panel.gameObject.SetActive(false);
            return view;
        }

        private static SignupView BuildSignup(RectTransform root)
        {
            RectTransform panel = Panel("02-1 Signup", root, new Vector2(1160, 960), out RectTransform card);
            var view = panel.gameObject.AddComponent<SignupView>();
            StartUI.Label("Title", card, "회원가입", new Vector2(0, 420), new Vector2(600, 60), 46, StartUI.Navy, true);
            StartUI.Label("Subtitle", card, "한 계정으로 로컬 4명이 해금 캐릭터를 공유해요", new Vector2(0, 368), new Vector2(700, 40), 24, Muted, false);

            const float left = -275, right = 275, width = 500;
            view.emailInput = Field(card, "Email", "이메일", "example@email.com", new Vector2(left, 255), width, TMP_InputField.ContentType.EmailAddress);
            Hint(card, "Email Hint", "로그인할 때 이 이메일을 써요", new Vector2(left, 200), width);
            view.teamInput = Field(card, "Team Name", "표시 이름", "예: 노디플레이어", new Vector2(right, 255), width, TMP_InputField.ContentType.Standard);
            view.teamInput.characterLimit = 80;
            view.teamHint = Hint(card, "Team Hint", "", new Vector2(right, 200), width);
            view.passwordInput = Field(card, "Password", "비밀번호", "비밀번호", new Vector2(left, 100), width, TMP_InputField.ContentType.Password);
            view.passwordHint = Hint(card, "Password Hint", "", new Vector2(left, 45), width);
            view.confirmInput = Field(card, "Password Confirm", "비밀번호 확인", "한 번 더 입력", new Vector2(right, 100), width, TMP_InputField.ContentType.Password);
            view.confirmHint = Hint(card, "Confirm Hint", "", new Vector2(right, 45), width);

            RectTransform agreements = StartUI.Rect("Agreements", card, new Vector2(0, -115), new Vector2(1050, 230));
            StartUI.Surface(agreements, Color.white, new Color(.97f, .98f, .98f), 20, false);
            view.termsToggle = Check("Terms", agreements, "[필수] 이용약관에 동의합니다", new Vector2(-50, 75), 900);
            view.privacyToggle = Check("Privacy", agreements, "[필수] 개인정보 수집·이용에 동의합니다", new Vector2(-50, 25), 900);
            view.ageToggle = Check("Age", agreements, "[필수] 만 14세 이상입니다", new Vector2(-50, -25), 900);
            Hint(agreements, "Camera Notice", "카메라·모션은 노트북에서 처리하고 사진은 결과 화면에서만 저장해요.", new Vector2(0, -78), 900);

            Button submit = StartUI.CreateButton("Signup", card, "가입하기", new Vector2(0, -305), new Vector2(600, 84), Yellow, Amber, 34);
            view.statusText = Status(card, new Vector2(0, -395), 900);
            Button back = BackButton(panel, "‹  로그인으로");

            view.firstField = view.emailInput;
            foreach (TMP_InputField input in new[] { view.teamInput, view.passwordInput, view.confirmInput })
                UnityEventTools.AddPersistentListener(input.onValueChanged, new UnityAction<string>(view.RefreshHints));
            UnityEventTools.AddPersistentListener(submit.onClick, view.Submit);
            UnityEventTools.AddPersistentListener(back.onClick, view.Back);
            panel.gameObject.SetActive(false);
            return view;
        }

        private static TeamNameView BuildTeamName(RectTransform root)
        {
            RectTransform panel = Panel("03 Team Name", root, new Vector2(860, 680), out RectTransform card);
            var view = panel.gameObject.AddComponent<TeamNameView>();
            RectTransform badge = StartUI.Rect("Signed In Badge", panel, Vector2.zero, new Vector2(360, 56));
            badge.anchorMin = badge.anchorMax = Vector2.one;
            badge.anchoredPosition = new Vector2(-210, -54);
            StartUI.Surface(badge, StartUI.Cream, new Color(.95f, .89f, .72f), 28, true);
            view.signedInBadge = StartUI.Label("Label", badge, "", Vector2.zero, new Vector2(330, 40), 22, StartUI.Navy, false);

            StartUI.Label("Title", card, "함께 플레이할 준비가 됐나요?", new Vector2(0, 250), new Vector2(700, 60), 44, StartUI.Navy, true);
            view.teamInput = Field(card, "Team Name", "로그인 계정", "", new Vector2(0, 130), 640, TMP_InputField.ContentType.Standard);
            view.teamInput.readOnly = true;
            StartUI.Label("Team Note", card, "이 계정의 해금 캐릭터를 1P~4P가 함께 사용해요", new Vector2(0, 60), new Vector2(640, 36), 22, Muted, false);
            Button next = StartUI.CreateButton("Next", card, "다음  ▶", new Vector2(0, -50), new Vector2(420, 92), Yellow, Amber, 36);
            Button logout = Link("Logout", card, "다른 계정으로 로그인", new Vector2(0, -155), new Vector2(300, 48));
            view.statusText = Status(card, new Vector2(0, -235), 700);
            Button back = BackButton(panel, "‹  처음으로");

            view.firstField = next;
            UnityEventTools.AddPersistentListener(next.onClick, view.Next);
            UnityEventTools.AddPersistentListener(logout.onClick, view.Logout);
            UnityEventTools.AddPersistentListener(back.onClick, view.Back);
            panel.gameObject.SetActive(false);
            return view;
        }

        // The title's start button now opens login instead of the river preview.
        private static void RouteStartButton(StartScreenMenu menu, EntryFlow flow)
        {
            Button start = menu.startButton;
            Undo.RecordObject(start, "Route start button to entry flow");
            for (int i = start.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                string method = start.onClick.GetPersistentMethodName(i);
                if (method == nameof(StartScreenMenu.BeginAdventure) || method == nameof(EntryFlow.StartGame))
                    UnityEventTools.RemovePersistentListener(start.onClick, i);
            }
            UnityEventTools.AddPersistentListener(start.onClick, flow.StartGame);
            EditorUtility.SetDirty(start);
        }

        private static RectTransform Panel(string name, RectTransform root, Vector2 cardSize, out RectTransform card)
        {
            RectTransform panel = StartUI.FullRect(name, root);
            panel.gameObject.AddComponent<Image>().color = new Color(.015f, .045f, .09f, .55f);
            card = StartUI.Rect("Card", panel, Vector2.zero, cardSize);
            StartUI.Surface(card, StartUI.Cream, new Color(.94f, .89f, .76f), 34, true);
            return panel;
        }

        private static Button BackButton(RectTransform panel, string text)
        {
            Button back = StartUI.CreateButton("Back", panel, text, Vector2.zero, new Vector2(250, 62), StartUI.Cream, new Color(.95f, .89f, .72f), 24);
            var rect = (RectTransform)back.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(162, -54);
            return back;
        }

        private static TMP_InputField Field(RectTransform card, string name, string caption, string placeholder, Vector2 pos, float width,
            TMP_InputField.ContentType type)
        {
            TextMeshProUGUI label = StartUI.Label(name + " Caption", card, caption, pos + new Vector2(0, 52), new Vector2(width, 34), 22, StartUI.Navy, true);
            label.alignment = TextAlignmentOptions.MidlineLeft;

            RectTransform rt = StartUI.Rect(name, card, pos, new Vector2(width, 68));
            StartUI.Surface(rt, Edge, Edge, 16, false);
            RectTransform face = Inset(StartUI.FullRect("Face", rt), 2);
            RoundedPanel faceGraphic = StartUI.Surface(face, Color.white, new Color(.97f, .98f, .98f), 14, false);
            RectTransform area = StartUI.FullRect("Text Area", face);
            area.offsetMin = new Vector2(20, 4);
            area.offsetMax = new Vector2(-20, -4);
            area.gameObject.AddComponent<RectMask2D>();
            TextMeshProUGUI hint = InputText("Placeholder", area, placeholder, new Color(Muted.r, Muted.g, Muted.b, .55f));
            TextMeshProUGUI text = InputText("Text", area, "", StartUI.Navy);

            var input = rt.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = faceGraphic;
            input.textViewport = area;
            input.textComponent = text;
            input.placeholder = hint;
            input.fontAsset = text.font;
            input.pointSize = 26;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.contentType = type;
            input.characterLimit = 128;
            input.customCaretColor = true;
            input.caretColor = StartUI.Navy;
            input.selectionColor = new Color(Teal.r, Teal.g, Teal.b, .35f);
            return input;
        }

        private static TextMeshProUGUI InputText(string name, RectTransform area, string text, Color color)
        {
            TextMeshProUGUI label = StartUI.Label(name, area, text, Vector2.zero, Vector2.zero, 26, color, false);
            RectTransform rt = label.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.extraPadding = false;
            return label;
        }

        private static Toggle Check(string name, Transform parent, string text, Vector2 pos, float width)
        {
            RectTransform rt = StartUI.Rect(name, parent, pos, new Vector2(width, 48));
            rt.gameObject.AddComponent<Image>().color = Color.clear;
            RectTransform box = StartUI.Rect("Box", rt, new Vector2(19 - width / 2, 0), new Vector2(38, 38));
            StartUI.Surface(box, Edge, Edge, 9, false);
            RectTransform face = Inset(StartUI.FullRect("Face", box), 2);
            RoundedPanel faceGraphic = StartUI.Surface(face, Color.white, Color.white, 7, false);
            RectTransform mark = StartUI.Rect("Checkmark", face, Vector2.zero, new Vector2(22, 22));
            RoundedPanel markGraphic = StartUI.Surface(mark, Teal, Teal, 5, false);
            TextMeshProUGUI label = StartUI.Label("Label", rt, text, new Vector2(30, 0), new Vector2(width - 60, 40), 23, StartUI.Navy, false);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            var toggle = rt.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = faceGraphic;
            toggle.graphic = markGraphic;
            toggle.isOn = false;
            return toggle;
        }

        private static Button Link(string name, Transform parent, string text, Vector2 pos, Vector2 size)
        {
            RectTransform rt = StartUI.Rect(name, parent, pos, size);
            rt.gameObject.AddComponent<Image>().color = Color.clear;
            TextMeshProUGUI label = StartUI.Label("Label", rt, "<u>" + text + "</u>", Vector2.zero, size, 22, StartUI.Navy, false);
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = label;
            return button;
        }

        private static TextMeshProUGUI Hint(Transform parent, string name, string text, Vector2 pos, float width)
        {
            TextMeshProUGUI hint = StartUI.Label(name, parent, text, pos, new Vector2(width, 30), 20, Muted, false);
            hint.alignment = TextAlignmentOptions.MidlineLeft;
            return hint;
        }

        private static TextMeshProUGUI Status(RectTransform card, Vector2 pos, float width) =>
            StartUI.Label("Status", card, "", pos, new Vector2(width, 56), 22, Error, false);

        private static void Rule(RectTransform card, Vector2 pos)
        {
            RectTransform rule = StartUI.Rect("Rule", card, pos, new Vector2(180, 2));
            StartUI.Surface(rule, new Color(.75f, .72f, .62f), new Color(.75f, .72f, .62f), 1, false);
        }

        private static RectTransform Inset(RectTransform rt, float amount)
        {
            rt.offsetMin = new Vector2(amount, amount);
            rt.offsetMax = new Vector2(-amount, -amount);
            return rt;
        }
    }
}
