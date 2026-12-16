using System;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking.Dtos;
namespace Noddsay.Networking.Services
{
    /// <summary>A map's finished camera races, fastest first. Public: sent without a login.</summary>
    public sealed class RankingApi
    {
        private readonly ApiClient api;
        public RankingApi(ApiClient api) { this.api = api; }
        public async Task<MapRanking> TopAsync(string mapId, int limit, CancellationToken ct = default)
        {
            var ranking = await api.SendAsync<MapRanking>("GET", "/rankings?mapId=" + Uri.EscapeDataString(mapId) + "&limit=" + limit, cancellation: ct).ConfigureAwait(false);
            if (ranking.entries == null) throw new ApiException(200, new ApiError { code = "INVALID_API_RESPONSE" });
            return ranking;
        }
    }
}
