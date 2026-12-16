using System;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking.Dtos;
using Noddsay.Networking.Services;
using Newtonsoft.Json.Linq;

namespace Noddsay.Networking
{
    public interface IRefreshTokenStore { string Load(); void Save(string token); void Clear(); }
    public sealed class MemoryRefreshTokenStore : IRefreshTokenStore
    {
        private string value;
        public string Load() => value;
        public void Save(string token) { value = token; }
        public void Clear() { value = null; }
    }
    public sealed class AuthSessionManager
    {
        private readonly ApiClient api;
        private readonly AuthApi auth;
        private readonly IRefreshTokenStore store;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private readonly object sync = new object();
        private AuthSession current;
        private long identityVersion;
        public User CurrentUser { get { lock (sync) return current?.user; } }
        internal long IdentityVersion { get { lock (sync) return identityVersion; } }
        public AuthSessionManager(ApiClient api, IRefreshTokenStore store = null)
        { this.api = api; auth = new AuthApi(api); this.store = store ?? new MemoryRefreshTokenStore(); }

        public async Task<User> LoginAsync(LoginRequest request, CancellationToken ct = default)
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try { Clear(); var result = await auth.LoginAsync(request, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested(); Set(result); return CurrentUser; }
            finally { gate.Release(); }
        }
        public async Task<bool> RestoreAsync(CancellationToken ct = default)
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                string token = store.Load();
                if (token == null) return false;
                Clear(); // A persisted token is single-use; never retain it across an ambiguous refresh.
                try { var result = await auth.RefreshAsync(token, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested(); Set(result); return true; }
                catch (ApiException e) when (e.StatusCode == 401 || e.StatusCode == 403) { return false; }
            }
            finally { gate.Release(); }
        }
        // Raised once per explicit logout with the user id that signed out (any thread). Per-account local data
        // such as the camera diagnostics queue is deleted here; token loss or expiry does not raise it.
        public event Action<string> SignedOut;
        public async Task LogoutAsync(CancellationToken ct = default)
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            string user = null;
            try
            {
                string refresh; lock (sync) { refresh = current?.refreshToken; user = current?.user?.userId; }
                Clear();
                if (refresh != null) await auth.LogoutAsync(refresh, ct).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
                if (user != null) try { SignedOut?.Invoke(user); } catch (Exception) { }
            }
        }
        public Task<User> GetMeAsync(CancellationToken ct = default) => SendAsync<User>("GET", "/users/me", cancellation: ct);

        internal async Task<GoogleExchangeResponse> ExchangeGoogleAsync(GoogleExchangeRequest request, long expectedIdentity, CancellationToken ct)
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                lock (sync) { if (identityVersion != expectedIdentity) throw Required(); }
                Clear();
                var result = await api.SendAsync<GoogleExchangeResponse>("POST", "/auth/google/exchange", request, cancellation: ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (result.status == "AUTHENTICATED") Set(result.session);
                else if (result.status != "REGISTRATION_REQUIRED" || string.IsNullOrEmpty(result.registrationToken))
                    throw new ApiException(200, new ApiError { code = "INVALID_API_RESPONSE" });
                result.localIdentityVersion = IdentityVersion;
                return result;
            }
            finally { gate.Release(); }
        }

        internal async Task<User> RegisterGoogleAsync(GoogleRegisterRequest request, long expectedIdentity, CancellationToken ct)
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                lock (sync) { if (identityVersion != expectedIdentity) throw Required(); }
                var session = await api.SendAsync<AuthSession>("POST", "/auth/google/register", request, cancellation: ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                Clear(); Set(session); return CurrentUser;
            }
            finally { gate.Release(); }
        }

        // Website 게임 시작 handoff (DesktopLaunchClient). The session changes only when the exchange succeeds, so an
        // approval that is still pending (409) leaves the current state as it was.
        internal async Task<User> ExchangeDesktopLaunchAsync(string path, string verifier, CancellationToken ct)
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var session = await api.SendAsync<AuthSession>("POST", path, new DesktopExchangeRequest { codeVerifier = verifier }, cancellation: ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                Clear(); Set(session); return CurrentUser;
            }
            finally { gate.Release(); }
        }
        public async Task<T> SendAsync<T>(string method, string path, object body = null, string idempotencyKey = null,
            string raceToken = null, CancellationToken cancellation = default)
        {
            if (CurrentAccess(out _) == null) throw Required();
            // Preserve the exact request values across an authentication retry.
            object snapshot = body == null ? null : JToken.FromObject(body);
            return await SendAuthorizedAsync((access, ct) => api.SendAsync<T>(method, path, snapshot, access, idempotencyKey, raceToken, ct), cancellation).ConfigureAwait(false);
        }

        // Caller-built body (camera diagnostics multipart). content() must build a fresh body for every attempt.
        public Task<T> SendContentAsync<T>(string method, string path, Func<System.Net.Http.HttpContent> content, CancellationToken cancellation = default)
            => SendAuthorizedAsync((access, ct) => api.SendContentAsync<T>(method, path, content, access, cancellation: ct), cancellation);

        // Capture the owner and bearer atomically: a queued play must never use another account's token.
        public Task<T> SendForUserAsync<T>(string userId,string method,string path,object body,CancellationToken cancellation=default)
        {
            lock(sync)
            {
                if(current?.user?.userId!=userId) throw Required();
                return SendAsync<T>(method,path,body,cancellation:cancellation);
            }
        }

        private string CurrentAccess(out long version)
        {
            lock (sync) { version = identityVersion; return current?.accessToken; }
        }

        private async Task<T> SendAuthorizedAsync<T>(Func<string, CancellationToken, Task<T>> send, CancellationToken cancellation)
        {
            string access = CurrentAccess(out long version);
            if (access == null) throw Required();
            try
            {
                return await SendBoundAsync(send, access, version, cancellation).ConfigureAwait(false);
            }
            catch (ApiException e) when (e.StatusCode == 401 && e.Error?.code == "ACCESS_TOKEN_EXPIRED")
            {
                await gate.WaitAsync(cancellation).ConfigureAwait(false);
                try
                {
                    lock (sync) { if (version != identityVersion || current == null) throw Required(); }
                    if (current.accessToken == access)
                    {
                        string refresh = current.refreshToken;
                        try
                        {
                            store.Clear();
                            Set(await auth.RefreshAsync(refresh, cancellation).ConfigureAwait(false));
                        }
                        catch { Clear(); throw; }
                    }
                    access = current.accessToken;
                }
                finally { gate.Release(); }
                return await SendBoundAsync(send, access, version, cancellation).ConfigureAwait(false);
            }
        }
        private async Task<T> SendBoundAsync<T>(Func<string, CancellationToken, Task<T>> send, string access, long version, CancellationToken ct)
        {
            try
            {
                var result = await send(access, ct).ConfigureAwait(false);
                CheckIdentity(version); return result;
            }
            catch (ApiException e) when ((e.StatusCode == 401 && e.Error?.code != "ACCESS_TOKEN_EXPIRED") || e.Error?.code == "ACCOUNT_DISABLED")
            {
                await gate.WaitAsync().ConfigureAwait(false);
                try { lock (sync) { if (version == identityVersion && current?.accessToken == access) Clear(); } }
                finally { gate.Release(); }
                throw;
            }
        }
        private void CheckIdentity(long version)
        {
            lock (sync) { if (version != identityVersion || current == null) throw Required(); }
        }
        private void Set(AuthSession session)
        {
            if (session?.user == null || session.tokenType != "Bearer" || string.IsNullOrEmpty(session.accessToken)
                || string.IsNullOrEmpty(session.refreshToken)) throw new ApiException(200, new ApiError { code = "INVALID_API_RESPONSE" });
            store.Save(session.refreshToken);
            lock (sync) current = session;
        }
        private void Clear()
        {
            lock (sync) { current = null; identityVersion++; }
            store.Clear();
        }
        private static ApiException Required() => new ApiException(401, new ApiError { code = "AUTHENTICATION_REQUIRED" });
    }
}
