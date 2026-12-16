using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Noddsay.Core
{
    public enum MotionInputMode { Camera, Keyboard }

    /// <summary>
    /// First scene of the product. Configures the shared account/content session, keeps app-wide settings
    /// (input mode) and loads the Frontend scene additively. Bootstrap and Frontend stay loaded for the whole run;
    /// the Frontend loads a stage scene on top during preparation.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-500)]
    public sealed class AppBootstrap : MonoBehaviour
    {
        [Serializable] private sealed class ApiSettings { public string apiBaseUrl; }
        private const string ApiSettingsResource = "noddsay-api";

        public static AppBootstrap Instance { get; private set; }

        [SerializeField] private string frontendSceneName = "Frontend";
        [SerializeField, Tooltip("Editor fallback when the scene is not in Build Settings.")]
        private string frontendScenePath = "Assets/_Project/Scenes/Frontend.unity";
        [SerializeField] private bool loadFrontendOnStart = true;
        [SerializeField, Tooltip("Camera = webcam module owns the input. Keyboard (FakeMotionSource) is accepted only in the editor and development builds.")]
        private MotionInputMode inputMode = MotionInputMode.Camera;

        public string ApiBaseUrl { get; private set; }
        public MotionInputMode InputMode
        {
            get => inputMode;
            set => inputMode = value;
        }

        /// <summary>Base URL from Resources/noddsay-api.json, falling back to the built-in default.</summary>
        public static string ResolveApiBaseUrl()
        {
            var file = Resources.Load<TextAsset>(ApiSettingsResource);
            if (file == null) return AppSession.DefaultApiUrl;
            try
            {
                string url = JsonUtility.FromJson<ApiSettings>(file.text)?.apiBaseUrl;
                return string.IsNullOrWhiteSpace(url) ? AppSession.DefaultApiUrl : url.Trim();
            }
            catch (Exception) { return AppSession.DefaultApiUrl; }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            // Phone build: players move in front of the camera without touching the screen.
            if (Application.platform == RuntimePlatform.Android)
            {
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
                // TV mirroring adds its own delay; don't let the GPU queue extra frames ahead of the newest pose.
                QualitySettings.maxQueuedFrames = 1;
            }
            ApiBaseUrl = ResolveApiBaseUrl();
            AppSession.Configure(ApiBaseUrl);
        }

        private IEnumerator Start()
        {
            // Release Windows builds enter only through the website's 게임 시작 (WebLaunchGate).
            if (WebLaunchGate.Required)
            {
                var gate = gameObject.AddComponent<WebLaunchGate>();
                yield return gate.Run(ApiBaseUrl);
                if (!gate.Passed) yield break;
                Destroy(gate);
            }
            // 카메라 인식 모델을 첫 화면 전에 미리 데운다: 첫 판 카메라를 켤 때 약 2초 멈추던 것(모델 읽기 · 첫 GPU 실행)을 여기로 옮긴다(PC만, CameraWarm).
            yield return null;
            Noddsay.Motion.CameraWarm.Prewarm();
            if (!loadFrontendOnStart) yield break;
            var existing = SceneManager.GetSceneByName(frontendSceneName);
            if (existing.IsValid() && existing.isLoaded) yield break;
            AsyncOperation op = null;
            if (Application.CanStreamedLevelBeLoaded(frontendSceneName)) op = SceneManager.LoadSceneAsync(frontendSceneName, LoadSceneMode.Additive);
#if UNITY_EDITOR
            else op = EditorSceneManager.LoadSceneAsyncInPlayMode(frontendScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#endif
            if (op == null) { Debug.LogError("[App] Frontend scene is not in Build Settings: " + frontendSceneName); yield break; }
            while (!op.isDone) yield return null;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
