using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking.Dtos;

namespace Noddsay.Networking
{
    // Website 게임 시작 → this app (docs/development/web-unity-handoff.md, Stories S15P31A206-201 and -218).
    // The launch URL carries only the request id. This app proves itself with its own PKCE pair and receives a session
    // once the signed-in website approves; the verifier stays in memory and is never logged.
    public sealed class DesktopLaunchClient
    {
        public const string Scheme = "noddsay";
        // The guide asks for at least 3 seconds between tries; a launch request lives at most 180 seconds.
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(180);

        private readonly ApiClient api;
        private readonly AuthSessionManager auth;
        private readonly Func<TimeSpan, CancellationToken, Task> delay;
        private readonly Func<DateTimeOffset> now;

        public DesktopLaunchClient(ApiClient api, AuthSessionManager auth,
            Func<TimeSpan, CancellationToken, Task> delay = null, Func<DateTimeOffset> now = null)
        {
            this.api = api; this.auth = auth;
            this.delay = delay ?? Task.Delay;
            this.now = now ?? (() => DateTimeOffset.UtcNow);
        }

        // The request id of noddsay://launch?requestId=<uuid> among the process arguments; null for any other start.
        public static Guid? FindLaunchId(IEnumerable<string> args)
        {
            foreach (string arg in args ?? Array.Empty<string>())
            {
                if (arg == null || !Uri.TryCreate(arg.Trim(), UriKind.Absolute, out var uri)) continue;
                if (uri.Scheme != Scheme || uri.Host != "launch" || (uri.AbsolutePath != "/" && uri.AbsolutePath != "")) continue;
                const string key = "?requestId=";
                if (uri.Query.StartsWith(key, StringComparison.Ordinal) && uri.Query.IndexOf('&') < 0
                    && Guid.TryParseExact(uri.Query.Substring(key.Length), "D", out var id)) return id;
            }
            return null;
        }

        // First 12 hex digits of SHA-256(ASCII(challenge)), upper case in groups of four, as the server computes it.
        public static string ConfirmationCode(string challenge)
        {
            byte[] hash;
            using (var sha = SHA256.Create()) hash = sha.ComputeHash(Encoding.ASCII.GetBytes(challenge));
            string hex = BitConverter.ToString(hash, 0, 6).Replace("-", "");
            return hex.Substring(0, 4) + "-" + hex.Substring(4, 4) + "-" + hex.Substring(8, 4);
        }

        // Binds this app to the request, waits for the website's approval and adopts the issued session.
        // Throws ApiException for a refused request (expired, used, bound to another app) and TimeoutException when
        // no approval arrives in time; either way the player starts again from the website.
        public async Task<User> SignInAsync(Guid launchId, CancellationToken ct = default)
        {
            string verifier = GoogleLoginClient.RandomValue();
            string challenge = GoogleLoginClient.Challenge(verifier);
            string path = "/auth/desktop/launches/" + launchId.ToString("D");
            // Measured on this PC only: the server's expiresAt is not compared with the local clock, which may be off.
            // An expired request ends the loop anyway with 401 LAUNCH_INVALID.
            DateTimeOffset giveUp = now() + MaxWait;

            var bound = await Retry(() => api.SendAsync<DesktopLaunchStatus>("POST", path + "/bind",
                new DesktopBindRequest { codeChallenge = challenge }, cancellation: ct), giveUp, ct).ConfigureAwait(false);
            if (bound.confirmationCode != ConfirmationCode(challenge))
                throw new ApiException(409, new ApiError { code = "LAUNCH_CONFIRMATION_MISMATCH" });

            while (true)
            {
                try
                {
                    return await Retry(() => auth.ExchangeDesktopLaunchAsync(path + "/exchange", verifier, ct), giveUp, ct).ConfigureAwait(false);
                }
                catch (ApiException e) when (e.StatusCode == 409 && e.Error?.code == "LAUNCH_APPROVAL_REQUIRED")
                {
                    await Wait(PollInterval, giveUp, ct).ConfigureAwait(false);
                }
            }
        }

        // Repeats a request that never reached a decision: no connection, a timeout, 429, or a gateway/API restart
        // (502/503/504, e.g. during a deploy).
        private async Task<T> Retry<T>(Func<Task<T>> send, DateTimeOffset giveUp, CancellationToken ct)
        {
            while (true)
            {
                TimeSpan wait;
                try { return await send().ConfigureAwait(false); }
                catch (ApiException e) when (e.StatusCode == 429 || e.StatusCode == 502 || e.StatusCode == 503 || e.StatusCode == 504)
                {
                    wait = e.RetryAfter is TimeSpan after && after > PollInterval ? after : PollInterval;
                }
                catch (HttpRequestException) { wait = PollInterval; }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { wait = PollInterval; }
                await Wait(wait, giveUp, ct).ConfigureAwait(false);
            }
        }

        private Task Wait(TimeSpan wait, DateTimeOffset giveUp, CancellationToken ct)
        {
            if (now() + wait > giveUp) throw new TimeoutException("The website did not approve this launch in time.");
            return delay(wait, ct);
        }
    }
}

namespace Noddsay.Networking.Dtos
{
    public sealed class DesktopBindRequest { public string codeChallenge; }
    public sealed class DesktopExchangeRequest { public string codeVerifier; public override string ToString() => "DesktopExchangeRequest[redacted]"; }
    public sealed class DesktopLaunchStatus { public string launchId, status, confirmationCode, expiresAt; }
}
