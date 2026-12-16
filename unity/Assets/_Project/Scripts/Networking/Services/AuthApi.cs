using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking.Dtos;

namespace Noddsay.Networking.Services
{
    public sealed class AuthApi
    {
        private readonly ApiClient api;
        public AuthApi(ApiClient api) { this.api = api; }
        public Task<User> RegisterAsync(RegisterRequest request, CancellationToken ct = default) => api.SendAsync<User>("POST", "/auth/register", request, cancellation: ct);
        public Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken ct = default) => api.SendAsync<AuthSession>("POST", "/auth/login", request, cancellation: ct);
        public Task<AuthSession> RefreshAsync(string refresh, CancellationToken ct = default) => api.SendAsync<AuthSession>("POST", "/auth/refresh", new RefreshRequest { refreshToken = refresh }, cancellation: ct);
        public Task<object> LogoutAsync(string refresh, CancellationToken ct = default) => api.SendAsync<object>("POST", "/auth/logout", new RefreshRequest { refreshToken = refresh }, cancellation: ct);
    }
}
