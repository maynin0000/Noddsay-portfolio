using System.Collections.Generic;
using System.Linq;
using Noddsay.Networking.Dtos;
namespace Noddsay.Networking.Services
{
    /// <summary>One place on a map's ranking once the race just played is counted in.</summary>
    public readonly struct RankingStanding
    {
        public readonly int rank;
        public readonly string teamName;
        public readonly long finishTimeMs;
        /// <summary>True for a finish from the race just played.</summary>
        public readonly bool own;
        public RankingStanding(int rank, string teamName, long finishTimeMs, bool own)
        {
            this.rank = rank; this.teamName = teamName; this.finishTimeMs = finishTimeMs; this.own = own;
        }
    }

    public static class RankingStandings
    {
        /// <summary>
        /// The ranking with the finishes of the race just played placed in it, fastest first. The server may
        /// or may not have that race's log yet, so its own entries for the event are replaced by the finishes
        /// given here; the places are then the same before and after the upload. On equal times the record
        /// already on the server stays ahead, as the server orders ties by arrival.
        /// </summary>
        public static List<RankingStanding> With(MapRanking ranking, string eventId, IEnumerable<(string teamName, long finishTimeMs)> finishes)
        {
            var own = finishes.OrderBy(finish => finish.finishTimeMs).ToList();
            var standings = new List<RankingStanding>();
            int next = 0;
            foreach (var record in ranking.entries.Where(record => eventId == null || record.eventId != eventId))
            {
                for (; next < own.Count && own[next].finishTimeMs < record.finishTimeMs; next++)
                    standings.Add(new RankingStanding(standings.Count + 1, own[next].teamName, own[next].finishTimeMs, true));
                standings.Add(new RankingStanding(standings.Count + 1, record.teamName, record.finishTimeMs, false));
            }
            for (; next < own.Count; next++)
                standings.Add(new RankingStanding(standings.Count + 1, own[next].teamName, own[next].finishTimeMs, true));
            return standings;
        }
    }
}
