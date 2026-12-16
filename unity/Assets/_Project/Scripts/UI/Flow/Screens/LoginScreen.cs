using System;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace Noddsay.UI.Flow.Screens
{
    public sealed class LoginScreen : FlowScreen
    {
        public override FlowScreenId Id => FlowScreenId.Login;
        public TMP_InputField idInput, passwordInput;
        public Toggle keepToggle;
        public Button loginButton, findButton, googleButton, kakaoButton, ssafyButton, signupButton, backButton;
        public TMP_Text message;
        private bool busy;
        protected override void OnBind()
        {
            loginButton.onClick.AddListener(Login);
            passwordInput.onSubmit.AddListener(_ => Login());
            findButton.onClick.AddListener(Link);
            googleButton.onClick.AddListener(Google);
            kakaoButton.gameObject.SetActive(false); ssafyButton.gameObject.SetActive(false);
            signupButton.onClick.AddListener(() => Flow.Go(FlowScreenId.Signup));
            backButton.onClick.AddListener(() => { Flow.Auth.ForgetGoogle(); Flow.Go(FlowScreenId.Title); });
            var label=idInput.transform.parent.Find("IdLabel")?.GetComponent<TMP_Text>();
            if(label) label.text="이메일";
            if(idInput.placeholder is TMP_Text hint) hint.text="name@example.com";
            idInput.contentType=TMP_InputField.ContentType.EmailAddress;
            passwordInput.characterLimit=0;
        }
        public override void OnEnter()
        {
            passwordInput.text=""; message.text=""; SetBusy(false);
            if(Flow.Auth.GoogleRegistrationRequired)
            {
                idInput.text=Flow.Auth.GoogleEmail;
                message.text="기존 이메일 계정으로 로그인한 뒤 비밀번호를 다시 입력하고 Google 연결을 눌러 주세요.";
            }
            RefreshLink(); idInput.Select();
        }
        public override void OnExit() { passwordInput.text=""; }
        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            { Flow.Auth.ForgetGoogle(); Flow.Go(FlowScreenId.Title); }
        }
        private void RefreshLink()
        {
            findButton.gameObject.SetActive(Flow.Auth.GoogleRegistrationRequired);
            findButton.GetComponentInChildren<TMP_Text>().text="Google 계정 연결";
            findButton.interactable=!busy && Flow.Auth.IsLoggedIn;
        }
        private async void Login()
        {
            if(busy) return;
            var token=ScreenToken; SetBusy(true);
            try
            {
                var result=await Flow.Auth.LoginAsync(idInput.text,passwordInput.text,keepToggle.isOn,token);
                if(!IsCurrent(token)) return;
                passwordInput.text="";
                if(result.ok && Flow.Auth.GoogleRegistrationRequired)
                    message.text="이메일 로그인 완료. 비밀번호를 다시 입력하고 Google 계정 연결을 눌러 주세요.";
                else Done(result);
            }
            catch(OperationCanceledException) { }
            finally { if(IsCurrent(token)) { SetBusy(false); RefreshLink(); } }
        }
        private async void Google()
        {
            if(busy) return;
            var token=ScreenToken; SetBusy(true);
            try
            {
                if(Flow.useServerAuth) Noddsay.Core.AppSession.KeepLogin=keepToggle.isOn;
                var result=await Flow.Auth.SocialLoginAsync("구글",token);
                if(!IsCurrent(token)) return;
                if(result.ok && Flow.Auth.GoogleRegistrationRequired) Flow.Go(FlowScreenId.Signup);
                else Done(result);
            }
            catch(OperationCanceledException) { if(IsCurrent(token)) message.text="Google 로그인이 취소됐어요. 다시 시도해 주세요."; }
            finally { if(IsCurrent(token)) SetBusy(false); }
        }
        private async void Link()
        {
            if(busy || !Flow.Auth.IsLoggedIn || !Flow.Auth.GoogleRegistrationRequired) return;
            var token=ScreenToken; SetBusy(true);
            try { var result=await Flow.Auth.LinkGoogleAsync(passwordInput.text,token); if(IsCurrent(token)) Done(result); }
            catch(OperationCanceledException) { }
            finally { if(IsCurrent(token)) { passwordInput.text=""; SetBusy(false); RefreshLink(); } }
        }
        private void Done(Services.AuthResult result)
        {
            message.text=result.ok ? "" : result.message;
            if(!result.ok) return;
            Flow.Match.ResetPicks(); Flow.Go(FlowScreenId.CharacterSelect);
        }
        private void SetBusy(bool value)
        {
            busy=value;
            loginButton.interactable=googleButton.interactable=signupButton.interactable=!value;
            idInput.interactable=passwordInput.interactable=keepToggle.interactable=!value;
            if(value) message.text="확인하는 중… (처음으로를 누르면 취소)";
            RefreshLink();
        }
    }
}
