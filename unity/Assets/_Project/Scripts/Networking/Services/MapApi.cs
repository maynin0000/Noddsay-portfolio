using System;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking.Dtos;
namespace Noddsay.Networking.Services
{
    public sealed class MapApi
    {
        private readonly AuthSessionManager session;
        public MapApi(AuthSessionManager session) { this.session = session; }
        public Task<MapList> ListAsync(CancellationToken ct = default) => session.SendAsync<MapList>("GET", "/maps", cancellation: ct);
        public Task<GameMap> CurrentAsync(string id, CancellationToken ct = default) => session.SendAsync<GameMap>("GET", "/maps/" + Uri.EscapeDataString(id), cancellation: ct);
    }
}
