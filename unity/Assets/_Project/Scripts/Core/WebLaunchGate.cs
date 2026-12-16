using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking;
using UnityEngine;

namespace Noddsay.Core
{
    /// <summary>
    /// Release Windows builds start only from the website's 게임 시작 (team decision 2026-11-06, S15P31A206-218).
    /// Started directly, the app registers noddsay:// for this Windows user, opens the website and quits. Started by
    /// noddsay://launch?requestId=…, it first installs a newer registered version if there is one (ClientUpdateGate,
    /// S15P31A206-264), then signs in with the website's account before the Frontend loads.
    /// The editor and development builds skip this, so the team can keep pressing Play.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WebLaunchGate : MonoBehaviour
    {
        private const float FailureNoticeSeconds = 4f;
        // OpenURL hands the address to the shell; give it a moment before the process exits.
        private const float BrowserHandOffSeconds = 0.5f;
        private const string Connecting = "웹사이트와 연결하는 중…";
        private const string Failed = "웹사이트와 연결하지 못했어요.\n웹사이트에서 게임 시작을 다시 눌러 주세요.";

        public static bool Required =>
            !Application.isEditor && !Debug.isDebugBuild && Application.platform == RuntimePlatform.WindowsPlayer;

        public bool Passed { get; private set; }

        private string notice;
        private CancellationTokenSource lifetime;

        public IEnumerator Run(string apiBaseUrl)
        {
            string site = SiteUrl(apiBaseUrl);
            RegisterProtocol();
            Guid? launch = DesktopLaunchClient.FindLaunchId(Environment.GetCommandLineArgs());
            if (launch == null)
            {
                Application.OpenURL(site);
                yield return new WaitForSecondsRealtime(BrowserHandOffSeconds);
                Application.Quit();
                yield break;
            }

            // Before binding: a bound request belongs to this process, so the updated game could not continue it.
            var update = gameObject.AddComponent<ClientUpdateGate>();
            yield return update.Run(launch.Value, apiBaseUrl, site);
            bool proceed = update.Continue;
            Destroy(update);
            if (!proceed) yield break;

            notice = Connecting;
            lifetime = new CancellationTokenSource();
            Task task = new DesktopLaunchClient(AppSession.Api, AppSession.Auth).SignInAsync(launch.Value, lifetime.Token);
            while (!task.IsCompleted) yield return null;
            if (task.Status == TaskStatus.RanToCompletion)
            {
                notice = null;
                Passed = true;
                yield break;
            }

            // The exception text is an API error code or a network message; it never contains the verifier or tokens.
            Debug.LogWarning("[Launch] Website sign-in failed: " + task.Exception?.GetBaseException().Message);
            notice = Failed;
            yield return new WaitForSecondsRealtime(FailureNoticeSeconds);
            Application.OpenURL(site);
            yield return new WaitForSecondsRealtime(BrowserHandOffSeconds);
            Application.Quit();
        }

        private void OnDestroy()
        {
            lifetime?.Cancel();
            lifetime?.Dispose();
            lifetime = null;
        }

        private void OnGUI()
        {
            if (notice == null) return;
            LaunchScreen.Draw(notice);
        }

        // https://host/api/v1 → https://host/ (the website and the API share one origin).
        private static string SiteUrl(string apiBaseUrl)
        {
            if (Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var api)) return api.GetLeftPart(UriPartial.Authority) + "/";
            return new Uri(AppSession.DefaultApiUrl).GetLeftPart(UriPartial.Authority) + "/";
        }

        // HKCU\Software\Classes\noddsay → "<this exe>" "%1". Current user only, so there is no administrator prompt.
        // Written on every start, so a moved or re-extracted folder fixes itself on its next start.
        private static void RegisterProtocol()
        {
            try
            {
                // Application.dataPath is <folder>/<exe name>_Data in a Windows player.
                string data = Path.GetFullPath(Application.dataPath);
                const string suffix = "_Data";
                string name = Path.GetFileName(data);
                if (!name.EndsWith(suffix, StringComparison.Ordinal)) throw new InvalidOperationException("Unexpected data folder: " + name);
                string exe = Path.Combine(Path.GetDirectoryName(data), name.Substring(0, name.Length - suffix.Length) + ".exe");
                if (!File.Exists(exe)) throw new FileNotFoundException("Player executable not found.", exe);

                const string root = @"Software\Classes\" + DesktopLaunchClient.Scheme;
                SetString(root, null, "URL:" + DesktopLaunchClient.Scheme);
                SetString(root, "URL Protocol", "");
                SetString(root + @"\shell\open\command", null, "\"" + exe + "\" \"%1\"");
            }
            catch (Exception e)
            {
                // The game still runs; only the website's 게임 시작 cannot open it until a later start succeeds.
                Debug.LogWarning("[Launch] Could not register " + DesktopLaunchClient.Scheme + "://: " + e.Message);
            }
        }

        private static readonly IntPtr CurrentUser = new IntPtr(unchecked((int)0x80000001)); // HKEY_CURRENT_USER
        private const int KeyWrite = 0x20006;
        private const int RegSz = 1;

        private static void SetString(string key, string name, string value)
        {
            int error = RegCreateKeyExW(CurrentUser, key, 0, null, 0, KeyWrite, IntPtr.Zero, out IntPtr handle, out _);
            if (error != 0) throw new InvalidOperationException("RegCreateKeyEx failed: " + error);
            try
            {
                byte[] data = Encoding.Unicode.GetBytes(value + "\0");
                error = RegSetValueExW(handle, name, 0, RegSz, data, data.Length);
                if (error != 0) throw new InvalidOperationException("RegSetValueEx failed: " + error);
            }
            finally { RegCloseKey(handle); }
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegCreateKeyExW(IntPtr key, string subKey, int reserved, string className, int options,
            int access, IntPtr security, out IntPtr result, out int disposition);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegSetValueExW(IntPtr key, string valueName, int reserved, int type, byte[] data, int size);

        [DllImport("advapi32.dll")]
        private static extern int RegCloseKey(IntPtr key);
    }
}
