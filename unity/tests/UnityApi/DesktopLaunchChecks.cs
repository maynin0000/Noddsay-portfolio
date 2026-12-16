using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;

// Website 게임 시작 → app handoff (S15P31A206-218) against a scripted server.
static class DesktopLaunchChecks
{
    private static int count;
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); count++; }
    private static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK)
        => new HttpResponseMessage(status) { Content = new StringContent(JsonConvert.SerializeObject(body)) };
    private static HttpResponseMessage Error(HttpStatusCode status, string code, int? retryAfter = null)
    {
        var response = Json(new { code, message = code, details = new object[0] }, status);
        if (retryAfter != null) response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfter.Value));
        return response;
    }
    private static AuthSession Session() => new AuthSession { tokenType = "Bearer", accessToken = "launch-access", refreshToken = "launch-refresh",
        user = new User { userId = "web-user", displayName = "웹 계정" } };

    private const string Id = "55555555-5555-4555-8555-555555555555";

    internal static async Task<int> Run()
    {
        Check(DesktopLaunchClient.FindLaunchId(new[] { "noddsay.exe", "noddsay://launch?requestId=" + Id }) == Guid.Parse(Id), "launch URL argument");
        Check(DesktopLaunchClient.FindLaunchId(new[] { "noddsay://launch/?requestId=" + Id.ToUpperInvariant() }) == Guid.Parse(Id), "trailing slash and upper case id");
        Check(DesktopLaunchClient.FindLaunchId(new[] { "noddsay.exe" }) == null, "direct start has no launch");
        Check(DesktopLaunchClient.FindLaunchId(null) == null, "no arguments");
        Check(DesktopLaunchClient.FindLaunchId(new[] { "noddsay://launch?requestId=" + Id + "&apiUrl=https://evil.example" }) == null, "extra parameters refused");
        Check(DesktopLaunchClient.FindLaunchId(new[] { "noddsay://other?requestId=" + Id }) == null, "other host refused");
        Check(DesktopLaunchClient.FindLaunchId(new[] { "https://launch?requestId=" + Id }) == null, "other scheme refused");
        Check(DesktopLaunchClient.FindLaunchId(new[] { "noddsay://launch?requestId=not-a-uuid" }) == null, "invalid id refused");
        // Independent vector: SHA-256 of the RFC 7636 S256 challenge, first 12 hex digits (computed with Node crypto).
        Check(DesktopLaunchClient.ConfirmationCode("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM") == "0D29-9B1E-B548", "confirmation code vector");

        await HappyPath();
        await RefusedLaunch();
        await MismatchedCode();
        await NoApproval();
        await SkewedClock();
        await GatewayRestart();
        return count;
    }

    // Bind once, wait through two pending approvals and a 429, then adopt the session.
    private static async Task HappyPath()
    {
        string challenge = null, verifier = null;
        int exchanges = 0;
        var waits = new List<TimeSpan>();
        using var api = new ApiClient("https://api.example/api/v1", new Handler(async (request, ct) =>
        {
            string path = request.RequestUri.AbsolutePath;
            var body = JObject.Parse(await request.Content.ReadAsStringAsync());
            Check(request.Headers.Authorization == null, "handoff requests carry no bearer token");
            if (path == "/api/v1/auth/desktop/launches/" + Id + "/bind")
            {
                challenge = (string)body["codeChallenge"];
                Check(challenge != null && challenge.Length == 43, "S256 challenge is 43 base64url characters");
                return Json(new { launchId = Id, status = "AWAITING_APPROVAL", confirmationCode = DesktopLaunchClient.ConfirmationCode(challenge), expiresAt = "2030-01-01T00:03:00Z" });
            }
            Check(path == "/api/v1/auth/desktop/launches/" + Id + "/exchange", "exchange path");
            verifier = (string)body["codeVerifier"];
            exchanges++;
            if (exchanges <= 2) return Error(HttpStatusCode.Conflict, "LAUNCH_APPROVAL_REQUIRED");
            if (exchanges == 3) return Error((HttpStatusCode)429, "RATE_LIMITED", 7);
            return Json(Session());
        }));
        var store = new MemoryRefreshTokenStore();
        var auth = new AuthSessionManager(api, store);
        var client = new DesktopLaunchClient(api, auth, (wait, ct) => { waits.Add(wait); return Task.CompletedTask; },
            () => DateTimeOffset.Parse("2030-01-01T00:00:00Z"));
        var user = await client.SignInAsync(Guid.Parse(Id));
        Check(user.userId == "web-user" && auth.CurrentUser?.userId == "web-user", "session adopted after approval");
        Check(store.Load() == "launch-refresh", "refresh token goes to the configured store");
        Check(GoogleLoginClient.Challenge(verifier) == challenge, "exchange proves the bound challenge");
        Check(exchanges == 4, "polls until approved");
        Check(waits.Count == 3 && waits[0] == TimeSpan.FromSeconds(3) && waits[1] == TimeSpan.FromSeconds(3) && waits[2] == TimeSpan.FromSeconds(7),
            "waits 3 s between polls and honours Retry-After");
        Check(new DesktopExchangeRequest { codeVerifier = verifier }.ToString().IndexOf(verifier, StringComparison.Ordinal) < 0, "verifier is redacted");
    }

    // A used or expired request (401 LAUNCH_INVALID) ends at once and leaves no session.
    private static async Task RefusedLaunch()
    {
        using var api = new ApiClient("https://api.example/api/v1", new Handler((request, ct) =>
            Task.FromResult(Error(HttpStatusCode.Unauthorized, "LAUNCH_INVALID"))));
        var auth = new AuthSessionManager(api);
        try { await new DesktopLaunchClient(api, auth, (w, ct) => Task.CompletedTask).SignInAsync(Guid.Parse(Id)); throw new Exception("refused launch accepted"); }
        catch (ApiException e) { Check(e.Error?.code == "LAUNCH_INVALID" && auth.CurrentUser == null, "refused launch ends without session"); }
    }

    // A status whose code is not ours means the request is bound to something else: never exchange.
    private static async Task MismatchedCode()
    {
        int exchanges = 0;
        using var api = new ApiClient("https://api.example/api/v1", new Handler((request, ct) =>
        {
            if (request.RequestUri.AbsolutePath.EndsWith("/exchange")) { exchanges++; return Task.FromResult(Json(Session())); }
            return Task.FromResult(Json(new { launchId = Id, status = "AWAITING_APPROVAL", confirmationCode = "0000-0000-0000", expiresAt = "2030-01-01T00:03:00Z" }));
        }));
        var auth = new AuthSessionManager(api);
        try { await new DesktopLaunchClient(api, auth, (w, ct) => Task.CompletedTask).SignInAsync(Guid.Parse(Id)); throw new Exception("foreign code accepted"); }
        catch (ApiException e) { Check(e.Error?.code == "LAUNCH_CONFIRMATION_MISMATCH" && exchanges == 0 && auth.CurrentUser == null, "foreign confirmation code stops before exchange"); }
    }

    // Without approval: the server's expiry (401 LAUNCH_INVALID) ends the wait; failing that, 180 s on this PC's clock.
    private static async Task NoApproval()
    {
        var clock = DateTimeOffset.Parse("2030-01-01T00:00:00Z");
        int exchanges = 0;
        using (var api = new ApiClient("https://api.example/api/v1", Unapproved(() => exchanges++, () => exchanges > 10)))
        {
            var auth = new AuthSessionManager(api);
            var client = new DesktopLaunchClient(api, auth, (wait, ct) => { clock += wait; return Task.CompletedTask; }, () => clock);
            try { await client.SignInAsync(Guid.Parse(Id)); throw new Exception("expired launch accepted"); }
            catch (ApiException e) { Check(e.Error?.code == "LAUNCH_INVALID" && exchanges == 11 && auth.CurrentUser == null, "server expiry ends the wait"); }
        }

        clock = DateTimeOffset.Parse("2030-01-01T00:00:00Z");
        exchanges = 0;
        using (var api = new ApiClient("https://api.example/api/v1", Unapproved(() => exchanges++, () => false)))
        {
            var auth = new AuthSessionManager(api);
            var client = new DesktopLaunchClient(api, auth, (wait, ct) => { clock += wait; return Task.CompletedTask; }, () => clock);
            try { await client.SignInAsync(Guid.Parse(Id)); throw new Exception("unapproved launch accepted"); }
            catch (TimeoutException) { Check(exchanges == 61 && auth.CurrentUser == null, "local 180 s limit (tries at 0, 3, …, 180 s)"); }
        }
    }

    // A PC clock 9 hours ahead must not matter: the server's expiresAt (already "past" locally) is not used.
    private static async Task SkewedClock()
    {
        int exchanges = 0;
        using var api = new ApiClient("https://api.example/api/v1", new Handler(async (request, ct) =>
        {
            if (request.RequestUri.AbsolutePath.EndsWith("/bind"))
            {
                var body = JObject.Parse(await request.Content.ReadAsStringAsync());
                return Json(new { launchId = Id, status = "AWAITING_APPROVAL", confirmationCode = DesktopLaunchClient.ConfirmationCode((string)body["codeChallenge"]), expiresAt = "2030-01-01T00:03:00Z" });
            }
            return ++exchanges < 3 ? Error(HttpStatusCode.Conflict, "LAUNCH_APPROVAL_REQUIRED") : Json(Session());
        }));
        var clock = DateTimeOffset.Parse("2030-01-01T09:00:00Z");
        var auth = new AuthSessionManager(api);
        var user = await new DesktopLaunchClient(api, auth, (wait, ct) => { clock += wait; return Task.CompletedTask; }, () => clock).SignInAsync(Guid.Parse(Id));
        Check(user.userId == "web-user" && exchanges == 3, "signs in although the PC clock is ahead of the server");
    }

    // A 502 while the API restarts (deploy) is retried, not treated as a refusal.
    private static async Task GatewayRestart()
    {
        int binds = 0;
        using var api = new ApiClient("https://api.example/api/v1", new Handler(async (request, ct) =>
        {
            if (request.RequestUri.AbsolutePath.EndsWith("/bind"))
            {
                if (++binds == 1) return new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html>502</html>") };
                var body = JObject.Parse(await request.Content.ReadAsStringAsync());
                return Json(new { launchId = Id, status = "AWAITING_APPROVAL", confirmationCode = DesktopLaunchClient.ConfirmationCode((string)body["codeChallenge"]), expiresAt = "2030-01-01T00:03:00Z" });
            }
            return Json(Session());
        }));
        var user = await new DesktopLaunchClient(api, new AuthSessionManager(api), (w, ct) => Task.CompletedTask).SignInAsync(Guid.Parse(Id));
        Check(user.userId == "web-user" && binds == 2, "502 from the gateway is retried");
    }

    // Binds normally; exchange answers 409 until expired() turns true, then 401 LAUNCH_INVALID.
    private static Handler Unapproved(Action onExchange, Func<bool> expired) => new Handler(async (request, ct) =>
    {
        if (request.RequestUri.AbsolutePath.EndsWith("/bind"))
        {
            var body = JObject.Parse(await request.Content.ReadAsStringAsync());
            return Json(new { launchId = Id, status = "AWAITING_APPROVAL", confirmationCode = DesktopLaunchClient.ConfirmationCode((string)body["codeChallenge"]), expiresAt = "2030-01-01T00:03:00Z" });
        }
        onExchange();
        return expired() ? Error(HttpStatusCode.Unauthorized, "LAUNCH_INVALID") : Error(HttpStatusCode.Conflict, "LAUNCH_APPROVAL_REQUIRED");
    });

    private sealed class Handler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> run;
        public Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> run) { this.run = run; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => run(request, ct);
    }
}
