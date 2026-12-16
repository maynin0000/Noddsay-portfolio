namespace Noddsay.Networking.Dtos
{
    // GET /rankings (docs/api/local4-api-contract.md, Story 267). Timestamps stay as the server's strings.
    public sealed class MapRanking
    {
        public string mapId, mapName, mapVersion, rulesVersion, asOf;
        public RankingRecord[] entries;
    }
    public sealed class RankingRecord
    {
        public int rank;
        public string teamName, recordedAt, eventId;
        public long finishTimeMs;
    }
}
