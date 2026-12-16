using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking.Dtos;

namespace Noddsay.Networking
{
    // Windows desktop OAuth. Neither a Google client secret nor provider tokens live in Unity.
    public sealed class GoogleLoginClient
    {
        private readonly ApiClient api;
        private readonly AuthSessionManager auth;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private string registrationToken;
        private long registrationIdentity;
        public string RegistrationEmail { get; private set; }
        public bool RegistrationRequired => registrationToken != null;

        public GoogleLoginClient(ApiClient api, AuthSessionManager auth) { this.api = api; this.auth = auth; }

        // Call on Unity's main thread; openBrowser (Application.OpenURL) resumes on that context.
        public async Task LoginAsync(Action<string> openBrowser, CancellationToken ct = default)
        {
            if (!await gate.WaitAsync(0, ct)) throw new InvalidOperationException("A Google login is already in progress.");
            try
            {
                ForgetRegistration();
                long identity = auth.IdentityVersion;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromMinutes(5));
                ct = timeout.Token;
                string verifier = RandomValue();
                using var callback = new GoogleLoopbackReceiver();
                var start = await api.SendAsync<GoogleStartResponse>("POST", "/auth/google/start",
                    new GoogleStartRequest { redirectUri = callback.RedirectUri, codeChallenge = Challenge(verifier) }, cancellation: ct);
                var url = new Uri(start.authorizationUrl);
                if (url.Scheme != "https" || url.Host != "accounts.google.com" || url.AbsolutePath != "/o/oauth2/v2/auth"
                    || !string.IsNullOrEmpty(url.UserInfo) || !url.IsDefaultPort || string.IsNullOrEmpty(start.state))
                    throw new ApiException(200, new ApiError { code = "INVALID_API_RESPONSE" });
                ct.ThrowIfCancellationRequested();
                openBrowser(url.AbsoluteUri);
                string code = await callback.ReceiveAsync(start.state, ct);
                var result = await auth.ExchangeGoogleAsync(new GoogleExchangeRequest
                { attemptToken = start.attemptToken, state = start.state, code = code, codeVerifier = verifier }, identity, ct);
                ct.ThrowIfCancellationRequested();
                if (result.status == "REGISTRATION_REQUIRED")
                {
                    registrationToken = result.registrationToken;
                    RegistrationEmail = result.email;
                    registrationIdentity = result.localIdentityVersion;
                }
            }
            finally { gate.Release(); }
        }

        public async Task<User> RegisterAsync(string displayName, CancellationToken ct = default)
        {
            await gate.WaitAsync(ct);
            try
            {
                RequireRegistration();
                var result = await auth.RegisterGoogleAsync(new GoogleRegisterRequest
                    { registrationToken = registrationToken, displayName = displayName }, registrationIdentity, ct);
                ForgetRegistration(); return result;
            }
            catch (ApiException e) when (e.StatusCode == 409 || e.StatusCode == 422) { throw; } // Team correction or explicit linking.
            catch { ForgetRegistration(); throw; } // Never replay an ambiguously consumed ticket.
            finally { gate.Release(); }
        }

        // After REGISTRATION_REQUIRED, explicitly log in with the existing email account and confirm its password.
        public async Task<User> LinkAsync(string password, CancellationToken ct = default)
        {
            await gate.WaitAsync(ct);
            try
            {
                RequireRegistration();
                var user = await auth.SendAsync<User>("POST", "/auth/google/link",
                    new GoogleLinkRequest { registrationToken = registrationToken, password = password }, cancellation: ct);
                ForgetRegistration(); return user;
            }
            catch (ApiException e) when (e.StatusCode == 409 || e.StatusCode == 422 || e.Error?.code == "PASSWORD_CONFIRMATION_FAILED") { throw; }
            catch { ForgetRegistration(); throw; }
            finally { gate.Release(); }
        }

        public void ForgetRegistration() { registrationToken = null; RegistrationEmail = null; }
        private void RequireRegistration() { if (registrationToken == null) throw new InvalidOperationException("Start Google login first."); }
        internal static string Challenge(string verifier)
        { using var sha = SHA256.Create(); return Base64(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier))); }
        internal static string RandomValue()
        { var bytes = new byte[32]; using var rng = RandomNumberGenerator.Create(); rng.GetBytes(bytes); return Base64(bytes); }
        private static string Base64(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
