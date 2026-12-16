using System;
using Noddsay.UI.Flow;
using UnityEngine;

namespace Noddsay.Nodleihi
{
    public enum NodleihiPage { Title, Login, Character, Map, Tutorial, Camera, Race, Result, Ranking }

    /// <summary>
    /// Selection-screen editing state over the shared <see cref="MatchSession"/>: whose turn, which card is
    /// previewed and the tutorial step. The picks array is the MatchSession's own array, so the UI and the
    /// match service never hold two copies of the selection.
    /// </summary>
    public sealed class NodleihiSession
    {
        public const int CharacterCount = MatchSession.CharacterCount;
        public readonly MatchSession Match;
        public int[] picks => Match.picks;
        public int turn;
        public int preview;
        public int tutorialStep;

        public NodleihiSession(MatchSession match) { Match = match ?? throw new ArgumentNullException(nameof(match)); }
        public int Count => Match.PickedCount;
        public int Owner(int character) => Match.OwnerOf(character);
        public bool Select(int character)
        {
            if (character < 0 || character >= CharacterCount || turn < 0 || Owner(character) >= 0) return false;
            picks[turn] = character;
            turn = Array.FindIndex(picks, p => p < 0);
            return true;
        }
        public void Repick(int player)
        {
            if (player < 0 || player >= picks.Length) return;
            preview = picks[player] >= 0 ? picks[player] : 0;
            picks[player] = -1; Match.characterIds[player] = null;
            turn = player;
        }
        public bool Replace(int player, int character)
        {
            if (player < 0 || player >= picks.Length || character < 0 || character >= CharacterCount) return false;
            int owner = Owner(character);
            if (owner >= 0 && owner != player) return false;
            picks[player] = character;
            turn = Array.FindIndex(picks, p => p < 0);
            return true;
        }
        /// <summary>Assigns four distinct characters out of the available set; false when fewer than four are available.</summary>
        public bool Randomize(Func<int, bool> available)
        {
            var pool = new System.Collections.Generic.List<int>();
            for (int c = 0; c < CharacterCount; c++) if (available == null || available(c)) pool.Add(c);
            if (pool.Count < picks.Length) return false;
            for (int i = 0; i < picks.Length; i++)
            {
                int j = UnityEngine.Random.Range(i, pool.Count);
                (pool[i], pool[j]) = (pool[j], pool[i]);
                picks[i] = pool[i];
            }
            turn = -1; preview = picks[0];
            return true;
        }
        public void Reset() { Match.ResetPicks(); turn = preview = tutorialStep = 0; Match.ResetRace(); }
        public static string TimeText(float time) => time < 0 ? "미완주" : CentisecondsText(Mathf.FloorToInt(time * 100));
        /// <summary>The race clock, minutes:seconds.hundredths, from whole hundredths of a second.</summary>
        public static string CentisecondsText(long n) => $"{n / 6000:00}:{n / 100 % 60:00}.{n % 100:00}";
    }
}
