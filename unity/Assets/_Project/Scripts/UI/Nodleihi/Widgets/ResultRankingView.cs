using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>One line of the result page's map ranking.</summary>
    public readonly struct ResultRankingLine
    {
        public readonly string rank, teamName;
        public readonly long finishTimeMs;
        /// <summary>A team of the race just played.</summary>
        public readonly bool own;
        /// <summary>Places were left out between the previous line and this one.</summary>
        public readonly bool skipsPlaces;
        public ResultRankingLine(string rank, string teamName, long finishTimeMs, bool own, bool skipsPlaces)
        {
            this.rank = rank; this.teamName = teamName; this.finishTimeMs = finishTimeMs; this.own = own; this.skipsPlaces = skipsPlaces;
        }
    }

    /// <summary>
    /// The result page's short map ranking: the leading teams, then the race just played where it stands.
    /// A single notice replaces the lines while loading or when there is nothing to show.
    /// </summary>
    public sealed class ResultRankingView : MonoBehaviour
    {
        [Serializable]
        public struct Row
        {
            public GameObject root;
            [Tooltip("Shown above the row when places were left out before it.")]
            public GameObject skip;
            [Tooltip("Highlight behind a team of the race just played.")]
            public GameObject ownLane;
            public TMP_Text rank, team, time;
        }

        public TMP_Text title;
        [Tooltip("{0} is the name of the map just raced.")]
        public string titleFormat = "{0} 맵 랭킹";
        public TMP_Text notice;
        public string emptyNotice = "아직 완주 기록이 없어요";
        public Row[] rows = new Row[0];
        [Tooltip("Optional line under the rows that says where the race just played landed. Hidden while there is no such line.")]
        public TMP_Text callout;
        public GameObject trailingSkip;
        public RankingBoardView hallOfFame;
        public ResultHallOfFameStage animatedHall;
        public TMP_Text championTeam, championTime;

        /// <summary>Names the map whose ranking this is.</summary>
        public void SetMap(string mapName) => title.text = string.Format(titleFormat, mapName);

        /// <summary>
        /// Lines must already be in rank order; anything beyond the authored rows is not shown. <paramref name="calloutText"/>
        /// is the line under the rows (the next team to beat); without it the line says where the race just played landed.
        /// </summary>
        public void Show(IReadOnlyList<ResultRankingLine> lines, string calloutText = null, bool morePlaces = false)
        {
            int count = lines == null ? 0 : lines.Count;
            bool highlightedOwnTeam = false;
            for (int i = 0; i < rows.Length; i++)
            {
                bool shown = i < count;
                rows[i].root.SetActive(shown);
                rows[i].skip.SetActive(shown && lines[i].skipsPlaces);
                if (!shown) continue;
                bool highlight = lines[i].own && !highlightedOwnTeam;
                rows[i].ownLane.SetActive(highlight);
                highlightedOwnTeam |= highlight;
                rows[i].rank.text = lines[i].rank;
                rows[i].team.text = lines[i].teamName;
                rows[i].time.text = NodleihiSession.CentisecondsText(lines[i].finishTimeMs / 10);
            }
            notice.text = emptyNotice;
            notice.gameObject.SetActive(count == 0);
            if (trailingSkip) trailingSkip.SetActive(count > 0 && morePlaces);
            string place = null;
            for (int i = 0; i < count; i++) if (lines[i].own) { place = lines[i].rank; break; }
            SetCallout(calloutText ?? Callout(place));
        }

        public void ShowHall(IReadOnlyList<RankingEntry> entries)
        {
            if (hallOfFame) hallOfFame.Show(entries);
            if (animatedHall) animatedHall.Show(entries);
            bool present = entries != null && entries.Count > 0;
            if (championTeam) championTeam.text = present ? entries[0].teamName : "첫 기록에 도전하세요";
            if (championTime) championTime.text = present ? NodleihiSession.CentisecondsText(entries[0].finishTimeMs / 10) : "";
        }

        /// <summary>"맵 신기록! 1위에 올랐어요" for first place, "맵 랭킹 N위에 올랐어요!", or a softer line beyond the ranks fetched.</summary>
        public static string Callout(string rank)
        {
            if (string.IsNullOrEmpty(rank)) return null;
            if (rank == "1") return "맵 신기록! 1위에 올랐어요";
            if (rank.EndsWith("+")) return "맵 랭킹 " + rank.TrimEnd('+') + "위 밖 · 다음엔 더 빠르게!";
            return "맵 랭킹 " + rank + "위에 올랐어요!";
        }

        private void SetCallout(string text)
        {
            if (!callout) return;
            callout.text = text ?? "";
            callout.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        /// <summary>Replaces the lines with one message, such as a loading or unavailable state.</summary>
        public void ShowNotice(string message)
        {
            foreach (var row in rows) { row.root.SetActive(false); row.skip.SetActive(false); }
            if (trailingSkip) trailingSkip.SetActive(false);
            if (hallOfFame) hallOfFame.ShowNotice(message);
            if (animatedHall) animatedHall.Release();
            if (championTeam) championTeam.text = "";
            if (championTime) championTime.text = "";
            notice.text = message;
            notice.gameObject.SetActive(true);
            SetCallout(null);
        }
    }
}
