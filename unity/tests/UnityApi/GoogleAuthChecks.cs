using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;

static class GoogleAuthChecks
{
    private static int count;
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); count++; }
    private static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK)
        => new HttpResponseMessage(status) { Content = new StringContent(JsonConvert.SerializeObject(body)) };
    private static AuthSession Session() => new AuthSession { tokenType = "Bearer", accessToken = "test-access", refreshToken = "test-refresh",
        user = new User { userId = "google-user", displayName = "구글 계정" } };
    internal static async Task<int> Run()
    {
        Check(GoogleLoginClient.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk") == "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", "RFC7636 S256 vector");
        string callback = null, challenge = null;
        int exchanges = 0;
        using var api = new ApiClient("https://api.example/api/v1", new Handler(async (request, ct) =>
        {
            var body = JObject.Parse(await request.Content.ReadAsStringAsync());
            switch (request.RequestUri.AbsolutePath)
            {
                case "/api/v1/auth/google/start":
                    callback = (string)body["redirectUri"]; challenge = (string)body["codeChallenge"];
                    Check(new Uri(callback).Host == "127.0.0.1" && new Uri(callback).Port >= 1024, "bound IPv4 ephemeral loopback");
                    return Json(new GoogleStartResponse { attemptToken = "attempt", state = "expected", authorizationUrl = "https://accounts.google.com/o/oauth2/v2/auth?state=expected" });
                case "/api/v1/auth/google/exchange":
                    exchanges++;
                    Check((string)body["code"] == "auth/code+123" && (string)body["state"] == "expected", "callback code decoded exactly");
                    Check(GoogleLoginClient.Challenge((string)body["codeVerifier"]) == challenge, "PKCE verifier matches start challenge");
                    return Json(new GoogleExchangeResponse { status = "REGISTRATION_REQUIRED", registrationToken = "ticket", email = "google@example.com" });
                case "/api/v1/auth/google/register":
                    Check((string)body["registrationToken"] == "ticket", "registration uses private one-use ticket");
                    Check(body["displayName"] != null && body["teamName"] == null, "Google registration sends displayName without a team");
                    if ((string)body["displayName"] == "duplicate") return Json(new ApiError { code = "VALIDATION_FAILED" }, HttpStatusCode.Conflict);
                    return Json(Session(), HttpStatusCode.Created);
                default: throw new Exception("Unexpected Google path");
            }
        }));
        var store = new MemoryRefreshTokenStore(); var manager = new AuthSessionManager(api, store); var google = new GoogleLoginClient(api, manager);
        Task browser = null;
        await google.LoginAsync(url => browser = Task.Run(async () =>
        {
            using var http = new HttpClient();
            var invalid = await http.GetAsync(callback + "?state=wrong&code=injected");
            Check(invalid.StatusCode == HttpStatusCode.BadRequest && exchanges == 0, "wrong-state callback cannot exchange");
            var valid = await http.GetAsync(callback + "?state=expected&code=auth%2Fcode%2B123");
            Check(valid.StatusCode == HttpStatusCode.OK, "valid browser callback acknowledged");
            Check(!(await valid.Content.ReadAsStringAsync()).Contains("auth/code"), "browser response does not echo authorization code");
        }));
        await browser;
        Check(google.RegistrationRequired && manager.CurrentUser == null && store.Load() == null, "pending registration has no game session");
        try { await google.RegisterAsync("duplicate"); throw new Exception("expected registration conflict"); } catch (ApiException e) when (e.StatusCode == 409) { }
        Check(google.RegistrationRequired, "registration conflict retains registration for correction");
        await google.RegisterAsync("구글팀");
        Check(manager.CurrentUser.userId == "google-user" && store.Load() == "test-refresh" && !google.RegistrationRequired, "Google session uses existing secure persistence");

        using (var receiver = new GoogleLoopbackReceiver())
        using (var cancel = new CancellationTokenSource())
        {
            var pending = receiver.ReceiveAsync("cancel-state", cancel.Token);
            cancel.Cancel();
            try { await pending; throw new Exception("expected cancellation"); } catch (OperationCanceledException) { count++; }
        }
        using (var receiver = new GoogleLoopbackReceiver())
        using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
        {
            var pending = receiver.ReceiveAsync("denied", deadline.Token);
            using var http = new HttpClient();
            await http.GetAsync(receiver.RedirectUri + "?state=denied&error=access_denied");
            try { await pending; throw new Exception("expected consent denial"); } catch (OperationCanceledException) { count++; }
        }

        // Changing identity while the browser is open must not overwrite the newer login.
        string raceCallback = null;
        using var racingApi = new ApiClient("https://api.example/api/v1", new Handler(async (r, ct) =>
        {
            if (r.RequestUri.AbsolutePath.EndsWith("/login")) return Json(Session());
            if (!r.RequestUri.AbsolutePath.EndsWith("/start")) throw new Exception("stale browser exchanged after identity change");
            raceCallback = (string)JObject.Parse(await r.Content.ReadAsStringAsync())["redirectUri"];
            return Json(new GoogleStartResponse { state = "racing", authorizationUrl = "https://accounts.google.com/o/oauth2/v2/auth", attemptToken = "race" });
        }));
        var racingAuth = new AuthSessionManager(racingApi); var racingGoogle = new GoogleLoginClient(racingApi, racingAuth);
        var opened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var raceLogin = racingGoogle.LoginAsync(_ => opened.SetResult(true));
        await opened.Task;
        await racingAuth.LoginAsync(new LoginRequest());
        using (var http = new HttpClient()) await http.GetAsync(raceCallback + "?state=racing&code=late");
        try { await raceLogin; throw new Exception("expected stale login rejection"); } catch (ApiException) { count++; }
        Check(racingAuth.CurrentUser.userId == "google-user", "newer login survives stale Google completion");
        return count;
    }
    private sealed class Handler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send;
        public Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) { this.send = send; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request, ct);
    }
}
