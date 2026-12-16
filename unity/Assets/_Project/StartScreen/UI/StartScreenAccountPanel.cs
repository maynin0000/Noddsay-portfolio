using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;
using Noddsay.Networking.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.StartScreen
{
    // Created from StartScreenMenu so the checked-in scene and editor-generated scene behave identically.
    public sealed class StartScreenAccountPanel : MonoBehaviour
    {
        private NoddsayClientSession session;
        private GameObject panel;
        private TMP_FontAsset font;
        private TextMeshProUGUI message, accountLabel;
        private TMP_InputField email, password, team;
        private readonly List<Button> actions = new List<Button>();
        private CancellationTokenSource operation;
        private bool busy;

        public static void Install(StartScreenMenu menu)
        {
            var root = new GameObject("AccountCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(menu.transform, false);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            root.GetComponent<Canvas>().sortingOrder = 100;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            var ui = root.AddComponent<StartScreenAccountPanel>();
            ui.font = menu.modalTitle ? menu.modalTitle.font : TMP_Settings.defaultFontAsset;
            ui.Build();
        }

        private void Build()
        {
            var account = Button(transform, "로그인 / 내 계정", new Vector2(0, 0), new Vector2(280, 58), Toggle, false);
            var accountRect = (RectTransform)account.transform;
            accountRect.anchorMin = accountRect.anchorMax = new Vector2(1, 1);
            accountRect.anchoredPosition = new Vector2(-170, -48);
            accountLabel = account.GetComponentInChildren<TextMeshProUGUI>();
            panel = Box(transform, "AccountPanel", Vector2.zero, new Vector2(720, 820), new Color(.055f, .1f, .16f, .99f));
            Text(panel.transform, "noddsay 로그인", new Vector2(0, 350), new Vector2(650, 55), 34);
            message = Text(panel.transform, "Google 계정 또는 이메일로 로그인하세요.", new Vector2(0, 270), new Vector2(650, 85), 22);
            email = Input("이메일", 175, false);
            password = Input("비밀번호", 100, true);
            team = Input("표시 이름 (2~40자)", 25, false);
            GoogleButton();
            Button(panel.transform, "이메일 로그인", new Vector2(-160, -125), new Vector2(300, 54), () => Run(EmailLogin));
            Button(panel.transform, "이메일 회원가입", new Vector2(160, -125), new Vector2(300, 54), () => Run(EmailRegister));
            Button(panel.transform, "Google 첫 가입 · 계정 등록", new Vector2(0, -195), new Vector2(620, 54), () => Run(GoogleRegister));
            Button(panel.transform, "로그인한 계정에 Google 연결", new Vector2(0, -265), new Vector2(620, 54), () => Run(GoogleLink));
            Button(panel.transform, "로그아웃", new Vector2(-160, -345), new Vector2(300, 54), () => Run(Logout));
            Button(panel.transform, "취소 / 닫기", new Vector2(160, -345), new Vector2(300, 54), Close, false);
            panel.SetActive(false);
        }

        private void Toggle()
        {
            if (panel.activeSelf) { Close(); return; }
            panel.SetActive(true);
            try
            {
                bool newlyCreated = !NoddsayClientSession.Instance;
                session = NoddsayClientSession.GetOrCreate();
                RefreshLabel();
                if (newlyCreated) Run(async ct => { await Noddsay.Core.AppSession.RestoreAsync(ct); return session.Auth.CurrentUser == null ? "로그인 방법을 선택하세요." : "저장된 로그인으로 연결했어요."; });
            }
            catch (Exception) { message.text = "로그인을 준비하지 못했어요. 잠시 후 다시 시도해주세요."; }
        }
        private void Close()
        {
            operation?.Cancel();
            if (session) session.Google.ForgetRegistration();
            password.text = "";
            panel.SetActive(false);
        }
        private async void Run(Func<CancellationToken, Task<string>> action)
        {
            if (busy) return;
            busy = true;
            foreach (var button in actions) button.interactable = false;
            operation = new CancellationTokenSource();
            message.text = "처리 중이에요.";
            try
            {
                session = session ? session : NoddsayClientSession.GetOrCreate();
                string result = await action(operation.Token);
                if (this) message.text = result;
            }
            catch (OperationCanceledException) { if (this) message.text = "로그인이 취소되었거나 시간이 초과됐어요. 다시 시작해주세요."; }
            catch (ApiException error) { if (this) message.text = Explain(error); }
            catch (Exception) { if (this) message.text = "연결하지 못했어요. 네트워크를 확인하고 다시 시도해주세요."; }
            finally
            {
                operation.Dispose(); operation = null; busy = false;
                if (this)
                {
                    password.text = "";
                    foreach (var button in actions) button.interactable = true;
                    RefreshLabel();
                }
            }
        }
        private async Task<string> GoogleLogin(CancellationToken ct)
        {
            message.text = "기본 브라우저에서 Google 로그인 후 게임으로 돌아와주세요.";
            await session.Google.LoginAsync(Application.OpenURL, ct);
            return session.Google.RegistrationRequired
                ? "Google 인증이 완료됐어요. 표시 이름을 입력하고 ‘Google 첫 가입’을 누르세요.\n기존 계정이 있다면 이메일 로그인 후 Google 연결을 선택하세요."
                : "Google 계정으로 로그인했어요.";
        }
        private async Task<string> EmailLogin(CancellationToken ct)
        {
            await session.Auth.LoginAsync(new LoginRequest { email = email.text, password = password.text }, ct);
            return session.Google.RegistrationRequired ? "이메일 로그인 완료. 비밀번호를 다시 입력하고 Google 연결을 선택하세요." : "로그인했어요.";
        }
        private async Task<string> EmailRegister(CancellationToken ct)
        {
            await new AuthApi(session.Api).RegisterAsync(new RegisterRequest { email = email.text, password = password.text, displayName = team.text }, ct);
            return "회원가입이 완료됐어요. 이메일과 비밀번호로 로그인해주세요.";
        }
        private async Task<string> GoogleRegister(CancellationToken ct)
        {
            if (!session.Google.RegistrationRequired) return "먼저 Google 계정으로 로그인해주세요.";
            await session.Google.RegisterAsync(team.text, ct); return "계정 등록과 로그인이 완료됐어요.";
        }
        private async Task<string> GoogleLink(CancellationToken ct)
        {
            if (!session.Google.RegistrationRequired) return "먼저 연결할 Google 계정으로 인증해주세요.";
            if (session.Auth.CurrentUser == null) return "연결할 기존 계정에 이메일로 로그인해주세요.";
            await session.Google.LinkAsync(password.text, ct); return "현재 계정에 Google 계정을 연결했어요. 다음부터 Google로 로그인할 수 있어요.";
        }
        private async Task<string> Logout(CancellationToken ct)
        { session.Google.ForgetRegistration(); Noddsay.Core.AppSession.LocalGame.Reset(); Noddsay.Core.MatchSetup.Clear(); await session.Auth.LogoutAsync(ct); return "로그아웃했어요."; }
        private void RefreshLabel() { accountLabel.text = session && session.Auth.CurrentUser != null ? session.Auth.CurrentUser.displayName + " · 내 계정" : "로그인 / 내 계정"; }
        private static string Explain(ApiException error)
        {
            if (error.Error?.code == "GOOGLE_NOT_CONFIGURED") return "Google 로그인 준비 중이에요. 이메일 로그인을 이용해주세요.";
            if (error.Error?.code == "GOOGLE_ACCOUNT_LINK_REQUIRED") return "같은 이메일의 기존 계정이 있어요. 이메일 로그인 후 Google 연결을 선택해주세요.";
            if (error.StatusCode == 429) return "요청이 많아요. 잠시 기다린 후 다시 시도해주세요.";
            return error.Error?.message ?? "로그인에 실패했어요. 다시 시도해주세요.";
        }
        private void OnDestroy() { operation?.Cancel(); }

        private TMP_InputField Input(string hint, float y, bool secret)
        {
            var box = Box(panel.transform, hint, new Vector2(0, y), new Vector2(620, 56), Color.white);
            var input = box.AddComponent<TMP_InputField>();
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(box.transform, false);
            var viewportRect = (RectTransform)viewport.transform;
            viewportRect.anchorMin = Vector2.zero; viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = new Vector2(15, 4); viewportRect.offsetMax = new Vector2(-15, -4);
            var value = Text(viewport.transform, "", Vector2.zero, new Vector2(590, 48), 23);
            value.alignment = TextAlignmentOptions.MidlineLeft; value.color = new Color(.08f, .12f, .2f);
            var placeholder = Text(viewport.transform, hint, Vector2.zero, new Vector2(590, 48), 23);
            placeholder.alignment = TextAlignmentOptions.MidlineLeft; placeholder.color = Color.gray;
            input.textViewport = viewportRect; input.textComponent = value; input.placeholder = placeholder;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.contentType = secret ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
            input.characterLimit = secret ? 256 : 254;
            return input;
        }
        private Button Button(Transform parent, string label, Vector2 position, Vector2 size, Action action, bool disableWhileBusy = true)
        {
            var go = Box(parent, label, position, size, new Color(.14f, .29f, .4f));
            var button = go.AddComponent<Button>(); button.targetGraphic = go.GetComponent<Image>();
            button.onClick.AddListener(() => action()); Text(go.transform, label, Vector2.zero, size, 22);
            if (disableWhileBusy) actions.Add(button);
            return button;
        }
        private void GoogleButton()
        {
            // Use Google's pre-approved image without stretching or recoloring the brand mark.
            var texture = Resources.Load<Texture2D>("google-sign-in");
            var go = new GameObject("Google 계정으로 로그인", typeof(RectTransform), typeof(RawImage), typeof(Button));
            go.transform.SetParent(panel.transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = new Vector2(0, -55);
            rect.sizeDelta = new Vector2(54f * texture.width / texture.height, 54);
            var image = go.GetComponent<RawImage>(); image.texture = texture;
            var button = go.GetComponent<Button>(); button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => Run(GoogleLogin));
            actions.Add(button);
        }
        private TextMeshProUGUI Text(Transform parent, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var go = new GameObject("Label", typeof(RectTransform)); go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform; rect.sizeDelta = size; rect.anchoredPosition = position;
            var label = go.AddComponent<TextMeshProUGUI>(); label.font = font; label.text = value;
            label.fontSize = fontSize; label.color = Color.white; label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false; return label;
        }
        private static GameObject Box(Transform parent, string name, Vector2 position, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform; rect.sizeDelta = size; rect.anchoredPosition = position;
            go.GetComponent<Image>().color = color; return go;
        }
    }
}
