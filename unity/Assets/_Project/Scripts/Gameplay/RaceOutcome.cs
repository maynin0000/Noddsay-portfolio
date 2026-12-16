namespace Noddsay.Gameplay
{
    /// <summary>
    /// Finish rule of a two-team race, kept free of UnityEngine so tests/MotionSignal can check it.
    /// The first team across the finish line wins (game design v1); the other team gets a grace period to
    /// finish for its own record, after which the race ends with that team marked as not finished (-1).
    /// </summary>
    public static class RaceOutcome
    {
        public const int NoWinner = -1;

        /// <summary>Winner by finish time: an unfinished team never beats a finished one; an exact tie goes to team 1 (index 0).</summary>
        public static int Winner(float[] finishTimes)
        {
            if (finishTimes == null || finishTimes.Length < 2) return NoWinner;
            bool a = finishTimes[0] >= 0f, b = finishTimes[1] >= 0f;
            if (!a && !b) return NoWinner;
            if (a && !b) return 0;
            if (!a && b) return 1;
            return finishTimes[0] <= finishTimes[1] ? 0 : 1;
        }

        /// <summary>
        /// True when the race is over: both teams finished, or the first finisher has waited longer than the
        /// grace period, or the overall time limit (0 = none) has passed.
        /// </summary>
        public static bool IsOver(float[] finishTimes, float elapsed, float secondTeamGraceSeconds, float timeLimitSeconds)
        {
            if (finishTimes == null || finishTimes.Length < 2) return false;
            bool a = finishTimes[0] >= 0f, b = finishTimes[1] >= 0f;
            if (a && b) return true;
            if (timeLimitSeconds > 0f && elapsed >= timeLimitSeconds) return true;
            if (!a && !b) return false;
            float first = a ? finishTimes[0] : finishTimes[1];
            return elapsed - first >= secondTeamGraceSeconds;
        }

        /// <summary>Seconds the slower team still has once the first team is in; 0 when nobody finished or the race is over.</summary>
        public static float GraceRemaining(float[] finishTimes, float elapsed, float secondTeamGraceSeconds)
        {
            if (finishTimes == null || finishTimes.Length < 2) return 0f;
            bool a = finishTimes[0] >= 0f, b = finishTimes[1] >= 0f;
            if (a == b) return 0f;
            float first = a ? finishTimes[0] : finishTimes[1];
            float remaining = secondTeamGraceSeconds - (elapsed - first);
            return remaining > 0f ? remaining : 0f;
        }
    }
}
