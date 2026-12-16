using System;
using Noddsay.Motion;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// Per-team bookkeeping of a lightning-arrow hit, free of UnityEngine so tests/MotionSignal can check it.
    /// A struck team owns at most one pending team motion request (both rowers, any allowed defence motion).
    /// A detected motion counts only when it answers that exact request id for that team with an allowed code;
    /// results from the other team, another code, a cancelled, expired or already consumed request never count.
    /// Timing (window, maximum hold) belongs to the caller; this class only decides what a result means.
    /// </summary>
    public sealed class LightningDefense
    {
        public const int TeamCount = VisionPlayerState.TeamCount;

        private readonly bool[] struck = new bool[TeamCount];
        private readonly int[] requests = new int[TeamCount];

        public bool IsStruck(int team) => ValidTeam(team) && struck[team];
        public int Request(int team) => ValidTeam(team) ? requests[team] : 0;
        public bool NeedsRequest(int team) => IsStruck(team) && requests[team] == 0;
        public bool AnyStruck { get { foreach (bool hit in struck) if (hit) return true; return false; } }

        /// <summary>Marks a team as hit. False when the team is invalid or already struck (one arrow at a time).</summary>
        public bool Strike(int team)
        {
            if (!ValidTeam(team) || struck[team]) return false;
            struck[team] = true;
            requests[team] = 0;
            return true;
        }

        public void SetRequest(int team, int requestId)
        {
            if (ValidTeam(team) && struck[team]) requests[team] = requestId > 0 ? requestId : 0;
        }

        /// <summary>Forgets the pending request of a team and returns the id it had (0 = none).</summary>
        public int ClearRequest(int team)
        {
            if (!ValidTeam(team)) return 0;
            int id = requests[team];
            requests[team] = 0;
            return id;
        }

        /// <summary>
        /// Accepts a detected motion. Returns the defending team, or -1 when the request id is not the pending request of a
        /// struck team, the result is not a team result (playerSlot 0) for that team, or the code is not an allowed defence.
        /// Accepting consumes the request; the caller releases the team.
        /// </summary>
        public int Accept(int requestId, MotionCode code, int playerSlot, Team team, MotionCode[] allowed)
        {
            if (requestId <= 0 || playerSlot != 0 || allowed == null) return -1;
            for (int t = 0; t < TeamCount; t++)
            {
                if (!struck[t] || requests[t] != requestId) continue;
                if ((int)team != t || Array.IndexOf(allowed, code) < 0) return -1;
                requests[t] = 0;
                return t;
            }
            return -1;
        }

        /// <summary>Drops an expired or cancelled request so the team can be asked again; false when it was not ours.</summary>
        public bool Expire(int requestId, out int team)
        {
            if (requestId > 0)
                for (team = 0; team < TeamCount; team++)
                    if (requests[team] == requestId) { requests[team] = 0; return true; }
            team = -1;
            return false;
        }

        /// <summary>Ends the hit (defended, timed out or reset). False when the team was not struck.</summary>
        public bool Release(int team)
        {
            if (!IsStruck(team)) return false;
            struck[team] = false;
            requests[team] = 0;
            return true;
        }

        public void ResetAll() { for (int team = 0; team < TeamCount; team++) Release(team); }

        private static bool ValidTeam(int team) => team >= 0 && team < TeamCount;
    }
}
