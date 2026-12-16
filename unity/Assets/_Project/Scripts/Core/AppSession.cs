using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking;
using UnityEngine;

namespace Noddsay.Core
{
    // One API client and login session shared by every scene for the lifetime of the app.
    public static class AppSession
    {
        public const string DefaultApiUrl = "https://k15a206.p.ssafy.io/api/v1";
        private const string KeepLoginKey = "noddsay.keepLogin";
        private static OptionalRefreshTokenStore tokens;

        public static ApiClient Api { get; private set; }
        public static AuthSessionManager Auth { get; private set; }
        public static GoogleLoginClient Google { get; private set; }
        public static LocalGameClient LocalGame { get; private set; }
        public static bool IsSignedIn => Auth?.CurrentUser != null;

        // Only a non-secret preference lives in PlayerPrefs; the refresh token itself stays in DPAPI.
        public static bool KeepLogin
        {
            get => PlayerPrefs.GetInt(KeepLoginKey, 0) == 1;
            set { PlayerPrefs.SetInt(KeepLoginKey, value ? 1 : 0); PlayerPrefs.Save(); tokens?.SetPersistence(value); }
        }

        public static void Configure(string apiUrl)
        {
            if (Api != null) return;
            Api = new ApiClient(string.IsNullOrWhiteSpace(apiUrl) ? DefaultApiUrl : apiUrl);
            // DPAPI exists only on Windows. Other platforms keep the token in memory until a platform secure store exists.
            IRefreshTokenStore disk = Application.platform == RuntimePlatform.Android
                ? new MemoryRefreshTokenStore()
                : new WindowsRefreshTokenStore(Path.Combine(Application.persistentDataPath, "refresh.dpapi"));
            tokens = new OptionalRefreshTokenStore(disk, KeepLogin);
            Auth = new AuthSessionManager(Api, tokens);
            Google = new GoogleLoginClient(Api, Auth);
            LocalGame = new LocalGameClient(Auth);
            Application.quitting += Shutdown;
        }

        // Signs in with the saved refresh token when the player chose to stay signed in.
        public static async Task<bool> RestoreAsync(CancellationToken ct)
        {
            if (IsSignedIn) return true;
            if (!KeepLogin) { tokens.Clear(); return false; }
            return await Auth.RestoreAsync(ct);
        }

        private static void Shutdown()
        {
            Application.quitting -= Shutdown;
            Api?.Dispose();
            Api = null;
            Auth = null;
            Google = null;
            LocalGame?.Reset(); LocalGame = null;
            tokens = null;
        }

    }
}
