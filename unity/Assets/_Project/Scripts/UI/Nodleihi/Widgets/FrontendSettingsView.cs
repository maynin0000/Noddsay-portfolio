using System;
using Noddsay.Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Shared menu and race settings. Device enumeration never starts a second capture.</summary>
    public sealed class FrontendSettingsView : MonoBehaviour
    {
        public Button launcher, close, soundOn, soundOff, previousCamera, nextCamera, quit;
        public Button tutorial, home;
        public GameObject tutorialRow;
        public FrontendSettingsLayoutSettings layoutSettings;
        public event Action TutorialRequested;
        public event Action HomeRequested;
        public GameObject modal;
        public RectTransform raceProgress;
        public TMP_Text cameraName, cameraHint;
        public Slider volume;
        public TMP_Text volumeValue;
        public Color selectedColor = new Color(1, .83f, .25f), unselectedColor = new Color(1, .96f, .86f);
        private WebCamDevice[] devices = Array.Empty<WebCamDevice>();
        private int selected;
        private bool available;
        private bool hudPage;
        private bool racePage;
        private const string SoundKey = "Noddsay.SoundEnabled";
        // Master volume 0..1 (S15P31A206-292). ON plays at this level, OFF plays nothing; the level is kept while OFF.
        private const string VolumeKey = "Noddsay.SoundVolume";
        private float volumeLevel = 1;
        private void Awake()
        {
            volumeLevel = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1));
            AudioListener.volume = PlayerPrefs.GetInt(SoundKey, 1) != 0 ? volumeLevel : 0;
            if (volume) volume.onValueChanged.AddListener(SetVolume);
            launcher.onClick.AddListener(Open);
            close.onClick.AddListener(Close);
            soundOn.onClick.AddListener(EnableSound);
            soundOff.onClick.AddListener(DisableSound);
            previousCamera.onClick.AddListener(PreviousCamera);
            nextCamera.onClick.AddListener(NextCamera);
            quit.onClick.AddListener(Quit);
            if (tutorial) tutorial.onClick.AddListener(OpenTutorial);
            if (home) home.onClick.AddListener(ReturnHome);
        }
        public void SetPage(NodleihiPage page)
        {
            hudPage = page == NodleihiPage.Camera || page == NodleihiPage.Race;
            racePage = page == NodleihiPage.Race;
            PositionLauncher();
            bool preparing = page == NodleihiPage.Camera;
            if (tutorialRow) tutorialRow.SetActive(preparing);
            if (home) home.interactable = page != NodleihiPage.Title;
            available = page == NodleihiPage.Title || page == NodleihiPage.Character || page == NodleihiPage.Map || hudPage;
            launcher.gameObject.SetActive(available); Close();
        }
        public void Toggle() { if (modal.activeSelf) Close(); else Open(); }
        private void LateUpdate() { if (hudPage) PositionLauncher(); }
        private void PositionLauncher()
        {
            if (!launcher || !layoutSettings) return;
            var rect = (RectTransform)launcher.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = -layoutSettings.menuInset;
            // Keep the shared launcher at the title-screen position; reserve space in the race HUD for it.
            if (racePage && raceProgress)
            {
                var rank = raceProgress.parent.Find("Rank1") as RectTransform;
                if (rank)
                {
                    rank.anchorMin = rank.anchorMax = rank.pivot = Vector2.one;
                    rank.anchoredPosition = new Vector2(-layoutSettings.menuInset.x - rect.rect.width - layoutSettings.raceProgressGap,
                        rank.anchoredPosition.y);
                }
            }
        }
        public void Open()
        {
            if (!available) return;
            devices = WebCamTexture.devices;
            string name = CameraDevicePreference.Resolve(devices);
            selected = Array.FindIndex(devices, device => device.name == name);
            RefreshCamera(); RefreshSound();
            modal.SetActive(true); modal.transform.SetAsLastSibling();
            close.Select();
        }
        public void Close() { if (modal) modal.SetActive(false); PlayerPrefs.Save(); }
        private void OpenTutorial()
        {
            if (!tutorial || !tutorial.gameObject.activeInHierarchy) return;
            Close();
            TutorialRequested?.Invoke();
        }
        private void ReturnHome()
        {
            if (!home || !home.IsInteractable()) return;
            Close();
            HomeRequested?.Invoke();
        }
        private void EnableSound() => SetSound(true);
        private void DisableSound() => SetSound(false);
        private void SetSound(bool enabled)
        {
            // ON with the level at 0 would stay silent, so it brings the level back to full.
            if (enabled && volumeLevel <= 0) { volumeLevel = 1; PlayerPrefs.SetFloat(VolumeKey, volumeLevel); }
            AudioListener.volume = enabled ? volumeLevel : 0;
            PlayerPrefs.SetInt(SoundKey, enabled ? 1 : 0); PlayerPrefs.Save(); RefreshSound();
        }
        // Dragging fires every frame, so prefs are saved when the dialog closes (and by Unity on quit).
        private void SetVolume(float value)
        {
            volumeLevel = Mathf.Round(Mathf.Clamp01(value) * 100) / 100; // whole percents, so "0%" really is silent
            PlayerPrefs.SetFloat(VolumeKey, volumeLevel);
            if (volumeLevel > 0) PlayerPrefs.SetInt(SoundKey, 1); // raising the level also turns sound on
            AudioListener.volume = PlayerPrefs.GetInt(SoundKey, 1) != 0 ? volumeLevel : 0;
            RefreshSound();
        }
        private void RefreshSound()
        {
            bool enabled = AudioListener.volume > 0;
            soundOn.interactable = !enabled; soundOff.interactable = enabled;
            TintSound(soundOn, enabled); TintSound(soundOff, !enabled);
            if (volume) volume.SetValueWithoutNotify(volumeLevel);
            if (volumeValue) volumeValue.text = Mathf.RoundToInt(volumeLevel * 100) + "%";
        }
        private void TintSound(Button button, bool selectedState)
        {
            var panel = button.targetGraphic as Noddsay.StartScreen.RoundedPanel;
            if (!panel) return;
            panel.color = selectedState ? selectedColor : unselectedColor;
            panel.bottomColor = panel.color * new Color(.96f, .91f, .82f, 1);
            panel.SetVerticesDirty();
        }
        private void PreviousCamera() => MoveCamera(-1);
        private void NextCamera() => MoveCamera(1);
        private void MoveCamera(int direction)
        {
            if (devices.Length == 0) return;
            selected = (selected + direction + devices.Length) % devices.Length;
            CameraDevicePreference.Select(devices[selected].name); RefreshCamera();
        }
        private void RefreshCamera()
        {
            bool connected = selected >= 0 && selected < devices.Length;
            cameraName.text = connected ? devices[selected].name : "연결된 카메라가 없어요";
            cameraHint.text = connected ? "웹캠 · 노트북 내장카메라 중 사용할 장치를 선택하세요" : "카메라를 연결한 뒤 설정을 다시 열어주세요";
            previousCamera.interactable = nextCamera.interactable = devices.Length > 1;
        }
        private void Quit()
        {
            #if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
            #else
            Application.Quit();
            #endif
        }
    }
}
