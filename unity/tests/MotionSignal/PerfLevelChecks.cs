using System;
using Noddsay.Motion;

/// <summary>
/// Automatic performance levels (PerfLevelCore): when the camera keeps delivering frames but recognition falls behind
/// (2026-11-23 battery games: 7-8 processed frames/s, most frames skipped), the screen side steps down one level at a time;
/// a webcam that is itself slow (dim room) never lowers anything, and recovery waits and backs off if it bounces.
/// </summary>
internal static class PerfLevelChecks
{
    // one report per second: delivered frames, processed frames, skipped frames, mean latency
    private static bool Feed(PerfLevelCore core, ref double t, int seconds, int delivered, int done, int skipped, double latency)
    {
        var changed = false;
        for (var i = 0; i < seconds; i++) { t += 1; changed |= core.Report(t, delivered, done, skipped, latency, 1); }
        return changed;
    }

    public static void Run(Action<bool, string> check)
    {
        var t = 0.0;
        var core = new PerfLevelCore();
        Feed(core, ref t, 2, 20, 8, 12, 120);
        check(core.Level == 0, "perf level: two slow seconds are not enough to step down");
        Feed(core, ref t, 1, 20, 8, 12, 120);
        check(core.Level == 1 && core.Reason.StartsWith("느림"), "perf level: three slow seconds (8 frames/s, 60% skipped) step down to level 1");
        Feed(core, ref t, 4, 20, 8, 12, 120);
        check(core.Level == 1, "perf level: the next step waits 5 s to see the effect of the last one");
        Feed(core, ref t, 1, 20, 8, 12, 120);
        check(core.Level == 2, "perf level: still slow after the wait steps down again");
        Feed(core, ref t, 30, 20, 8, 12, 120);
        check(core.Level == PerfLevelCore.MaxLevel && PerfLevelCore.MaxLevel == 2, "perf level: never goes past the last level (2: shadows stay on)");

        var dim = new PerfLevelCore(); var td = 0.0;
        Feed(dim, ref td, 60, 10, 10, 0, 40);
        check(dim.Level == 0, "perf level: a webcam that only sends 10 frames/s while recognition keeps up (no skips, 40 ms) lowers nothing");
        var dimSlow = new PerfLevelCore(); var tds = 0.0;
        Feed(dimSlow, ref tds, 60, 10, 9, 0, 90);
        check(dimSlow.Level == 0, "perf level: a 10 frames/s webcam with no skips lowers nothing even at 90 ms latency (2026-11-23 editor test)");

        var rec = new PerfLevelCore(); var tr = 0.0;
        Feed(rec, ref tr, 3, 20, 7, 13, 130);
        check(rec.Level == 1, "perf level: recovery setup steps down to level 1");
        Feed(rec, ref tr, 14, 20, 17, 2, 45);
        check(rec.Level == 1, "perf level: fourteen fast seconds are not enough to step back up");
        Feed(rec, ref tr, 1, 20, 17, 2, 45);
        check(rec.Level == 0 && rec.Reason.StartsWith("회복"), "perf level: fifteen fast seconds (17 frames/s) step back up");
        Feed(rec, ref tr, 5, 20, 7, 13, 130); // 5 s: a step down also waits 5 s after the step up
        check(rec.Level == 1 && rec.RecoverHold == 2 * PerfLevelCore.RecoverHoldS, "perf level: slowing again right after stepping up doubles the wait before the next step up");
        Feed(rec, ref tr, 20, 20, 17, 2, 45);
        check(rec.Level == 1, "perf level: after a bounce, 15 fast seconds are not enough (waits 30 s)");
        Feed(rec, ref tr, 10, 20, 17, 2, 45);
        check(rec.Level == 0, "perf level: after the longer wait it steps up");

        var idle = new PerfLevelCore(); var ti = 0.0;
        Feed(idle, ref ti, 2, 20, 8, 12, 120);
        Feed(idle, ref ti, 1, 0, 0, 0, double.NaN);
        Feed(idle, ref ti, 2, 20, 8, 12, 120);
        check(idle.Level == 0, "perf level: seconds without webcam frames (reopening, paused) reset the slow count");
    }
}
