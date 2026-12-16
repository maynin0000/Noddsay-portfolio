using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking;
using Noddsay.Networking.Services;

static class RankingChecks
{
    static int count;
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); count++; }
    static HttpResponseMessage Reply(HttpStatusCode status, string json) => new HttpResponseMessage(status) { Content = new StringContent(json) };

    internal static async Task<int> Run()
    {
        // The response shape of docs/api/local4-api-contract.md (Story 267).
        const string contract = "{\"mapId\":\"tropical-river\",\"mapName\":\"포세이돈의 물장난\",\"mapVersion\":\"1.0.0\",\"rulesVersion\":\"1.0.0\","
            + "\"asOf\":\"2026-11-11T02:00:00Z\",\"entries\":["
            + "{\"rank\":1,\"teamName\":\"번개팀\",\"finishTimeMs\":28000,\"recordedAt\":\"2026-11-11T01:58:12.345Z\",\"eventId\":\"5f0c\"},"
            + "{\"rank\":2,\"teamName\":\"TEAM 2\",\"finishTimeMs\":98120,\"recordedAt\":\"2026-11-11T01:59:00Z\",\"eventId\":\"6a1d\"}]}";
        string requested = null; bool authorized = true;
        using (var api = new ApiClient("https://api.example/api/v1", new Handler(request =>
        {
            requested = request.RequestUri.PathAndQuery; authorized = request.Headers.Authorization != null;
            return Reply(HttpStatusCode.OK, contract);
        })))
        {
            var ranking = await new RankingApi(api).TopAsync("tropical-river", 10);
            Check(requested == "/api/v1/rankings?mapId=tropical-river&limit=10", "ranking is requested by map id and limit");
            Check(!authorized, "ranking is requested without a login token");
            Check(ranking.mapId == "tropical-river" && ranking.asOf == "2026-11-11T02:00:00Z", "ranking keeps the map id and the server's timestamp text");
            Check(ranking.entries.Length == 2 && ranking.entries[0].rank == 1 && ranking.entries[0].teamName == "번개팀" && ranking.entries[0].finishTimeMs == 28000,
                "first place is read with its team name and finish time");
            Check(ranking.entries[1].teamName == "TEAM 2" && ranking.entries[1].finishTimeMs == 98120 && ranking.entries[1].eventId == "6a1d", "entries keep the server's order");
            await new RankingApi(api).TopAsync("map with space&more", 3);
            Check(requested == "/api/v1/rankings?mapId=map%20with%20space%26more&limit=3", "map id is escaped in the query");
        }
        using (var api = new ApiClient("https://api.example/api/v1", new Handler(request => Reply(HttpStatusCode.OK, "{\"mapId\":\"desert-oasis\",\"entries\":[]}"))))
            Check((await new RankingApi(api).TopAsync("desert-oasis", 10)).entries.Length == 0, "a map without records gives an empty ranking");
        using (var api = new ApiClient("https://api.example/api/v1", new Handler(request => Reply(HttpStatusCode.OK, "{\"mapId\":\"desert-oasis\"}"))))
            Check(await Fails(api, 200, "INVALID_API_RESPONSE"), "a ranking without entries is rejected");
        using (var api = new ApiClient("https://api.example/api/v1", new Handler(request => Reply(HttpStatusCode.NotFound, "{\"code\":\"RESOURCE_NOT_FOUND\"}"))))
            Check(await Fails(api, 404, "RESOURCE_NOT_FOUND"), "an unknown map reports the server's error");
        using (var api = new ApiClient("https://api.example/api/v1", new Handler(request => Reply(HttpStatusCode.Unauthorized, "{\"code\":\"AUTHENTICATION_REQUIRED\"}"))))
            Check(await Fails(api, 401, "AUTHENTICATION_REQUIRED"), "a server without the public ranking reports its refusal");
        Standings();
        return count;
    }

    // The result page places the race just played on the ranking, whether or not its log has reached the server.
    static void Standings()
    {
        static Noddsay.Networking.Dtos.RankingRecord Record(string team, long ms, string eventId) =>
            new Noddsay.Networking.Dtos.RankingRecord { teamName = team, finishTimeMs = ms, eventId = eventId };
        var ranking = new Noddsay.Networking.Dtos.MapRanking { entries = new[] { Record("A", 90000, "a"), Record("B", 95000, "b"), Record("C", 99000, "c") } };
        string Places(string eventId, params (string, long)[] finishes) =>
            string.Join(" ", RankingStandings.With(ranking, eventId, finishes).Select(place => place.rank + place.teamName + (place.own ? "*" : "")));
        Check(Places("mine") == "1A 2B 3C", "a race nobody finished leaves the ranking as the server gave it");
        Check(Places("mine", ("LOSE", 120000), ("WIN", 93000)) == "1A 2WIN* 3B 4C 5LOSE*", "the race's finishes take the places their times hold");
        Check(Places("mine", ("TIE", 95000)) == "1A 2B 3TIE* 4C", "an equal time stays behind the record already on the server");
        Check(Places("b", ("B", 95000)) == "1A 2B* 3C", "the race's own uploaded record is not counted twice");
        ranking.entries = new Noddsay.Networking.Dtos.RankingRecord[0];
        Check(Places("mine", ("FIRST", 100000)) == "1FIRST*", "the first finish on a map is first");
    }

    static async Task<bool> Fails(ApiClient api, int status, string code)
    {
        try { await new RankingApi(api).TopAsync("desert-oasis", 10); return false; }
        catch (ApiException e) { return e.StatusCode == status && e.Error.code == code; }
    }

    sealed class Handler : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage, HttpResponseMessage> reply;
        public Handler(Func<HttpRequestMessage, HttpResponseMessage> reply) { this.reply = reply; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(reply(request));
    }
}
