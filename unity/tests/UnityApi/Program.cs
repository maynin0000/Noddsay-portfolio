using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;
using Noddsay.Networking.Services;

static class Program
{
    static int checks;
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
    static HttpResponseMessage Json(object value, HttpStatusCode status = HttpStatusCode.OK)
        => new HttpResponseMessage(status) { Content = new StringContent(JsonConvert.SerializeObject(value)) };
    static AuthSession Session(string suffix) => new AuthSession { user = new User { userId = "u", displayName = "테스트" }, tokenType = "Bearer",
        accessToken = "access" + suffix, refreshToken = "refresh" + suffix, accessTokenExpiresAt = "2030-01-01T00:00:00Z", refreshTokenExpiresAt = "2030-01-02T00:00:00Z" };
    static async Task Main()
    {
        checks += await GoogleAuthChecks.Run();
        checks += await Local4ApiChecks.Run();
        checks += await ProgressQueueChecks.Run();
        checks += await DesktopLaunchChecks.Run();
        checks += await ClientUpdateChecks.Run();
        checks += await RankingChecks.Run();
        string immutableLog="{\"startedAt\":\"2026-11-06T08:14:17.5103201+00:00\",\"endedAt\":\"2026-11-06T04:14:19.5168872-04:00\"}";
        Check(GameplayLogJson.Parse(immutableLog).ToString(Formatting.None)==immutableLog,"disk retry preserves timestamp strings and offsets exactly");
        int ownerRequests=0;
        using(var api=new ApiClient("https://api.example/api/v1",new Fake((request,ct)=>
        {
            if(request.RequestUri.AbsolutePath.EndsWith("/login"))return Task.FromResult(Json(Session("owner")));
            ownerRequests++;
            Check(request.Headers.Authorization.Parameter=="accessowner","owner-bound log uses captured account token");
            return Task.FromResult(Json(new {stored=true}));
        })))
        {
            var auth=new AuthSessionManager(api,new MemoryRefreshTokenStore());
            await auth.LoginAsync(new LoginRequest());
            try { await auth.SendForUserAsync<object>("other","PUT","/users/me/gameplay-logs/test",new {});throw new Exception("wrong owner sent"); }
            catch(ApiException e) when(e.StatusCode==401) { checks++; }
            Check(ownerRequests==0,"wrong owner never reaches HTTP transport");
            await auth.SendForUserAsync<object>("u","PUT","/users/me/gameplay-logs/test",new {});
            Check(ownerRequests==1,"matching owner sends once");
        }
        Check(AccountInput.Password(new string('a',12)) && AccountInput.Password(new string(' ',12)),"server password policy has no invented composition rule");
        Check(!AccountInput.Password(new string('a',11)) && !AccountInput.Password(new string('a',129)),"password length boundaries");
        Check(AccountInput.Password(string.Concat(System.Linq.Enumerable.Repeat("😀",12))) && !AccountInput.Password("\ud800"),"password counts codepoints and rejects malformed surrogate");
        Check(AccountInput.DisplayName("  가나  ") && !AccountInput.DisplayName("가") && !AccountInput.DisplayName("가\u200b나"),"display name trim and control validation");
        Check(AccountInput.DisplayName("가나") && !AccountInput.DisplayName("가"),"display name normalization precedes length check");
        Check(AccountInput.Email(" alice@example.com ") && !AccountInput.Email("Display <alice@example.com>") && !AccountInput.Email("alice"),"email input uses address not display-name syntax");
        using(var canceled=new CancellationTokenSource())
        {
            var canceledStore=new MemoryRefreshTokenStore();
            using var delayedApi=new ApiClient("https://api.example/api/v1",new Fake((r,ct)=> { canceled.Cancel(); return Task.FromResult(Json(Session("late"))); }));
            var lateAuth=new AuthSessionManager(delayedApi,canceledStore);
            try { await lateAuth.LoginAsync(new LoginRequest(),canceled.Token); throw new Exception("late canceled login adopted"); } catch(OperationCanceledException) { }
            Check(lateAuth.CurrentUser==null && canceledStore.Load()==null,"leaving login never persists late response");
        }
        var optionalDisk = new MemoryRefreshTokenStore();
        var optionalStore = new OptionalRefreshTokenStore(optionalDisk, false);
        await Task.Run(() => optionalStore.Save("memory-only"));
        Check(optionalDisk.Load() == null && optionalStore.Load() == "memory-only", "keep-login off stores refresh only in memory");
        optionalStore.SetPersistence(true);
        Check(optionalDisk.Load() == "memory-only", "keep-login on persists current refresh");
        optionalStore.SetPersistence(false);
        Check(optionalDisk.Load() == null, "disabling keep-login deletes persisted refresh");
        optionalStore.Clear();
        Check(optionalStore.Load() == null, "logout clears optional store");
        try { new ApiClient("http://remote.example/api/v1"); throw new Exception("insecure URL accepted"); } catch (ArgumentException) { checks++; }
        int refreshes = 0, arrivals = 0;
        var both = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new MemoryRefreshTokenStore();
        using (var api = new ApiClient("https://api.example/api/v1", new Fake(async (request, ct) =>
        {
            var path = request.RequestUri.AbsolutePath;
            if (path.EndsWith("/login")) return Json(Session("1"));
            if (path.EndsWith("/refresh")) { Interlocked.Increment(ref refreshes); return Json(Session("2")); }
            if (path.EndsWith("/logout")) return new HttpResponseMessage(HttpStatusCode.NoContent);
            Check(path == "/api/v1/users/me", "base URI preserves API prefix");
            if (request.Headers.Authorization.Parameter == "access1")
            {
                if (Interlocked.Increment(ref arrivals) == 2) both.SetResult(true);
                await both.Task;
                return Json(new ApiError { code = "ACCESS_TOKEN_EXPIRED" }, HttpStatusCode.Unauthorized);
            }
            return Json(new User { userId = "u" });
        })))
        {
            var manager = new AuthSessionManager(api, store);
            await manager.LoginAsync(new LoginRequest());
            var users = await Task.WhenAll(manager.GetMeAsync(), manager.GetMeAsync());
            Check(refreshes == 1 && users[0].userId == "u" && store.Load() == "refresh2", "one concurrent refresh and rotated persistence");
            await manager.LogoutAsync();
            Check(store.Load() == null && manager.CurrentUser == null, "204 logout clears session");
        }
        store.Save("refresh1");
        using (var api = new ApiClient("https://api.example/api/v1", new Fake((r, ct) => throw new HttpRequestException("lost response"))))
        {
            var manager = new AuthSessionManager(api, store);
            try { await manager.RestoreAsync(); throw new Exception("expected loss"); } catch (HttpRequestException) { }
            Check(store.Load() == null && manager.CurrentUser == null, "ambiguous refresh does not retain consumed token");
        }
        using (var api = new ApiClient("https://api.example/api/v1", new Fake((r, ct) =>
        {
            var response = Json(new ApiError { code = "RATE_LIMITED", requestId = "body" }, (HttpStatusCode)429);
            response.Headers.Add("Retry-After", "10"); response.Headers.Add("X-Request-Id", "header");
            return Task.FromResult(response);
        })))
        {
            try { await api.SendAsync<object>("POST", "/auth/login", new LoginRequest()); throw new Exception("expected 429"); }
            catch (ApiException e) { Check(e.StatusCode == 429 && e.RetryAfter == TimeSpan.FromSeconds(10) && e.Error.requestId == "header", "structured error and retry delay"); }
        }
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            string file = Path.Combine(Path.GetTempPath(), "noddsay-token-test-" + Guid.NewGuid().ToString("N"));
            var secure = new WindowsRefreshTokenStore(file);
            try
            {
                secure.Save("private-refresh-value");
                Check(secure.Load() == "private-refresh-value", "Windows DPAPI round trip");
                Check(!File.ReadAllText(file).Contains("private-refresh-value"), "token file contains no plaintext");
                secure.Save("rotated-value"); Check(secure.Load() == "rotated-value", "atomic token replacement");
            }
            finally { secure.Clear(); }
        }
        var revokedStore = new MemoryRefreshTokenStore();
        using (var api = new ApiClient("https://api.example/api/v1", new Fake((request, ct) => Task.FromResult(
            request.RequestUri.AbsolutePath.EndsWith("/login") ? Json(Session("1")) : Json(new ApiError { code = "AUTHENTICATION_REQUIRED" }, HttpStatusCode.Unauthorized)))))
        {
            var session = new AuthSessionManager(api, revokedStore); await session.LoginAsync(new LoginRequest());
            try { await session.GetMeAsync(); throw new Exception("accepted revoked session"); } catch (ApiException e) when (e.StatusCode == 401) { }
            Check(session.CurrentUser == null && revokedStore.Load() == null, "terminal authentication failure clears cached credentials");
        }
        Console.WriteLine("PASS: Unity API checks=" + checks);
        string localUrl=Environment.GetEnvironmentVariable("NODDSAY_LOCAL4_TEST_API_URL");
        if (!string.IsNullOrEmpty(localUrl)) await LiveLocal4Flow.Run(localUrl);
    }
    sealed class Fake : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> run;
        public Fake(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> run) { this.run = run; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => run(request, cancellationToken);
    }
}
