using System;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Core;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;
using Noddsay.Networking.Services;

namespace Noddsay.UI.Flow.Services
{
    public sealed class ServerAuthService : IAuthService
    {
        public ServerAuthService(string apiUrl = null) { AppSession.Configure(apiUrl); }
        public bool IsLoggedIn => AppSession.IsSignedIn;
        public string DisplayName => AppSession.Auth.CurrentUser?.displayName ?? "";
        public bool GoogleRegistrationRequired => AppSession.Google.RegistrationRequired;
        public string GoogleEmail => AppSession.Google.RegistrationEmail;
        public void ForgetGoogle() => AppSession.Google.ForgetRegistration();

        public async Task<bool> TryRestoreAsync(CancellationToken ct = default)
        {
            try { return await AppSession.RestoreAsync(ct); }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { return false; }
        }
        public Task<AuthResult> LoginAsync(string id, string password, bool keepSignedIn, CancellationToken ct = default)
            => Run(async () => {
                AppSession.KeepLogin = keepSignedIn;
                await AppSession.Auth.LoginAsync(new LoginRequest { email=id.Trim(), password=password },ct);
            });
        public Task<AuthResult> SocialLoginAsync(string provider, CancellationToken ct = default)
            => provider != "구글" ? Task.FromResult(AuthResult.Fail("지원하지 않는 로그인 방식이에요."))
                : Run(() => AppSession.Google.LoginAsync(UnityEngine.Application.OpenURL,ct));
        public Task<AuthResult> LinkGoogleAsync(string password, CancellationToken ct = default)
            => Run(async () => { await AppSession.Google.LinkAsync(password,ct); });
        public Task<AuthResult> CheckIdAsync(string id, CancellationToken ct = default)
            => Task.FromResult(AccountInput.Email(id) ? AuthResult.Ok("이메일 중복 여부는 가입 시 확인해요.") : AuthResult.Fail("올바른 이메일을 입력해 주세요."));
        public Task<AuthResult> SignupAsync(SignupForm form, CancellationToken ct = default)
            => Run(async () => {
                if (GoogleRegistrationRequired) { await AppSession.Google.RegisterAsync(form.nickname,ct); return; }
                await new AuthApi(AppSession.Api).RegisterAsync(new RegisterRequest { email=form.email.Trim(), password=form.password, displayName=form.nickname },ct);
                ct.ThrowIfCancellationRequested();
                await AppSession.Auth.LoginAsync(new LoginRequest { email=form.email.Trim(), password=form.password },ct);
            });
        public async Task LogoutAsync(CancellationToken ct = default)
        {
            ForgetGoogle();
            try { await AppSession.Auth.LogoutAsync(ct); }
            finally { AppSession.LocalGame.Reset(); }
        }
        private static async Task<AuthResult> Run(Func<Task> action)
        {
            try { await action(); return AuthResult.Ok(); }
            catch(OperationCanceledException) { throw; }
            catch(Exception e) { return AuthResult.Fail(Describe(e)); }
        }
        public static string Describe(Exception e)
        {
            if(e is OperationCanceledException) return "요청을 취소했어요. 다시 시도해 주세요.";
            if(e is ApiException api)
            {
                switch(api.Error?.code)
                {
                    case "EMAIL_ALREADY_EXISTS": return "이미 가입된 이메일이에요. 이메일로 로그인해 주세요.";
                    case "GOOGLE_ACCOUNT_LINK_REQUIRED": return "같은 이메일의 계정이 있어요. 이메일 로그인 후 Google 계정을 연결해 주세요.";
                    case "GOOGLE_IDENTITY_ALREADY_LINKED": return "이미 연결된 Google 계정이에요. 연결된 계정으로 로그인해 주세요.";
                    case "CONTENT_VERSION_MISMATCH": return "플레이한 콘텐츠 버전이 변경되어 이 판은 저장할 수 없어요. 맵을 다시 선택해 주세요.";
                    case "IDEMPOTENCY_CONFLICT": return "이미 제출한 경기와 내용이 달라 이 판은 저장할 수 없어요.";
                    case "MAP_NOT_AVAILABLE": return "플레이한 맵을 사용할 수 없어 이 판은 저장할 수 없어요.";
                    case "ITEM_NOT_AVAILABLE": return "사용한 아이템을 사용할 수 없어 이 판은 저장할 수 없어요.";
                    case "VALIDATION_FAILED": return "전송한 내용을 확인해 주세요. 입력 또는 경기 데이터가 올바르지 않아요.";
                }
                if(api.StatusCode == 429) return "요청이 많아요. 잠시 후 다시 시도해 주세요.";
                if(api.StatusCode == 401) return "인증 정보를 확인하거나 다시 로그인해 주세요.";
                if(api.StatusCode == 503) return "서버가 준비 중이에요. 잠시 후 다시 시도해 주세요.";
                return !string.IsNullOrWhiteSpace(api.Error?.message) && api.Error.message != api.Error.code
                    ? api.Error.message : "요청을 처리하지 못했어요. 다시 시도해 주세요.";
            }
            return "서버에 연결하지 못했어요. 연결을 확인하고 다시 시도해 주세요.";
        }
    }
}
