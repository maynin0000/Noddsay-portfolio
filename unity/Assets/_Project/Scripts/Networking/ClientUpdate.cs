using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking.Dtos;
using Noddsay.Networking.Services;

namespace Noddsay.Networking
{
    // In-game mandatory update (S15P31A206-264, docs/development/client-installer-update.md). Started from the website's
    // 게임 시작, the app compares its version with the server's active release before binding the launch request, downloads
    // that release's installer, checks size and SHA-256, and runs it with the same launch address so the new game can
    // continue the sign-in. Nothing here touches UnityEngine so the checks run in tests/UnityApi.
    public static class ClientUpdate
    {
        public const string Platform = "WINDOWS";
        public const string Architecture = "X64";
        private static readonly Regex VersionPattern = new Regex(@"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z");

        // %TEMP%\noddsay-update: downloaded installers, the install log and the pending marker.
        public static string Folder => Path.Combine(Path.GetTempPath(), "noddsay-update");

        // The registered version is the source of truth: any difference, higher or lower, means install it, so turning off
        // a release row (rollback) brings installed games back to the previous version too.
        public static bool NeedsUpdate(ClientRelease latest, string currentVersion) =>
            latest != null && !string.Equals(latest.version, currentVersion, StringComparison.Ordinal);

        // Whether this release can be installed by the game. A release that cannot (an older zip row, a foreign host, a
        // malformed version) is treated like a failed check: the game continues instead of locking everyone out.
        public static bool IsInstallable(ClientRelease release, string apiBaseUrl, out string reason)
        {
            reason = null;
            if (release == null) { reason = "no release"; return false; }
            if (release.version == null || !VersionPattern.IsMatch(release.version)) { reason = "version is not x.y.z"; return false; }
            if (!Uri.TryCreate(release.downloadUrl, UriKind.Absolute, out var url) || url.Scheme != "https"
                || !string.IsNullOrEmpty(url.Query) || !string.IsNullOrEmpty(url.Fragment) || !string.IsNullOrEmpty(url.UserInfo))
            { reason = "download address is not a plain https URL"; return false; }
            // Versioned, never overwritten installer names: a fixed name could change under a registered SHA-256.
            if (url.AbsolutePath != "/download/noddsay-setup-" + release.version + ".exe") { reason = "not an installer: " + url.AbsolutePath; return false; }
            // Only installers from the API's own host. A loopback API is the local update test, which uses the real files.
            if (!Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var api)) { reason = "unknown API address"; return false; }
            if (!api.IsLoopback && (!string.Equals(url.Host, api.Host, StringComparison.OrdinalIgnoreCase) || url.Port != api.Port))
            { reason = "installer host " + url.Authority + " is not the API host"; return false; }
            return true;
        }

        // Inno Setup switches (installer/noddsay.iss): a progress window without Cancel (a cancelled update would leave the
        // data folder deleted), close the quitting game, and reopen the new one with the website's launch request.
        public static string InstallerArguments(Guid launchId, string logPath) =>
            "/SILENT /NOCANCEL /NORESTART /CLOSEAPPLICATIONS /LOG=\"" + logPath + "\" /LAUNCH=\""
            + DesktopLaunchClient.Scheme + "://launch?requestId=" + launchId.ToString("D") + "\"";

        public static string InstallerPath(string folder, string version) => Path.Combine(folder, "noddsay-setup-" + version + ".exe");

        // Removes installers left from an earlier update. The pending marker stays for PendingMarker.Check.
        public static void CleanUp(string folder)
        {
            if (!Directory.Exists(folder)) return;
            foreach (string pattern in new[] { "noddsay-setup-*.exe", "*.part" })
                foreach (string file in Directory.GetFiles(folder, pattern))
                {
                    try { File.Delete(file); }
                    catch (IOException) { } // Still in use (the installer finishing); the next start removes it.
                    catch (UnauthorizedAccessException) { }
                }
        }

        // A stalled connection fails after this long without data, so the player gets 다시 시도 instead of a frozen 0%.
        public static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(30);

        // Downloads the release's installer into the folder and returns its path once size and SHA-256 match.
        // Redirects are refused so the file comes from the checked address. Throws on any failure and leaves no file:
        // InvalidDataException for a wrong file, TimeoutException for a stalled one, HttpRequestException otherwise.
        public static async Task<string> DownloadAsync(ClientRelease release, string folder, IProgress<double> progress,
            CancellationToken ct, HttpMessageHandler handler = null, TimeSpan? idleTimeout = null)
        {
            Directory.CreateDirectory(folder);
            string target = InstallerPath(folder, release.version);
            string part = target + ".part";
            TimeSpan idle = idleTimeout ?? IdleTimeout;
            var watchdog = CancellationTokenSource.CreateLinkedTokenSource(ct);
            try
            {
                using (var http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false }))
                {
                    // The whole file may take minutes; only a pause without data counts as a failure.
                    http.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
                    watchdog.CancelAfter(idle);
                    using (var response = await http.GetAsync(release.downloadUrl, HttpCompletionOption.ResponseHeadersRead, watchdog.Token).ConfigureAwait(false))
                    // Some stream implementations ignore the token while blocked; closing the response ends the read.
                    using (watchdog.Token.Register(response.Dispose))
                    {
                        if (response.StatusCode != HttpStatusCode.OK)
                            throw new HttpRequestException("Download answered " + (int)response.StatusCode + ".");
                        using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            var buffer = new byte[81920];
                            long received = 0;
                            int read;
                            while ((read = await input.ReadAsync(buffer, 0, buffer.Length, watchdog.Token).ConfigureAwait(false)) > 0)
                            {
                                watchdog.CancelAfter(idle);
                                received += read;
                                if (received > release.sizeBytes) throw new InvalidDataException("The download is larger than the release.");
                                await output.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
                                progress?.Report((double)received / release.sizeBytes);
                            }
                        }
                    }
                }
                // Received in full; hashing a large file may take longer than the idle limit.
                watchdog.CancelAfter(System.Threading.Timeout.InfiniteTimeSpan);
                if (!ReleaseApi.VerifyFile(part, release)) throw new InvalidDataException("The download does not match the release's size and SHA-256.");
                if (File.Exists(target)) File.Delete(target);
                File.Move(part, target);
                return target;
            }
            catch (Exception e) when (watchdog.IsCancellationRequested && !ct.IsCancellationRequested && !(e is InvalidDataException))
            {
                // Only the watchdog fired (cancelled read or closed stream): a stall, not the player closing the game.
                Delete(part);
                throw new TimeoutException("No data for " + idle.TotalSeconds + " seconds.", e);
            }
            catch (Exception e) when (ct.IsCancellationRequested && !(e is OperationCanceledException))
            {
                // The game is closing; whatever the closed stream threw, report it as the cancellation it is.
                Delete(part);
                throw new OperationCanceledException("The download was cancelled.", e, ct);
            }
            catch
            {
                Delete(part);
                throw;
            }
            finally
            {
                watchdog.Dispose();
            }
        }

        private static void Delete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // Written right after the installer starts; read on the next website start. If the game still is not the version it
    // tried to install, the update failed (or the registered version does not match the build): say so once instead of
    // downloading again on every start.
    public static class PendingMarker
    {
        public enum Result { None, Installed, Failed }

        public static string PathIn(string folder) => Path.Combine(folder, "pending.txt");

        public static void Write(string folder, string expectedVersion)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(PathIn(folder), expectedVersion);
        }

        // Reads and removes the marker, so the next start decides afresh.
        public static Result Check(string folder, string currentVersion)
        {
            string path = PathIn(folder);
            if (!File.Exists(path)) return Result.None;
            string expected;
            try { expected = File.ReadAllText(path).Trim(); File.Delete(path); }
            catch (IOException) { return Result.None; }
            catch (UnauthorizedAccessException) { return Result.None; }
            return string.Equals(expected, currentVersion, StringComparison.Ordinal) ? Result.Installed : Result.Failed;
        }
    }
}
