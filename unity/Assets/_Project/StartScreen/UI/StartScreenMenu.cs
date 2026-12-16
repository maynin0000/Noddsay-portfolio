using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

namespace Noddsay.StartScreen
{
    public sealed class StartScreenMenu : MonoBehaviour
    {
        public UnityEvent adventureStarted = new UnityEvent();
        public UnityEvent returnedToMenu = new UnityEvent();
        [Header("Scene UI")]
        public GameObject mainMenu;
        public GameObject utilityBar;
        public GameObject previewBar;
        public GameObject modalRoot;
        public GameObject settingsGroup;
        public TextMeshProUGUI modalTitle;
        public TextMeshProUGUI modalBody;
        public TextMeshProUGUI muteButtonLabel;
        public Image muteButtonIcon;
        public Sprite audioOnSprite;
        public Sprite audioOffSprite;
        public TextMeshProUGUI volumeLabel;
        public TextMeshProUGUI fullscreenLabel;
        public Slider volumeSlider;
        public Button startButton;
        public Button closeModalButton;
        public Button returnButton;
        private bool preview;
        private bool audioMuted;
        private float desiredVolume = 1f;
        private float originalVolume;

        private void Awake()
        {
            originalVolume = AudioListener.volume;
            desiredVolume = Mathf.Max(.001f, originalVolume);
            audioMuted = originalVolume <= .001f;
            if (volumeSlider) volumeSlider.SetValueWithoutNotify(desiredVolume);
            RefreshAudioLabels();
            if (modalRoot) modalRoot.SetActive(false);
            if (previewBar) previewBar.SetActive(false);
        }

        private void Start()
        {
            StartScreenAccountPanel.Install(this);
            if (startButton) startButton.Select();
        }

        private void Update()
        {
            if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
            if (modalRoot && modalRoot.activeSelf) CloseModal();
            else if (preview) ReturnToMenu();
        }

        public void BeginAdventure()
        {
            CloseModal();
            preview = true;
            mainMenu.SetActive(false);
            utilityBar.SetActive(false);
            previewBar.SetActive(true);
            if (returnButton) returnButton.Select();
            adventureStarted.Invoke();
        }

        public void ReturnToMenu()
        {
            preview = false;
            mainMenu.SetActive(true);
            utilityBar.SetActive(true);
            previewBar.SetActive(false);
            if (startButton) startButton.Select();
            returnedToMenu.Invoke();
        }

        public void ShowHelp()
        {
            ShowModal("둘이 함께 떠나는 모험", "두 사람이 나란히 앉아 노를 저어요.\n\n서로의 박자를 맞추며 다섯 섬을 지나\n우리의 집으로 돌아가는 여정입니다.\n\n지금은 시작 화면의 3D 강을 둘러볼 수 있어요.\n모험 시작을 누른 뒤 ESC로 돌아오세요.", false);
        }

        public void ShowRanking()
        {
            ShowModal("우리의 항해 기록", "아직 완주 기록이 없어요.\n\n첫 번째 모험이 시작되면\n이곳에 두 사람의 기록이 쌓일 거예요.", false);
        }

        public void ShowSettings()
        {
            ShowModal("항해 설정", "편안한 모험을 위해 화면과 소리를 조절하세요.", true);
            RefreshAudioLabels();
            if (fullscreenLabel) fullscreenLabel.text = Screen.fullScreen ? "창 모드로 전환" : "전체 화면으로 전환";
        }

        private void ShowModal(string title, string body, bool settings)
        {
            modalTitle.text = title;
            modalBody.text = body;
            modalBody.rectTransform.anchoredPosition = new Vector2(0, settings ? 124 : -15);
            modalBody.rectTransform.sizeDelta = new Vector2(610, settings ? 70 : 325);
            settingsGroup.SetActive(settings);
            modalRoot.SetActive(true);
            if (closeModalButton) closeModalButton.Select();
        }

        public void CloseModal()
        {
            if (modalRoot) modalRoot.SetActive(false);
            if (!preview && startButton) startButton.Select();
        }

        public void ToggleMute()
        {
            audioMuted = !audioMuted;
            if (!audioMuted && desiredVolume <= .001f)
            {
                desiredVolume = 1f;
                if (volumeSlider) volumeSlider.SetValueWithoutNotify(desiredVolume);
            }
            AudioListener.volume = audioMuted ? 0f : desiredVolume;
            RefreshAudioLabels();
        }

        public void SetVolume(float value)
        {
            desiredVolume = Mathf.Clamp01(value);
            audioMuted = desiredVolume <= .001f;
            AudioListener.volume = desiredVolume;
            RefreshAudioLabels();
        }

        public void ToggleFullscreen()
        {
            bool next = !Screen.fullScreen;
            Screen.fullScreenMode = next ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (fullscreenLabel) fullscreenLabel.text = next ? "창 모드로 전환" : "전체 화면으로 전환";
        }

        private void RefreshAudioLabels()
        {
            if (muteButtonLabel) muteButtonLabel.text = audioMuted ? "소리 꺼짐" : "소리 켜짐";
            if (muteButtonIcon && audioOnSprite && audioOffSprite)
                muteButtonIcon.sprite = audioMuted ? audioOffSprite : audioOnSprite;
            if (volumeLabel) volumeLabel.text = "소리 크기  " + Mathf.RoundToInt((audioMuted ? 0f : desiredVolume) * 100f) + "%";
        }

        private void OnDestroy()
        {
            if (Application.isPlaying) AudioListener.volume = originalVolume;
        }
    }
}
