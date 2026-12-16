using System;
using System.Collections;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;
using Noddsay.Networking.Services;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Noddsay.Core
{
    /// <summary>
    /// Mandatory update before the website's launch request is bound (S15P31A206-264). WebLaunchGate runs this first:
    /// binding fixes the request to this process's PKCE pair, so the updated game could not use it afterwards.
    /// A failed or unusable check lets the game continue; only a confirmed different version blocks it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ClientUpdateGate : MonoBehaviour
    {
        private const float NoticeSeconds = 4f;
        private const float HandOffSeconds = 0.5f;
        private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(10);

        /// <summary>True when the game may go on to sign in; false when it is quitting.</summary>
        public bool Continue { get; private set; }

        private string notice;
        private string primary, secondary; // button labels; null hides the button
        private int choice;                // 0 none, 1 primary, 2 secondary
        private volatile float progress = -1; // written by the download task, read by OnGUI
        private CancellationTokenSource lifetime;

        public IEnumerator Run(Guid launchId, string apiBaseUrl, string siteUrl)
        {
            string folder = ClientUpdate.Folder;
            try { ClientUpdate.CleanUp(folder); }
            catch (Exception e) { Debug.LogWarning("[Update] Could not clean the update folder: " + e.Message); }

            if (PendingMarker.Check(folder, Application.version) == PendingMarker.Result.Failed)
            {
                // Try once per update: a second automatic download would repeat the same failure on every start.
                Debug.LogWarning("[Update] The last update did not install; the game is still " + Application.version + ".");
                yield return Leave("업데이트를 마치지 못했어요.\n웹사이트에서 설치 파일을 다시 받아 주세요.", siteUrl + "#download");
                yield break;
            }

            // Up to 10 seconds; without a notice nothing would be drawn (no camera renders yet).
            Show("버전을 확인하는 중이에요.", null, null);
            lifetime = new CancellationTokenSource();
            Task<ClientRelease> check;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token))
            {
                timeout.CancelAfter(CheckTimeout);
                check = new ReleaseApi(AppSession.Api).LatestAsync(ClientUpdate.Platform, ClientUpdate.Architecture, timeout.Token);
                while (!check.IsCompleted) yield return null;
            }
            if (check.Status != TaskStatus.RanToCompletion)
            {
                string why = check.IsCanceled ? "timed out" : check.Exception?.GetBaseException().Message;
                Debug.LogWarning("[Update] Version check failed, continuing: " + why);
                Continue = true;
                yield break;
            }
            ClientRelease latest = check.Result;
            if (!ClientUpdate.NeedsUpdate(latest, Application.version)) { Continue = true; yield break; }
            if (!ClientUpdate.IsInstallable(latest, apiBaseUrl, out string reason))
            {
                Debug.LogWarning("[Update] Release " + latest.version + " cannot be installed here, continuing: " + reason);
                Continue = true;
                yield break;
            }
            yield return Install(latest, launchId, folder);
        }

        // Not named Update: Unity would treat that as the per-frame message.
        private IEnumerator Install(ClientRelease release, Guid launchId, string folder)
        {
            yield return Ask("새 버전(" + release.version + ")이 나왔어요.\n업데이트해야 게임을 시작할 수 있어요.", "업데이트", "닫기");
            while (true)
            {
                if (choice != 1) { Application.Quit(); yield break; }

                Show("새 버전을 받는 중이에요.", null, null);
                progress = 0;
                Task<string> download = ClientUpdate.DownloadAsync(release, folder, new LatestValue(value => progress = (float)value), lifetime.Token);
                while (!download.IsCompleted) yield return null;
                progress = -1;
                if (download.Status != TaskStatus.RanToCompletion)
                {
                    Exception failure = download.Exception?.GetBaseException();
                    Debug.LogWarning("[Update] Download failed: " + (failure?.Message ?? "cancelled"));
                    yield return Ask(failure is System.IO.InvalidDataException
                        ? "받은 파일이 올바르지 않아요.\n다시 시도해 주세요."
                        : "새 버전을 받지 못했어요.\n인터넷 연결을 확인하고 다시 시도해 주세요.", "다시 시도", "닫기");
                    continue;
                }

                // C# does not allow yield inside catch, so the failure is kept and handled below.
                string startError = null;
                try
                {
                    string log = System.IO.Path.Combine(folder, "install-" + release.version + ".log");
                    using (Process.Start(new ProcessStartInfo(download.Result, ClientUpdate.InstallerArguments(launchId, log))
                    {
                        UseShellExecute = false, WorkingDirectory = folder
                    })) { }
                }
                catch (Exception e) { startError = e.Message; }
                if (startError != null)
                {
                    Debug.LogWarning("[Update] Could not start the installer: " + startError);
                    yield return Ask("설치 프로그램을 실행하지 못했어요.\n다시 시도해 주세요.", "다시 시도", "닫기");
                    continue;
                }

                // The installer is running: a marker failure must not offer 다시 시도 and start a second installer.
                try { PendingMarker.Write(folder, release.version); }
                catch (Exception e) { Debug.LogWarning("[Update] Could not write the pending marker: " + e.Message); }

                // The installer closes this game if it is still exiting, then reopens the new one with the same request.
                Show("업데이트를 설치하는 중이에요.\n설치가 끝나면 게임이 다시 열려요.", null, null);
                yield return new WaitForSecondsRealtime(HandOffSeconds);
                Application.Quit();
                yield break;
            }
        }

        private IEnumerator Leave(string message, string url)
        {
            Show(message, null, null);
            yield return new WaitForSecondsRealtime(NoticeSeconds);
            Application.OpenURL(url);
            yield return new WaitForSecondsRealtime(HandOffSeconds);
            Application.Quit();
        }

        private IEnumerator Ask(string message, string yes, string no)
        {
            Show(message, yes, no);
            choice = 0;
            while (choice == 0) yield return null;
        }

        private void Show(string message, string yes, string no)
        {
            notice = message;
            primary = yes;
            secondary = no;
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
            int clicked = LaunchScreen.Draw(notice, progress, primary, secondary);
            if (clicked != 0) choice = clicked;
        }

        // Stores the latest value without posting to the main thread for every downloaded chunk.
        private sealed class LatestValue : IProgress<double>
        {
            private readonly Action<double> store;
            public LatestValue(Action<double> store) { this.store = store; }
            public void Report(double value) => store(value);
        }
    }
}
