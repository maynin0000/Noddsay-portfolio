using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow.Screens
{
    /// <summary>01 타이틀: 게임 시작 → 02 로그인 (로그인 유지 상태면 04 캐릭터 선택으로 바로).</summary>
    public sealed class TitleScreen : FlowScreen
    {
        public override FlowScreenId Id => FlowScreenId.Title;

        public Button startButton;
        public Button rankingButton;
        public Button howToPlayButton;
        public Button soundButton;
        public Image soundIcon;
        public Sprite soundOnSprite;
        public Sprite soundOffSprite;
        public Button settingsButton;

        private bool restored;

        protected override void OnBind()
        {
            startButton.onClick.AddListener(OnStart);
            rankingButton.gameObject.SetActive(false);
            if (howToPlayButton) howToPlayButton.onClick.AddListener(() => Flow.Toast("플레이 방법 안내는 준비 중이에요."));
            soundButton.onClick.AddListener(ToggleSound);
            settingsButton.onClick.AddListener(() => Flow.Toast("설정 항목은 팀에서 정해요."));
        }

        public override async void OnEnter()
        {
            RefreshSound();
            if (restored) return;
            restored = true;
            var token=ScreenToken;
            try { if(await Flow.Auth.TryRestoreAsync(token) && IsCurrent(token)) Flow.Toast(Flow.Auth.DisplayName+"님, 다시 오셨네요!"); }
            catch(System.OperationCanceledException) { }
        }

        private void OnStart()
        {
            Flow.Match.ResetPicks();
            Flow.Go(Flow.Auth.IsLoggedIn ? FlowScreenId.CharacterSelect : FlowScreenId.Login);
        }

        private void ToggleSound()
        {
            AudioListener.volume = AudioListener.volume > 0f ? 0f : 1f;
            RefreshSound();
        }

        private void RefreshSound()
        {
            bool on = AudioListener.volume > 0f;
            if (soundIcon && soundOnSprite && soundOffSprite) soundIcon.sprite = on ? soundOnSprite : soundOffSprite;
        }
    }
}
