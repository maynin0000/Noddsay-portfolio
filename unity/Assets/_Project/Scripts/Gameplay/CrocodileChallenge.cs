using Noddsay.Motion;

namespace Noddsay.Gameplay
{
    public enum CrocodileTeamState { Idle, Held, Escaped }

    /// <summary>
    /// Per-team crocodile escape bookkeeping, free of UnityEngine so tests/MotionSignal can check it.
    /// Each team is held independently; both of its seats get individual CrocClap requests (one motion per
    /// request, re-issued after each success) and their accepted claps add up to the required count.
    /// A gesture counts only when it answers the pending request of that exact seat with the CrocClap code.
    /// </summary>
    public sealed class CrocodileChallenge
    {
        public const int TeamCount = VisionPlayerState.TeamCount;
        public const int SeatsPerTeam = VisionPlayerState.PlayerCount / VisionPlayerState.TeamCount;

        private readonly CrocodileTeamState[] states = new CrocodileTeamState[TeamCount];
        private readonly int[] claps = new int[TeamCount];
        private readonly int[,] requests = new int[TeamCount, SeatsPerTeam];
        private int required;

        public CrocodileChallenge(int requiredClaps) { Required = requiredClaps; }

        /// <summary>Claps a team needs in total (both seats combined). Never below one.</summary>
        public int Required { get => required; set => required = value < 1 ? 1 : value; }
        public CrocodileTeamState State(int team) => ValidTeam(team) ? states[team] : CrocodileTeamState.Idle;
        public int Claps(int team) => ValidTeam(team) ? claps[team] : 0;
        public bool IsHeld(int team) => State(team) == CrocodileTeamState.Held;
        public bool IsComplete(int team) => Claps(team) >= Required;
        public int Request(int team, int seat) => ValidSeat(team, seat) ? requests[team, seat] : 0;
        public bool NeedsRequest(int team, int seat) => IsHeld(team) && !IsComplete(team) && Request(team, seat) == 0;
        /// <summary>1-based motion playerSlot of a seat: 1P·2P are team 0, 3P·4P are team 1.</summary>
        public static int SeatSlot(int team, int seat) => team * SeatsPerTeam + seat + 1;

        public bool Hold(int team)
        {
            if (!ValidTeam(team) || states[team] != CrocodileTeamState.Idle) return false;
            states[team] = CrocodileTeamState.Held;
            claps[team] = 0;
            ClearRequests(team);
            return true;
        }

        public bool Release(int team)
        {
            if (!ValidTeam(team) || states[team] != CrocodileTeamState.Held) return false;
            states[team] = CrocodileTeamState.Escaped;
            ClearRequests(team);
            return true;
        }

        public void Reset(int team)
        {
            if (!ValidTeam(team)) return;
            states[team] = CrocodileTeamState.Idle;
            claps[team] = 0;
            ClearRequests(team);
        }

        public void ResetAll() { for (int team = 0; team < TeamCount; team++) Reset(team); }

        public void SetRequest(int team, int seat, int requestId)
        {
            if (ValidSeat(team, seat)) requests[team, seat] = requestId > 0 ? requestId : 0;
        }

        /// <summary>Forgets a seat's pending request and returns the id it had (0 = none).</summary>
        public int ClearRequest(int team, int seat)
        {
            if (!ValidSeat(team, seat)) return 0;
            int id = requests[team, seat];
            requests[team, seat] = 0;
            return id;
        }

        /// <summary>
        /// Accepts a detected motion. Returns the team it counted for, or -1 when the request id is not pending for a
        /// held team, the seat does not match the slot, or the code is not CrocClap (wrong team, duplicate, expired,
        /// cancelled or stale results never count).
        /// </summary>
        public int Accept(int requestId, MotionCode code, int playerSlot)
        {
            if (requestId <= 0 || code != MotionCode.CrocClap) return -1;
            for (int team = 0; team < TeamCount; team++)
            {
                if (states[team] != CrocodileTeamState.Held) continue;
                for (int seat = 0; seat < SeatsPerTeam; seat++)
                {
                    if (requests[team, seat] != requestId) continue;
                    if (playerSlot != SeatSlot(team, seat)) return -1;
                    requests[team, seat] = 0;
                    if (claps[team] < Required) claps[team]++;
                    return team;
                }
            }
            return -1;
        }

        /// <summary>Drops an expired or cancelled request so the seat can be asked again; false when it was not ours.</summary>
        public bool Expire(int requestId, out int team, out int seat)
        {
            if (requestId > 0)
                for (team = 0; team < TeamCount; team++)
                    for (seat = 0; seat < SeatsPerTeam; seat++)
                        if (requests[team, seat] == requestId) { requests[team, seat] = 0; return true; }
            team = -1; seat = -1;
            return false;
        }

        private void ClearRequests(int team) { for (int seat = 0; seat < SeatsPerTeam; seat++) requests[team, seat] = 0; }
        private static bool ValidTeam(int team) => team >= 0 && team < TeamCount;
        private static bool ValidSeat(int team, int seat) => ValidTeam(team) && seat >= 0 && seat < SeatsPerTeam;
    }
}
