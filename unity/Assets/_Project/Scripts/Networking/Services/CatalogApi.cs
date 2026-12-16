using System;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking.Dtos;

namespace Noddsay.Networking.Services
{
    public sealed class CatalogApi
    {
        private readonly AuthSessionManager auth;
        public CatalogApi(AuthSessionManager auth) { this.auth = auth; }
        public Task<CharacterList> CharactersAsync(CancellationToken ct = default) => auth.SendAsync<CharacterList>("GET", "/characters", cancellation: ct);
        public Task<ItemList> ItemsAsync(CancellationToken ct = default) => auth.SendAsync<ItemList>("GET", "/items", cancellation: ct);
        public Task<MotionList> MotionsAsync(CancellationToken ct = default) => auth.SendAsync<MotionList>("GET", "/motions", cancellation: ct);
        public Task<AchievementList> AchievementsAsync(CancellationToken ct = default) => auth.SendAsync<AchievementList>("GET", "/users/me/achievements", cancellation: ct);
        public Task<ProgressReceipt> SubmitAsync(Guid eventId, ProgressEvent body, CancellationToken ct = default)
            => auth.SendAsync<ProgressReceipt>("PUT", "/users/me/progress-events/" + eventId.ToString("D"), body, cancellation: ct);
    }
}
