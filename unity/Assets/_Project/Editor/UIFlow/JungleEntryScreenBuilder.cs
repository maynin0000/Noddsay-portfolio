using System;
using System.Linq;
using Noddsay.StartScreen;
using Noddsay.UI.Flow.Screens;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using static Noddsay.UI.Flow.Editor.UIFlowKit;

namespace Noddsay.UI.Flow.Editor
{
    /// <summary>Builds only the entry screens, preserving the other sandbox screens and settings.</summary>
    public static class JungleEntryScreenBuilder
    {
        private const string PrefabDir = Root + "/Prefabs/UI/Screens/";
        private static readonly Color Ink = Hex("13314D");
        private static readonly Color Paper = Hex("FFF9E9");
        private static readonly Color Muted = Hex("57737B");

        private static Transform SceneArt(Transform root, float shade)
        {
            var art = LoadSprite(GeneratedArt + "/TitleBackground.png");
            if (!art) throw new InvalidOperationException("TitleBackground.png is required for the jungle entry screens.");
            var image = Img(root, "Jungle Background", 0, 0, 1920, 1080, art, White);
            Mid(image.rectTransform, 0, 0, 1920, 1080);
            Background(root, Alpha(Hex("0C4051"), shade), Alpha(Hex("072F40"), shade + .12f));
            var content = Mid(Node(root, "Entry Layout"), 0, 0, 1280, 720);
            var layout = root.gameObject.AddComponent<EntryScreenLayout>();
            layout.content = content;
            layout.artwork = image.rectTransform;
            layout.artworkSize = art.rect.size;
            return content;
        }

        private static void Logo(Transform root, float x, float y, float w, float h)
        {
            var sprite = LoadSprite(Root + "/StartScreen/UI/Art/Logo-Final-Korean.png");
            if (!sprite) throw new InvalidOperationException("The existing final logo is missing.");
            Img(root, "Logo", x, y, w, h, sprite, White, true);
        }

        private static Transform Card(Transform parent, string name, float x, float y, float w, float h)
        {
            Panel(parent, name + " Shadow", x, y + 7, w, h, Alpha(Hex("082D3D"), .24f), 26);
            var border = Panel(parent, name, x, y, w, h, Alpha(White, .9f), 26);
            var fill = Panel(border.transform, "Paper", 0, 0, w, h, Paper, Hex("FFF1D7"), 24);
            Stretch(fill.rectTransform, 2, 2, 2, 2);
            return border.transform;
        }

        public static SplashScreen BuildSplash(Transform canvas)
        {
            SplashScreen screen;
            var root = NewScreen(canvas, "00_Splash", out screen).transform;
            var content = SceneArt(root, .30f);
            Logo(content, 340, 130, 600, 306);
            var card = Card(content, "Loading Card", 414, 462, 452, 96);
            screen.loadingLabel = Label(card, "LoadingLabel", "불러오는 중… 0%", 26, 16, 400, 26, 17, Ink,
                TextAlignmentOptions.Center, BodyBold);
            Panel(card, "Loading Track", 26, 56, 400, 14, Hex("D6E7DF"), 7);
            var clip = Panel(card, "Progress Clip", 26, 56, 400, 14, White, 7).rectTransform;
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var fill = Img(clip, "LoadingFill", 0, 0, 400, 14, White1, Hex("F8BD32"));
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
            fill.fillAmount = 0;
            screen.loadingFill = fill;
            screen.seconds = 2.2f;
            var team = Panel(content, "Team Badge", 562, 662, 156, 30, Alpha(Hex("08384A"), .52f), 15);
            Fill(Label(team.transform, "TeamLogo", "SSAFY A206", 0, 0, 156, 30, 13, Paper,
                TextAlignmentOptions.Center, BodyBold));
            return screen;
        }

        public static LoginScreen BuildLogin(Transform canvas)
        {
            LoginScreen screen;
            var root = NewScreen(canvas, "02_Login", out screen).transform;
            var content = SceneArt(root, .22f);
            Logo(content, 480, 0, 320, 156);
            screen.backButton = Btn(content, "BackButton", "‹  처음으로", 28, 26, 144, 42, Style.Light, 16, 21);
            var card = Card(content, "Login Card", 420, 156, 440, 538);
            Label(card, "Title", "로그인", 30, 18, 380, 42, 30, Ink, TextAlignmentOptions.Center, Headline);
            Label(card, "Subtitle", "계정에 로그인해 주세요", 30, 64, 380, 24, 15, Muted);
            Label(card, "IdLabel", "아이디", 30, 105, 380, 20, 14, Ink, TextAlignmentOptions.MidlineLeft, BodyBold);
            screen.idInput = Field(card, "IdInput", "아이디 또는 이메일", 30, 131, 380, 48);
            Label(card, "PasswordLabel", "비밀번호", 30, 190, 380, 20, 14, Ink, TextAlignmentOptions.MidlineLeft, BodyBold);
            screen.passwordInput = Field(card, "PasswordInput", "비밀번호", 30, 216, 380, 48, true);
            StyleField(screen.idInput);
            StyleField(screen.passwordInput);
            screen.keepToggle = Check(card, "KeepToggle", "로그인 유지", 30, 276, 164, 32, 14);
            screen.findButton = Btn(card, "FindButton", "아이디·비밀번호 찾기", 228, 276, 182, 32, Style.Ghost, 13);
            screen.loginButton = Btn(card, "LoginButton", "로그인", 30, 324, 380, 52, Style.Primary, 23, 26);
            Gold(screen.loginButton);
            Box(card, "DividerL", 30, 412, 135, 1, Hex("D8DDCF"));
            Label(card, "DividerLabel", "간편 로그인", 165, 401, 110, 22, 13, Muted);
            Box(card, "DividerR", 275, 412, 135, 1, Hex("D8DDCF"));
            screen.googleButton = Btn(card, "GoogleButton", "구글", 30, 432, 120, 40, Style.Light, 16, 16);
            screen.kakaoButton = Btn(card, "KakaoButton", "카카오", 160, 432, 120, 40, Style.Light, 16, 16);
            screen.ssafyButton = Btn(card, "SsafyButton", "싸피", 290, 432, 120, 40, Style.Light, 16, 16);
            screen.message = Label(card, "Message", "", 30, 378, 380, 22, 13, Hex("AD472E"));
            Label(card, "NoAccount", "아직 계정이 없나요?", 64, 484, 206, 30, 14, Muted, TextAlignmentOptions.MidlineRight);
            screen.signupButton = Btn(card, "SignupButton", "회원가입", 274, 484, 102, 30, Style.Ghost, 15);
            Link(screen.idInput, null, screen.passwordInput);
            Link(screen.passwordInput, screen.idInput, screen.keepToggle);
            Link(screen.keepToggle, screen.passwordInput, screen.loginButton);
            Link(screen.loginButton, screen.keepToggle, screen.googleButton);
            return screen;
        }

        private static void StyleField(TMP_InputField input)
        {
            var border = input.GetComponent<RoundedPanel>();
            border.color = border.bottomColor = Hex("B8CCC7");
            var fill = input.targetGraphic as RoundedPanel;
            fill.color = fill.bottomColor = Color.white;
            input.selectionColor = new Color(.20f, .70f, .74f, .3f);
            input.caretColor = Ink;
            input.characterLimit = 128;
        }

        private static void Gold(Button button)
        {
            var panel = button.targetGraphic as RoundedPanel;
            panel.color = Hex("FFE76B");
            panel.bottomColor = Hex("FFBE2E");
            button.GetComponentInChildren<TMP_Text>().color = Ink;
        }

        private static void Link(Selectable current, Selectable up, Selectable down)
        {
            var navigation = current.navigation;
            navigation.mode = Navigation.Mode.Explicit;
            navigation.selectOnUp = up;
            navigation.selectOnDown = down;
            current.navigation = navigation;
        }

        [MenuItem("noddsay/UI Flow (3차)/Apply Jungle Splash and Login", false, 12)]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play mode first.");
            var flow = UnityEngine.Object.FindAnyObjectByType<UIFlowController>(FindObjectsInactive.Include);
            if (!flow) throw new InvalidOperationException("Open Sandbox_UIFlow first.");
            LoadAssets();
            Undo.RecordObject(flow, "Apply jungle entry screens");
            Replace(flow, FlowScreenId.Splash, BuildSplash);
            Replace(flow, FlowScreenId.Login, BuildLogin);
            flow.startScreen = FlowScreenId.Splash;
            foreach (var screen in flow.screens) screen.gameObject.SetActive(screen.Id == FlowScreenId.Splash);
            EditorUtility.SetDirty(flow);
            EditorSceneManager.MarkSceneDirty(flow.gameObject.scene);
            EditorSceneManager.SaveScene(flow.gameObject.scene);
            AssetDatabase.SaveAssets();
            Debug.Log("NODDSAY_JUNGLE_ENTRY_APPLIED splash → title → login");
        }

        private static void Replace(UIFlowController flow, FlowScreenId id, Func<Transform, FlowScreen> build)
        {
            var old = flow.screens.First(s => s && s.Id == id);
            int index = Array.IndexOf(flow.screens, old);
            var fresh = build(old.transform.parent);
            fresh.transform.SetSiblingIndex(old.transform.GetSiblingIndex());
            // Preserve the prefab GUID and existing root component IDs used by the scene.
            PrefabUtility.SaveAsPrefabAsset(fresh.gameObject, PrefabDir + fresh.name + ".prefab");
            UnityEngine.Object.DestroyImmediate(fresh.gameObject);
            // Scene instances keep their root references after Unity updates the prefab.
            flow.screens[index] = old;
        }
    }
}
