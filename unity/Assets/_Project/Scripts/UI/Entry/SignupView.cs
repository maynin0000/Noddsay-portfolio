using System;
using Noddsay.Core;
using Noddsay.Networking.Dtos;
using Noddsay.Networking.Services;
using TMPro;
using UnityEngine.UI;

namespace Noddsay.Entry
{
    // 02-1 Signup: the backend registers email + password + team name together, then we sign in right away.
    public sealed class SignupView : EntryView
    {
        public TMP_InputField emailInput;
        public TMP_InputField teamInput;
        public TMP_InputField passwordInput;
        public TMP_InputField confirmInput;
        public TextMeshProUGUI teamHint;
        public TextMeshProUGUI passwordHint;
        public TextMeshProUGUI confirmHint;
        public Toggle termsToggle;
        public Toggle privacyToggle;
        public Toggle ageToggle;
        private bool googleSignup;

        public override void OnShow()
        {
            base.OnShow();
            passwordInput.text = confirmInput.text = "";
            googleSignup = AppSession.Google.RegistrationRequired;
            teamInput.characterLimit = 80; // Server measures Unicode code points, TMP counts UTF-16 units.
            emailInput.readOnly = googleSignup;
            if (googleSignup) emailInput.text = AppSession.Google.RegistrationEmail;
            passwordInput.gameObject.SetActive(!googleSignup); confirmInput.gameObject.SetActive(!googleSignup);
            passwordHint.gameObject.SetActive(!googleSignup); confirmHint.gameObject.SetActive(!googleSignup);
            foreach (var label in GetComponentsInChildren<TextMeshProUGUI>(true))
                if (label.name == "Password Caption" || label.name == "Password Confirm Caption") label.gameObject.SetActive(!googleSignup);
            SetLabel("Team Name Caption", "표시 이름");
            SetLabel("Subtitle", googleSignup ? "Google 계정에 사용할 표시 이름을 정해 주세요" : "한 계정으로 로컬 4명의 캐릭터 해금과 업적을 공유해요");
            SetLabel("Camera Notice", "카메라·모션은 노트북에서 처리해요. 사진은 결과 화면에서만 저장할 수 있어요.");
            RefreshHints("");
        }

        public void RefreshHints(string _)
        {
            string team = EntryRules.DisplayName(teamInput.text);
            teamHint.text = team.Length == 0 ? "표시 이름 2~40자, 다른 계정과 같아도 괜찮아요"
                : EntryRules.IsDisplayName(team) ? "사용할 수 있는 이름이에요" : "제어 문자 없이 2~40자로 입력해 주세요";
            passwordHint.text = passwordInput.text.Length == 0 || EntryRules.IsPassword(passwordInput.text)
                ? "12자 이상" : $"12자 이상 입력해 주세요 ({EntryRules.CodePoints(passwordInput.text)}/12)";
            confirmHint.text = confirmInput.text.Length == 0 ? ""
                : confirmInput.text == passwordInput.text ? "비밀번호가 일치해요" : "비밀번호가 달라요";
        }

        public async void Submit()
        {
            if (Busy) return;
            string email = EntryRules.Email(emailInput.text);
            string team = EntryRules.DisplayName(teamInput.text);
            string password = passwordInput.text;
            if (!EntryRules.IsEmail(email)) { SetStatus("이메일을 정확히 입력해 주세요."); emailInput.Select(); return; }
            if (!EntryRules.IsDisplayName(team)) { SetStatus("표시 이름은 2~40자예요."); teamInput.Select(); return; }
            if (!googleSignup && !EntryRules.IsPassword(password)) { SetStatus("비밀번호는 12~128자예요."); passwordInput.Select(); return; }
            if (!googleSignup && confirmInput.text != password) { SetStatus("비밀번호 확인이 달라요."); confirmInput.Select(); return; }
            if (!termsToggle.isOn || !privacyToggle.isOn || !ageToggle.isOn) { SetStatus("필수 항목에 모두 동의해 주세요."); return; }

            SetBusy(true, "가입하는 중…");
            try
            {
                if (googleSignup) await AppSession.Google.RegisterAsync(team, Token);
                else
                {
                    await new AuthApi(AppSession.Api).RegisterAsync(new RegisterRequest { email = email, password = password, displayName = team }, Token);
                    await AppSession.Auth.LoginAsync(new LoginRequest { email = email, password = password }, Token);
                }
                if (!this || !isActiveAndEnabled) return;
                passwordInput.text = confirmInput.text = "";
                SetBusy(false, "");
                Flow.Show(EntryScreen.TeamName);
            }
            catch (Exception e)
            {
                if (!this) return;
                if (e is Noddsay.Networking.ApiException api && api.Error?.code == "GOOGLE_ACCOUNT_LINK_REQUIRED")
                { SetBusy(false); Flow.Show(EntryScreen.Login); return; }
                SetBusy(false, Describe(e));
            }
        }

        public void Back() => Flow.Show(EntryScreen.Login);
    }
}
