using System;
using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.UI.Flow
{
    /// <summary>게임 중 찍힌 사진 한 장. 결과 화면을 나가면 지워져요(서버·디스크에 자동 저장 안 함).</summary>
    public sealed class RacePhoto
    {
        public Texture2D texture;
        public string zoneName;
        public DateTime takenAt;
    }

    /// <summary>한 판(캐릭터 선택 → 결과) 동안만 살아 있는 임시 데이터.</summary>
    public sealed class MatchSession
    {
        public const int PlayerCount = 4;
        public const int TeamCount = 2;
        public const int CharacterCount = 8;

        /// <summary>플레이어(0=1P … 3=4P)가 고른 캐릭터 번호(0~7). -1이면 아직 안 고름.</summary>
        public readonly string[] characterIds = new string[4];
        public readonly int[] picks = { -1, -1, -1, -1 };
        public string mapId = "river";
        public string mapName = "강";
        public const int TeamNameLimit = 12;
        private readonly string[] teamNames = { "TEAM 1", "TEAM 2" };

        public string GetTeamName(int team) => teamNames[Mathf.Clamp(team, 0, TeamCount - 1)];
        public void SetTeamName(int team, string value)
        {
            if (team < 0 || team >= TeamCount) return;
            var clean = new System.Text.StringBuilder();
            foreach (char c in value ?? "")
            {
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_') clean.Append(c);
                if (clean.Length == TeamNameLimit) break;
            }
            string name = clean.ToString().Trim();
            teamNames[team] = name.Length == 0 ? "TEAM " + (team + 1) : name;
        }

        /// <summary>팀별 완주 시간(초). -1이면 완주 못 함.</summary>
        public readonly float[] finishTimes = { -1f, -1f };
        /// <summary>팀별 박자 맞춤 비율(0~1). 결과 화면 "케미 한마디"에 써요.</summary>
        public readonly float[] syncRates = { 0f, 0f };
        public int winnerTeam = -1;
        public readonly List<RacePhoto> photos = new List<RacePhoto>();

        public static int TeamOf(int player) => player / 2;
        public static string PlayerLabel(int player) => (player + 1) + "P";
        public static string TeamName(int team) => team == 0 ? "1팀" : "2팀";
        public static string TeamLabel(int team) => team == 0 ? "1팀 (1P·2P)" : "2팀 (3P·4P)";

        public int PickedCount
        {
            get { int n = 0; for (int i = 0; i < PlayerCount; i++) if (picks[i] >= 0) n++; return n; }
        }

        public int OwnerOf(int character)
        {
            for (int i = 0; i < PlayerCount; i++) if (picks[i] == character) return i;
            return -1;
        }

        public void ResetPicks() { for (int i = 0; i < PlayerCount; i++) { picks[i] = -1; characterIds[i] = null; } }

        /// <summary>샌드박스에서 중간 화면으로 바로 건너뛸 때 빈 자리를 채워요.</summary>
        public void EnsurePicks()
        {
            for (int p = 0; p < PlayerCount; p++)
            {
                if (picks[p] >= 0) continue;
                for (int c = 0; c < CharacterCount; c++)
                    if (OwnerOf(c) < 0) { picks[p] = c; break; }
            }
        }

        public void ResetRace()
        {
            finishTimes[0] = finishTimes[1] = -1f;
            syncRates[0] = syncRates[1] = 0f;
            winnerTeam = -1;
            ClearPhotos();
        }

        public void ClearPhotos()
        {
            foreach (var photo in photos)
                if (photo.texture) UnityEngine.Object.Destroy(photo.texture);
            photos.Clear();
        }

        public static string FormatTime(float seconds, char separator = '.')
        {
            if (seconds < 0f) return "--:--" + separator + "--";
            int total = Mathf.FloorToInt(seconds * 100f);
            return string.Format("{0:00}:{1:00}{2}{3:00}", total / 6000, total / 100 % 60, separator, total % 100);
        }
    }
}
