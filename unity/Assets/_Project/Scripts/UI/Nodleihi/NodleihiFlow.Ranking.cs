using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using Noddsay.Core;
using Noddsay.Networking.Services;
using Noddsay.Nodleihi.Characters;
using Noddsay.Nodleihi.UI;
using Noddsay.UI.Flow;
using UnityEngine;

namespace Noddsay.Nodleihi
{
    public sealed partial class NodleihiFlow
    {
        private const string RankingLoading = "랭킹을 가져오는 중…", RankingUnavailable = "랭킹을 가져오지 못했어요";
        // The result page looks this deep (the server's limit) for the raced teams' places; its card's rows set how many leaders show.
        private const int ResultRankingDepth = 100;
        private RankingBoardView[] rankingBoards;
        // UI roots built before the ranking page existed have eight pages.
        private bool HasRankingPage => pages != null && pages.Length > (int)NodleihiPage.Ranking && pages[(int)NodleihiPage.Ranking];

        private void OpenRanking()
        {
            if (HasRankingPage) Navigate(NodleihiPage.Ranking);
            else Debug.LogWarning("[Nodleihi] This UI root has no ranking page.", this);
        }

        private void EnterRanking()
        {
            rankingBoards ??= pages[(int)NodleihiPage.Ranking].GetComponentsInChildren<RankingBoardView>(true);
            int version = pageVersion; var token = pageLifetime.Token;
            foreach (var board in rankingBoards) LoadRanking(board, version, token);
        }

        /// <summary>
        /// Fills one board from the server's public map ranking, which needs no login. The ranking carries
        /// team names and finish times but not the crews, so each record gets a stand-in pair of characters.
        /// </summary>
        private async void LoadRanking(RankingBoardView board, int version, CancellationToken token)
        {
            board.ShowNotice(RankingLoading);
            try
            {
                string mapId = CatalogMapId(board.stage);
                if (AppSession.Api == null || mapId == null)
                    throw new InvalidOperationException("no API client or server map for " + (board.stage ? board.stage.name : "an unassigned board"));
                var ranking = await new RankingApi(AppSession.Api).TopAsync(mapId, board.Places, token);
                if (!IsCurrent(version)) return;
                board.Show(ranking.entries.Select(record =>
                {
                    var (first, second) = StandInCrew(record.eventId);
                    return new RankingEntry(record.teamName, record.finishTimeMs, first, second);
                }).ToList());
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                if (!IsCurrent(version)) return;
                Debug.LogWarning("[Nodleihi] Ranking unavailable: " + e.Message, this);
                board.ShowNotice(RankingUnavailable);
            }
        }

        /// <summary>
        /// Fills the result page's ranking: the three leaders, then both finished teams where their times stand.
        /// The race's own log may still be uploading, so its
        /// finish is placed here rather than waited for.
        /// </summary>
        private async void LoadResultRanking()
        {
            var view = pages[(int)NodleihiPage.Result].GetComponentInChildren<ResultRankingView>(true);
            if (!view) return; // UI roots built before the result page had a ranking
            int version = pageVersion; var token = pageLifetime.Token;
            // The map is named as on the map page, where the players chose it.
            var destination = mapPresentation ? mapPresentation.destinations.FirstOrDefault(map => map && map.stage == SelectedStage) : null;
            if (destination || SelectedStage) view.SetMap(destination ? destination.title : SelectedStage.displayName);
            view.ShowNotice(RankingLoading);
            try
            {
                string mapId = CatalogMapId(SelectedStage);
                if (AppSession.Api == null || mapId == null)
                    throw new InvalidOperationException("no API client or server map for " + (SelectedStage ? SelectedStage.name : "the raced stage"));
                var race = Race;
                string eventId = race ? race.EventId.ToString("D") : null;
                // Both local teams need to see their own place. Use the same rounded milliseconds as the gameplay log.
                var finishes = Enumerable.Range(0, MatchSession.TeamCount).Where(team => Match.finishTimes[team] >= 0)
                    .OrderBy(team => Match.finishTimes[team])
                    .Select(team => (Match.GetTeamName(team), (long)Math.Round(Match.finishTimes[team] * 1000d))).ToList();
                var ranking = await new RankingApi(AppSession.Api).TopAsync(mapId, ResultRankingDepth, token);
                if (!IsCurrent(version)) return;
                var lines = new List<ResultRankingLine>();
                int previous = 0;
                // Top three and the raced teams, with skipped ranks represented by the view's ellipses.
                int leaders = 3;
                var standings = RankingStandings.With(ranking, eventId, finishes);
                foreach (var place in standings.Where(place => place.rank <= leaders || place.own))
                {
                    // Beyond the depth asked for, the server may hold faster records this client never saw.
                    string rank = place.rank > ResultRankingDepth ? ResultRankingDepth + "+" : place.rank.ToString();
                    lines.Add(new ResultRankingLine(rank, place.teamName, place.finishTimeMs, place.own, place.rank > previous + 1));
                    previous = place.rank;
                }
                view.Show(lines, NextTarget(standings), lines.Count > 0 && standings.Any(place => place.rank > previous));
                view.ShowHall(standings.Take(3).Select(place =>
                {
                    int ownTeam = place.own ? Enumerable.Range(0, MatchSession.TeamCount).Where(team => Match.GetTeamName(team) == place.teamName).DefaultIfEmpty(-1).First() : -1;
                    if (ownTeam >= 0 && Session.picks != null && Session.picks.Length >= 4)
                        return new RankingEntry(place.teamName, place.finishTimeMs, characters[Session.picks[ownTeam * 2]], characters[Session.picks[ownTeam * 2 + 1]]);
                    string key = ranking.entries.FirstOrDefault(record => record.teamName == place.teamName && record.finishTimeMs == place.finishTimeMs)?.eventId;
                    var crew = StandInCrew(key);
                    return new RankingEntry(place.teamName, place.finishTimeMs, crew.first, crew.second);
                }).ToList());
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                if (!IsCurrent(version)) return;
                Debug.LogWarning("[Nodleihi] Result ranking unavailable: " + e.Message, this);
                view.ShowNotice(RankingUnavailable);
            }
        }

        /// <summary>
        /// The line under the hall of fame that makes the next race worth it: the team right above the race just played and the
        /// time between them ("다음 목표: 5위 카누천재까지 0.05초!"), a new-record line for first place, or null when this race is
        /// not ranked (nobody finished, or the result could not be placed).
        /// </summary>
        private static string NextTarget(IReadOnlyList<RankingStanding> standings)
        {
            var own = standings.Where(place => place.own).OrderBy(place => place.rank).Cast<RankingStanding?>().FirstOrDefault();
            if (own == null) return null;
            var mine = own.Value;
            if (mine.rank == 1) return "맵 신기록! 1위에 올랐어요";
            if (mine.rank > ResultRankingDepth) return ResultRankingDepth + "위 밖이에요 · 한 판 더 해서 올라가 봐요!";
            var above = standings.Where(place => !place.own && place.rank < mine.rank).OrderByDescending(place => place.rank)
                .Cast<RankingStanding?>().FirstOrDefault();
            if (above == null) return null;
            double gap = Math.Max(0, mine.finishTimeMs - above.Value.finishTimeMs) / 1000d;
            return "다음 목표: " + above.Value.rank + "위 " + above.Value.teamName + "까지 " + gap.ToString("0.00") + "초!";
        }

        /// <summary>
        /// Two different characters picked arbitrarily for a record, the same pair every time that record is
        /// shown. They are not the team's own characters: replace this once the ranking reports each crew.
        /// </summary>
        private (NodleihiCharacter first, NodleihiCharacter second) StandInCrew(string eventId)
        {
            if (characters == null || characters.Length < 2) return (null, null);
            // string.GetHashCode differs between runs, which would reshuffle the podium on every launch.
            uint hash = 2166136261;
            foreach (char c in eventId ?? "") hash = (hash ^ c) * 16777619;
            int first = (int)(hash % (uint)characters.Length);
            int second = (first + 1 + (int)(hash / (uint)characters.Length % (uint)(characters.Length - 1))) % characters.Length;
            return (characters[first], characters[second]);
        }

        /// <summary>The server's id for a stage's map, from the content shipped with the build: the id its race logs are recorded under.</summary>
        private static string CatalogMapId(StageDefinition stage)
        {
            var content = Resources.Load<TextAsset>("gameplay-content");
            if (!stage || !content) return null;
            var map = JObject.Parse(content.text)["maps"]?.FirstOrDefault(entry => (string)entry["sceneKey"] == stage.sceneName);
            return (string)map?["mapId"];
        }
    }
}
