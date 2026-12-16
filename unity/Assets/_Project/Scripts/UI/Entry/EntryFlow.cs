using Noddsay.Core;
using Noddsay.StartScreen;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Noddsay.Entry
{
    public enum EntryScreen { Splash, Title, Login, Signup, TeamName }

    // Scene 01 flow: splash → title (StartScreen_River menu) → login / signup → team name → next scene.
    public sealed class EntryFlow : MonoBehaviour
    {
        [Header("Server")]
        [Tooltip("Local backend example: http://localhost:8080/api/v1")]
        public string apiUrl = AppSession.DefaultApiUrl;
        [Header("Next Scene")]
        public string nextScene = "02_Character";
        [Header("Screens")]
        public StartScreenMenu titleMenu;
        public SplashView splash;
        public LoginView login;
        public SignupView signup;
        public TeamNameView teamName;

        // Set by a later scene's back button to reopen this scene on a screen other than the splash.
        public static EntryScreen? OpenOnLoad;

        public EntryScreen Current { get; private set; }

        private void Awake()
        {
            AppSession.Configure(apiUrl);
            splash.Init(this);
            login.Init(this);
            signup.Init(this);
            teamName.Init(this);
        }

        private void Start()
        {
            if (OpenOnLoad.HasValue)
            {
                EntryScreen screen = OpenOnLoad.Value;
                OpenOnLoad = null;
                Show(screen == EntryScreen.TeamName && !AppSession.IsSignedIn ? EntryScreen.Login : screen);
                return;
            }
            Show(EntryScreen.Splash);
            splash.Play();
        }

        private void Update()
        {
            if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
            if (Current == EntryScreen.Login || Current == EntryScreen.TeamName) Show(EntryScreen.Title);
            else if (Current == EntryScreen.Signup) Show(EntryScreen.Login);
        }

        public void Show(EntryScreen screen)
        {
            Current = screen;
            splash.gameObject.SetActive(screen == EntryScreen.Splash);
            titleMenu.mainMenu.SetActive(screen == EntryScreen.Title);
            titleMenu.utilityBar.SetActive(screen == EntryScreen.Title);
            SetView(login, screen == EntryScreen.Login);
            SetView(signup, screen == EntryScreen.Signup);
            SetView(teamName, screen == EntryScreen.TeamName);
            if (screen == EntryScreen.Title && titleMenu.startButton) titleMenu.startButton.Select();
        }

        // Title "start" button: signed-in players skip the login screen.
        public void StartGame() => Show(AppSession.IsSignedIn ? EntryScreen.TeamName : EntryScreen.Login);
        public void ShowTitle() => Show(EntryScreen.Title);

        public bool TryLoadNextScene()
        {
            if (!Application.CanStreamedLevelBeLoaded(nextScene)) return false;
            SceneManager.LoadScene(nextScene);
            return true;
        }

        private static void SetView(EntryView view, bool visible)
        {
            if (view.gameObject.activeSelf == visible) return;
            view.gameObject.SetActive(visible);
            if (visible) view.OnShow();
        }
    }
}
