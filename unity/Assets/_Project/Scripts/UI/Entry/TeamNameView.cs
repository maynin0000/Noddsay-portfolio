using System;
using Noddsay.Core;
using TMPro;

namespace Noddsay.Entry
{
    // Serialized scene/class names remain compatible; this panel is the account home.
    public sealed class TeamNameView : EntryView
    {
        public TextMeshProUGUI signedInBadge;
        public TMP_InputField teamInput;

        public override void OnShow()
        {
            base.OnShow();
            var user = AppSession.Auth.CurrentUser;
            if (user == null) { Flow.Show(EntryScreen.Login); return; }
            signedInBadge.text = $"{user.displayName} 계정으로 로그인 중";
            teamInput.text = user.displayName;
            teamInput.readOnly = true;
            SetLabel("Title", "함께 플레이할 준비가 됐나요?");
            SetLabel("Team Name Caption", "로그인 계정");
            SetLabel("Team Note", "이 계정의 해금 캐릭터를 1P~4P가 함께 사용해요");
        }

        public void Next()
        {
            if (!Flow.TryLoadNextScene())
                SetStatus($"다음 씬 '{Flow.nextScene}'이 아직 Build Settings에 없어요.");
        }

        public async void Logout()
        {
            if (Busy) return;
            SetBusy(true, "로그아웃하는 중…");
            AppSession.Google.ForgetRegistration();
            AppSession.LocalGame.Reset(); MatchSetup.Clear();
            try { await AppSession.Auth.LogoutAsync(Token); }
            // The local session is already cleared before the server call, so a network failure still signs out here.
            catch (Exception) { }
            if (!this || !isActiveAndEnabled) return;
            SetBusy(false, "");
            Flow.Show(EntryScreen.Login);
        }

        public void Back() => Flow.Show(EntryScreen.Title);
    }
}
