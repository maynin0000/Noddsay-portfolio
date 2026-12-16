using System;
using System.Collections.Generic;
using System.Linq;
using Noddsay.Motion;

/// <summary>Tutorial rowing cue lines (S15P31A206-284): one RREQ and exactly one RREQEND per seat, counted like the race
/// (state entry + every 0.8 s held), seats finishing early with done, the rest closed by timeout / skip / cancel.</summary>
internal static class RowingCueChecks
{
    public static void Run(Action<bool, string> check)
    {
        var lines = new List<string>();
        var cue = new RowingCueTracker((kind, rest) => lines.Add(kind + "," + rest));
        var rows = new RowState[5];

        cue.Begin(RowState.Forward, 0, slot => rows[slot], 8000, 3);
        check(lines.SequenceEqual(new[] { "RREQ,1,Forward,8000", "RREQ,2,Forward,8000", "RREQ,3,Forward,8000", "RREQ,4,Forward,8000" }),
            "rowing cue: one RREQ per seat with the exact Forward spelling and window ms");

        cue.Row(1, RowState.Forward, 100); cue.Tick(899);
        check(cue.Count(1) == 1, "rowing cue: entering the instructed direction counts one stroke");
        cue.Tick(900); cue.Tick(1700);
        check(cue.Count(1) == 3 && cue.IsDone(1) && lines.Last() == "RREQEND,1,Forward,done", "rowing cue: holding the direction repeats every 0.8 s like the race and closes that seat with done");

        cue.Row(2, RowState.Backward, 200); cue.Row(2, RowState.None, 300); cue.Row(2, RowState.Forward, 400); cue.Row(2, RowState.None, 500); cue.Row(2, RowState.Forward, 600);
        check(cue.Count(2) == 2 && !cue.IsDone(2), "rowing cue: opposite strokes do not count, separate forward entries do");
        check(!cue.Settled(slot => slot <= 2), "rowing cue: not settled while a visible seat is still short");
        check(cue.Settled(slot => slot == 1), "rowing cue: settled once every visible seat is done");

        cue.Row(2, RowState.None, 700); // seat 2 stops before reaching three
        cue.Tick(8000);
        check(!cue.Active && lines.Count(l => l.StartsWith("RREQEND,")) == 4 && lines.Skip(5).All(l => l.EndsWith(",timeout")),
            "rowing cue: window end closes the remaining seats with timeout, each seat exactly once");
        cue.End(CameraLogFormat.CueSkip);
        check(lines.Count == 8, "rowing cue: ending an already closed cue writes nothing");

        lines.Clear();
        rows[3] = RowState.Backward;
        cue.Begin(RowState.Backward, 10000, slot => rows[slot], 8000, 3);
        check(cue.Count(3) == 1, "rowing cue: a seat already rowing the instructed way counts at the start, like the race");
        cue.Begin(RowState.Forward, 11000, slot => RowState.None, 8000, 3);
        check(lines.Count(l => l.StartsWith("RREQEND,") && l.EndsWith(",cancel")) == 4, "rowing cue: a new cue closes the open one with cancel (never an unpaired RREQ)");
        cue.End(CameraLogFormat.CueSkip);
        var pairs = lines.GroupBy(l => l.Split(',')[1] + l.Split(',')[2]).All(g => g.Count(l => l.StartsWith("RREQ,")) == g.Count(l => l.StartsWith("RREQEND,")));
        check(pairs && lines.Count == 16 && lines.Skip(12).All(l => l.EndsWith(",Forward,skip")), "rowing cue: skip closes every open seat and every RREQ has its RREQEND");
    }
}
