using System;
using System.Collections.Generic;
using Noddsay.Core;
using Noddsay.Nodleihi.Characters;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>One finished team's place on a map's ranking. The crew may be unknown.</summary>
    public readonly struct RankingEntry
    {
        public readonly string teamName;
        public readonly long finishTimeMs;
        public readonly NodleihiCharacter first, second;
        public RankingEntry(string teamName, long finishTimeMs, NodleihiCharacter first = null, NodleihiCharacter second = null)
        {
            this.teamName = teamName; this.finishTimeMs = finishTimeMs; this.first = first; this.second = second;
        }
    }

    /// <summary>
    /// One map's ranking board: the leading teams stand on the podium with their crew, the rest are listed
    /// below in rank order. A single notice replaces both when there is nothing to show.
    /// </summary>
    public sealed class RankingBoardView : MonoBehaviour
    {
        /// <summary>A podium step. The step itself stays in view when no team has reached its rank yet.</summary>
        [Serializable]
        public struct Step
        {
            public TMP_Text team, time;
            public Image first, second;
        }

        [Serializable]
        public struct Row
        {
            public GameObject root;
            public TMP_Text team, time;
        }

        [Tooltip("The map whose finished teams this board lists.")]
        public StageDefinition stage;
        public TMP_Text notice;
        public string emptyNotice = "아직 완주 기록이 없어요";
        public GameObject podium;
        [Tooltip("Worn by the first-place crew; hidden when that crew is unknown.")]
        public GameObject crown;
        [Tooltip("First place onwards. Each step's rank is authored in the prefab.")]
        public Step[] steps = new Step[0];
        [Tooltip("The places after the podium, in rank order. Each row's rank number is authored in the prefab.")]
        public Row[] rows = new Row[0];

        /// <summary>How many teams the board can show.</summary>
        public int Places => steps.Length + rows.Length;

        /// <summary>Entries must already be in rank order; anything beyond the authored places is not shown.</summary>
        public void Show(IReadOnlyList<RankingEntry> entries)
        {
            int count = entries == null ? 0 : entries.Count;
            podium.SetActive(count > 0);
            if (crown) crown.SetActive(count > 0 && (entries[0].first || entries[0].second));
            for (int i = 0; i < steps.Length; i++)
            {
                bool taken = i < count;
                steps[i].team.text = taken ? entries[i].teamName : "";
                steps[i].time.text = taken ? Time(entries[i]) : "";
                Stand(steps[i].first, taken ? entries[i].first : null);
                Stand(steps[i].second, taken ? entries[i].second : null);
            }
            for (int i = 0; i < rows.Length; i++)
            {
                int place = steps.Length + i;
                rows[i].root.SetActive(place < count);
                if (place >= count) continue;
                rows[i].team.text = entries[place].teamName;
                rows[i].time.text = Time(entries[place]);
            }
            notice.text = emptyNotice;
            notice.gameObject.SetActive(count == 0);
        }

        /// <summary>Replaces the places with one message, such as a loading or unavailable state.</summary>
        public void ShowNotice(string message)
        {
            podium.SetActive(false);
            foreach (var row in rows) row.root.SetActive(false);
            notice.text = message;
            notice.gameObject.SetActive(true);
        }

        // Whole milliseconds, so a record never loses a hundredth to float rounding.
        private static string Time(RankingEntry entry) => NodleihiSession.CentisecondsText(entry.finishTimeMs / 10);

        private static void Stand(Image figure, NodleihiCharacter character)
        {
            var sprite = !character ? null : character.standing ? character.standing : character.portrait;
            figure.sprite = sprite;
            figure.enabled = sprite;
        }
    }
}
