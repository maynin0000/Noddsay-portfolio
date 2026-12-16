using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;

// In-game mandatory update (S15P31A206-264): decision, installer rules, download checks and the pending marker.
static class ClientUpdateChecks
{
    private static int count;
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); count++; }

    private const string Api = "https://k15a206.p.ssafy.io/api/v1";
    private static ClientRelease Release(string version = "1.3.1", string url = null, byte[] body = null) => new ClientRelease
    {
        platform = "WINDOWS", architecture = "X64", version = version,
        downloadUrl = url ?? "https://k15a206.p.ssafy.io/download/noddsay-setup-" + version + ".exe",
        sha256 = body == null ? new string('0', 64) : Sha(body), sizeBytes = body?.Length ?? 1
    };
    private static string Sha(byte[] body) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(body)).Replace("-", "").ToLowerInvariant(); }

    private sealed class Server : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> answer;
        public int Calls;
        public Server(Func<HttpRequestMessage, HttpResponseMessage> answer) { this.answer = answer; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Calls++; return Task.FromResult(answer(request)); }
    }
    private static HttpResponseMessage Bytes(byte[] body) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    internal static async Task<int> Run()
    {
        // Decision: any difference installs the registered version, so a rollback row brings games back down too.
        Check(!ClientUpdate.NeedsUpdate(Release("1.3.0"), "1.3.0"), "same version continues");
        Check(ClientUpdate.NeedsUpdate(Release("1.3.1"), "1.3.0"), "newer registered version updates");
        Check(ClientUpdate.NeedsUpdate(Release("1.3.0"), "1.3.1"), "older registered version (rollback) updates down");
        Check(!ClientUpdate.NeedsUpdate(null, "1.3.0"), "no release continues");

        // Installable releases only; anything else is treated like a failed check.
        Check(ClientUpdate.IsInstallable(Release(), Api, out _), "versioned installer on the API host");
        Check(!ClientUpdate.IsInstallable(Release("1.1.1", "https://k15a206.p.ssafy.io/download/noddsay-win64.zip"), Api, out string zip) && zip.Contains("not an installer"),
            "an older zip row is never downloaded and run");
        Check(!ClientUpdate.IsInstallable(Release("1.3.1", "https://k15a206.p.ssafy.io/download/noddsay-setup.exe"), Api, out _), "fixed installer name refused");
        Check(!ClientUpdate.IsInstallable(Release("1.3.1", "https://k15a206.p.ssafy.io/download/noddsay-setup-1.3.0.exe"), Api, out _), "file name must carry the registered version");
        Check(!ClientUpdate.IsInstallable(Release("1.3.1", "https://evil.example/download/noddsay-setup-1.3.1.exe"), Api, out string host) && host.Contains("API host"),
            "other host refused");
        Check(!ClientUpdate.IsInstallable(Release("1.3.1", "http://k15a206.p.ssafy.io/download/noddsay-setup-1.3.1.exe"), Api, out _), "plain http refused");
        Check(!ClientUpdate.IsInstallable(Release("1.3.1", "https://k15a206.p.ssafy.io:8443/download/noddsay-setup-1.3.1.exe"), Api, out _), "other port refused");
        Check(!ClientUpdate.IsInstallable(Release("1.3.1", "https://k15a206.p.ssafy.io/download/noddsay-setup-1.3.1.exe?x=1"), Api, out _), "query refused");
        Check(!ClientUpdate.IsInstallable(Release("1.3"), Api, out _) && !ClientUpdate.IsInstallable(Release("01.3.1"), Api, out _)
            && !ClientUpdate.IsInstallable(Release("1.3.1-test"), Api, out _), "version must be x.y.z like the server");
        Check(ClientUpdate.IsInstallable(Release("0.0.2"), "http://localhost:8081/api/v1", out _), "local loopback API may use the production installer host");
        Check(!ClientUpdate.IsInstallable(Release("0.0.2", "https://k15a206.p.ssafy.io/download/test/noddsay-setup-0.0.2.exe"), "http://localhost:8081/api/v1", out _),
            "local tests still need the release path");
        Check(!ClientUpdate.IsInstallable(null, Api, out _), "missing release");

        // Installer switches: progress window without Cancel, close the old game, reopen with the same launch request.
        string args = ClientUpdate.InstallerArguments(Guid.Parse("55555555-5555-4555-8555-555555555555"), @"C:\Temp\noddsay update\install-1.3.1.log");
        Check(args == "/SILENT /NOCANCEL /NORESTART /CLOSEAPPLICATIONS /LOG=\"C:\\Temp\\noddsay update\\install-1.3.1.log\" "
            + "/LAUNCH=\"noddsay://launch?requestId=55555555-5555-4555-8555-555555555555\"", "installer arguments");
        Check(DesktopLaunchClient.FindLaunchId(new[] { "noddsay://launch?requestId=55555555-5555-4555-8555-555555555555" }) != null,
            "the relaunch address is one the game accepts");

        string folder = Path.Combine(Path.GetTempPath(), "noddsay-update-checks-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Download: verified file under the versioned name, nothing else left behind.
            byte[] body = new byte[200_000];
            new Random(7).NextBytes(body);
            var ok = new Server(_ => Bytes(body));
            double last = 0;
            string path = await ClientUpdate.DownloadAsync(Release("1.3.1", body: body), folder, new Progress(v => last = v), CancellationToken.None, ok);
            Check(path == ClientUpdate.InstallerPath(folder, "1.3.1") && File.Exists(path), "verified installer path");
            Check(File.ReadAllBytes(path).Length == body.Length && Math.Abs(last - 1) < 1e-9, "full file and progress reach 100%");
            Check(Directory.GetFiles(folder, "*.part").Length == 0, "no partial file after success");

            var wrongHash = Release("1.3.2", body: body);
            wrongHash.sha256 = new string('a', 64);
            await Refused(wrongHash, folder, new Server(_ => Bytes(body)), "SHA-256 mismatch is refused");
            await Refused(Release("1.3.3", body: new byte[10]), folder, new Server(_ => Bytes(body)), "a larger download than the release is refused");
            await Refused(Release("1.3.4", body: body), folder, new Server(_ =>
            {
                var moved = new HttpResponseMessage(HttpStatusCode.Found);
                moved.Headers.Location = new Uri("https://evil.example/x.exe");
                return moved;
            }), "a 302 answer is a failed download (the real handler also has AllowAutoRedirect=false)");
            await Refused(Release("1.3.5", body: body), folder, new Server(_ => new HttpResponseMessage(HttpStatusCode.NotFound)), "missing file is refused");
            foreach (string version in new[] { "1.3.2", "1.3.3", "1.3.4", "1.3.5" })
                Check(!File.Exists(ClientUpdate.InstallerPath(folder, version)) && !File.Exists(ClientUpdate.InstallerPath(folder, version) + ".part"),
                    "refused download leaves no file: " + version);

            // Pending marker: one attempt per update, then the next start decides afresh.
            Check(PendingMarker.Check(folder, "1.3.0") == PendingMarker.Result.None, "no marker");
            PendingMarker.Write(folder, "1.3.1");
            Check(PendingMarker.Check(folder, "1.3.1") == PendingMarker.Result.Installed, "update installed");
            Check(PendingMarker.Check(folder, "1.3.1") == PendingMarker.Result.None, "marker read once");
            PendingMarker.Write(folder, "1.3.1");
            Check(PendingMarker.Check(folder, "1.3.0") == PendingMarker.Result.Failed, "still the old version: failed, no second download");
            Check(PendingMarker.Check(folder, "1.3.0") == PendingMarker.Result.None, "after the notice the next start checks again");

            // Clean-up removes installers and partial files but keeps the marker for the next start.
            PendingMarker.Write(folder, "1.3.1");
            File.WriteAllText(Path.Combine(folder, "noddsay-setup-9.9.9.exe.part"), "x");
            ClientUpdate.CleanUp(folder);
            Check(Directory.GetFiles(folder, "noddsay-setup-*").Length == 0, "installers removed");
            Check(File.Exists(PendingMarker.PathIn(folder)), "marker kept by clean-up");
            ClientUpdate.CleanUp(Path.Combine(folder, "missing"));
            Check(!Directory.Exists(Path.Combine(folder, "missing")), "clean-up of a missing folder neither fails nor creates it");

            // A connection that stops sending fails after the idle limit instead of freezing at 0%.
            var stalled = new Server(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) });
            var started = DateTime.UtcNow;
            try
            {
                await ClientUpdate.DownloadAsync(Release("1.3.6", body: body), folder, null, CancellationToken.None, stalled, TimeSpan.FromMilliseconds(300));
                throw new Exception("stalled download finished");
            }
            catch (TimeoutException) { count++; }
            Check(DateTime.UtcNow - started < TimeSpan.FromSeconds(10), "stall detected promptly");
            Check(!File.Exists(ClientUpdate.InstallerPath(folder, "1.3.6") + ".part"), "stalled download leaves no file");

            // Closing the game cancels the download as a cancellation, not as a stall.
            using (var closing = new CancellationTokenSource())
            {
                var slow = new Server(_ => { closing.Cancel(); return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) }; });
                try { await ClientUpdate.DownloadAsync(Release("1.3.7", body: body), folder, null, closing.Token, slow); throw new Exception("cancelled download finished"); }
                catch (OperationCanceledException) { count++; }
            }
            // Closing while data is already arriving (the stream is closed under the read) is also a cancellation.
            using (var closing = new CancellationTokenSource())
            {
                var trickle = new Server(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream(1000)) });
                try
                {
                    await ClientUpdate.DownloadAsync(Release("1.3.8", body: body), folder, new Progress(_ => closing.Cancel()), closing.Token, trickle);
                    throw new Exception("download closed mid-stream finished");
                }
                catch (OperationCanceledException) { count++; }
                Check(!File.Exists(ClientUpdate.InstallerPath(folder, "1.3.8") + ".part"), "closed mid-stream leaves no file");
            }
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        return count;
    }

    private static async Task Refused(ClientRelease release, string folder, HttpMessageHandler server, string name)
    {
        try
        {
            await ClientUpdate.DownloadAsync(release, folder, null, CancellationToken.None, server);
        }
        catch (Exception e) when (e is InvalidDataException || e is HttpRequestException) { count++; return; }
        throw new Exception(name);
    }

    // Sends the first bytes (if any) and then nothing until cancelled, like a connection that went quiet.
    private sealed class StalledStream : Stream
    {
        private int remaining;
        public StalledStream(int first = 0) { remaining = first; }
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
        {
            if (remaining > 0) { int n = Math.Min(count, remaining); remaining -= n; return n; }
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class Progress : IProgress<double>
    {
        private readonly Action<double> store;
        public Progress(Action<double> store) { this.store = store; }
        public void Report(double value) => store(value);
    }
}
