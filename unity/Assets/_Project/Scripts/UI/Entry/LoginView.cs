using System;
using Noddsay.Core;
using UnityEngine;
using Noddsay.Networking.Dtos;
using TMPro;
using UnityEngine.UI;

namespace Noddsay.Entry
{
    // Email and Google login share the same account session.
    public sealed class LoginView : EntryView
    {
        public TMP_InputField emailInput;
        public TMP_InputField passwordInput;
        public Toggle keepLoginToggle;

        public override void OnShow()
        {
            base.OnShow();
            passwordInput.text = "";
            keepLoginToggle.SetIsOnWithoutNotify(AppSession.KeepLogin);
            SetLabel("Subtitle", "캐릭터 해금과 업적을 저장하려면 로그인해 주세요");
            foreach (var button in GetComponentsInChildren<Button>(true))
            {
                if (button.name == "Social 카카오" || button.name == "Social 싸피") button.gameObject.SetActive(false);
                if (button.name == "Find Account")
                    button.GetComponentInChildren<TextMeshProUGUI>().text = AppSession.Google.RegistrationRequired ? "Google 계정 연결" : "아이디·비밀번호 찾기";
            }
            if (AppSession.Google.RegistrationRequired)
            {
                emailInput.text = AppSession.Google.RegistrationEmail;
                SetStatus("기존 계정으로 로그인한 뒤 비밀번호를 다시 입력하고 ‘Google 계정 연결’을 눌러 주세요.");
            }
        }

        public void SubmitFromField(string _) => Submit();

        public async void Submit()
        {
            if (Busy) return;
            string email = EntryRules.Email(emailInput.text);
            if (!EntryRules.IsEmail(email)) { SetStatus("이메일을 정확히 입력해 주세요."); emailInput.Select(); return; }
            if (passwordInput.text.Length == 0) { SetStatus("비밀번호를 입력해 주세요."); passwordInput.Select(); return; }

            AppSession.KeepLogin = keepLoginToggle.isOn;
            SetBusy(true, "로그인하는 중…");
            try
            {
                await AppSession.Auth.LoginAsync(new LoginRequest { email = email, password = passwordInput.text }, Token);
                if (!this || !isActiveAndEnabled) return;
                passwordInput.text = "";
                SetBusy(false, "");
                if (AppSession.Google.RegistrationRequired) SetStatus("로그인했어요. 비밀번호를 다시 입력하고 ‘Google 계정 연결’을 눌러 연결을 확정해 주세요.");
                else Flow.Show(EntryScreen.TeamName);
            }
            catch (Exception e)
            {
                if (!this) return;
                SetBusy(false, Describe(e));
            }
        }

        public async void FindAccount()
        {
            if (Busy) return;
            if (!AppSession.Google.RegistrationRequired) { SetStatus("아이디·비밀번호 찾기는 서버 기능이 준비되면 열려요."); return; }
            if (!AppSession.IsSignedIn) { SetStatus("먼저 연결할 이메일 계정으로 로그인해 주세요."); return; }
            SetBusy(true, "Google 계정을 연결하는 중…");
            try
            {
                await AppSession.Google.LinkAsync(passwordInput.text, Token);
                if (!this || !isActiveAndEnabled) return;
                passwordInput.text = ""; SetBusy(false); Flow.Show(EntryScreen.TeamName);
            }
            catch (Exception e) { if (this && isActiveAndEnabled) SetBusy(false, Describe(e)); }
        }
        public async void SocialLogin()
        {
            if (Busy) return;
            AppSession.KeepLogin = keepLoginToggle.isOn;
            SetBusy(true, "브라우저에서 Google 인증 후 돌아와 주세요.");
            try
            {
                await AppSession.Google.LoginAsync(Application.OpenURL, Token);
                if (!this || !isActiveAndEnabled) return;
                SetBusy(false); Flow.Show(AppSession.Google.RegistrationRequired ? EntryScreen.Signup : EntryScreen.TeamName);
            }
            catch (Exception e) { if (this && isActiveAndEnabled) SetBusy(false, Describe(e)); }
        }
        public void OpenSignup() { AppSession.Google.ForgetRegistration(); Flow.Show(EntryScreen.Signup); }
        public void Back() { AppSession.Google.ForgetRegistration(); Flow.Show(EntryScreen.Title); }
    }
}
