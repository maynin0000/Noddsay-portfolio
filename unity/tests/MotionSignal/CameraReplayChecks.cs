using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Noddsay.Motion;

/// <summary>
/// Camera log replay bench (S15P31A206-258): a synthetic 4-rower game is judged live while its log is written the way
/// CameraMotionSource writes it (P/J before the judge, events, then F), and the replay must rebuild the same judgments.
/// </summary>
internal static class CameraReplayChecks
{
    private const double Fps = 15;
    private const int LKnee = 25, RKnee = 26;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal enum Act { Rest, Eagle, X }

    /// <summary>What each seat does at time t (seconds) in the synthetic game.</summary>
    internal static Act Doing(int slot, double t)
    {
        if (slot == 1 && t >= 6 && t < 8) return Act.Eagle;          // answers the Eagle request at 5 s
        if ((slot == 3 || slot == 4) && t >= 16 && t < 18) return Act.X; // answers the team-B EscapeX request at 15 s
        if ((slot == 3 || slot == 4) && t >= 25 && t < 27) return Act.X; // team escape without a request
        if ((slot == 3 || slot == 4) && t >= 30 && t < 32) return Act.Eagle; // team eagle without a request
        return Act.Rest;
    }

    internal static SeatPose Pose(Act act, double t, int slot, bool jitter)
    {
        var p = new SeatPose { present = true };
        for (int i = 0; i < p.landmarks.Length; i++) p.landmarks[i] = new PoseLandmark { x = .5, y = .5, visibility = .9 };
        double dx = (slot - 2.5) * .003, wob = jitter ? Math.Sin(t * 7.3 + slot) * .00004 : 0; // seats differ a little; jitter is below log precision
        void Set(int k, double x, double y) => p.landmarks[k] = new PoseLandmark { x = x + dx + wob, y = y + wob, visibility = .95 };
        Set(MoveRules.L_SH, .6, .4); Set(MoveRules.R_SH, .4, .4);
        Set(MoveRules.L_HIP, .6, .8); Set(MoveRules.R_HIP, .4, .8);
        Set(MoveRules.NOSE, .5, .2); Set(MoveRules.L_EYE, .52, .18); Set(MoveRules.R_EYE, .48, .18);
        Set(MoveRules.L_EL, .65, .55); Set(MoveRules.R_EL, .35, .55);
        Set(LKnee, .6, 1.1); Set(RKnee, .4, 1.1);
        p.world[MoveRules.L_SH] = new Joint3(.2, -.5, 0); p.world[MoveRules.R_SH] = new Joint3(-.2, -.5, 0);
        p.world[MoveRules.L_HIP] = new Joint3(.15, 0, 0); p.world[MoveRules.R_HIP] = new Joint3(-.15, 0, 0);
        p.world[LKnee] = new Joint3(.15, .45, -.05); p.world[RKnee] = new Joint3(-.15, .45, -.05);
        double row = Math.Sin(t * Math.PI * 1.2 + slot) * .08; // arms pull back and forth while resting from moves
        switch (act)
        {
            case Act.Eagle:
                Set(MoveRules.L_WR, .75, .45); Set(MoveRules.R_WR, .25, .45);
                break;
            case Act.X:
                Set(MoveRules.L_WR, .45, .3); Set(MoveRules.R_WR, .55, .3);
                Set(MoveRules.L_INDEX, .44, .28); Set(MoveRules.R_INDEX, .56, .28);
                break;
            default:
                Set(MoveRules.L_WR, .55, .65 + row); Set(MoveRules.R_WR, .45, .65 + row);
                p.world[MoveRules.L_WR] = new Joint3(.1, -.1, -.3 - row * 2); p.world[MoveRules.R_WR] = new Joint3(-.1, -.1, -.3 - row * 2);
                break;
        }
        p.world[MoveRules.L_EL] = new Joint3(.25, -.25, -.1); p.world[MoveRules.R_EL] = new Joint3(-.25, -.25, -.1);
        return p;
    }

    /// <summary>Plays the synthetic game through a live judge and returns the log text (and what the live judge decided).</summary>
    private static string LiveLog(RowingModel model, bool quantize, bool jitter, out int liveGes, out int liveTeamX, out int liveTeamEagle)
    {
        var sb = new StringBuilder();
        double now = 0;
        var core = new CameraMotionCore(model, () => now);
        core.SetRound(RoundState.Start);
        int ges = 0, tx = 0, te = 0;
        string T() => (now / 1000).ToString("0.000", Inv);
        core.GestureDetected += e => { ges++; sb.Append(T()).Append(",GES,").Append(e.requestId).Append(',').Append(e.playerSlot).Append(',').Append(e.motionCode).Append('\n'); };
        core.TeamEscapeDetected += team => { tx++; sb.Append(T()).Append(",TEAMX,").Append((int)team + 1).Append('\n'); };
        core.TeamMotionDetected += (team, code) => { te++; sb.Append(T()).Append(",TEAM,").Append((int)team + 1).Append(',').Append(code).Append('\n'); };
        core.RowStateChanged += e => sb.Append(T()).Append(",ROW,").Append(e.playerSlot).Append(',').Append(e.state).Append('\n');
        core.RequestNear += (id, slot, n) => sb.Append(T()).Append(",NEAR,").Append(CameraLogFormat.Near(id, slot, n)).Append('\n');
        sb.Append("#meta {\"schema\":1,\"eventId\":\"00000000-0000-4000-8000-000000000258\",\"clientVersion\":\"test\",\"mapId\":\"synthetic\"}\n");
        sb.Append("t,kind,slot,present,verdict,tracking,row,bowHit,nose,torso,scale,upright,moves,pFwd,pBack,pNone,sdy,sdz,smile\n");
        var requests = new List<(double at, MotionRequest req)>
        {
            (5, new MotionRequest { requestId = 1, playerSlot = 1, team = Team.A, motionCodes = new[] { MotionCode.Eagle }, windowMs = 3000 }),
            (10, new MotionRequest { requestId = 2, playerSlot = 2, team = Team.A, motionCodes = new[] { MotionCode.CircleO }, windowMs = 3000 }),
            (15, new MotionRequest { requestId = 3, playerSlot = 0, team = Team.B, motionCodes = new[] { MotionCode.EscapeX }, windowMs = 4000 }),
            (35, new MotionRequest { requestId = 4, playerSlot = 2, team = Team.A, motionCodes = new[] { MotionCode.Bow }, windowMs = 3000 }),
        };
        const double cancelAt = 35.5;
        var cancelled = false;
        for (int n = 0; n < 40 * Fps; n++)
        {
            double t = n / Fps;
            foreach (var (at, req) in requests)
                if (at > t - 1 / Fps && at <= t)
                {
                    now = Math.Round(t * 1000) - 1;
                    sb.Append(T()).Append(",REQ,").Append(req.requestId).Append(',').Append(req.playerSlot).Append(',').Append(req.team).Append(',')
                        .Append(string.Join("|", req.motionCodes)).Append(',').Append(req.windowMs).Append('\n');
                    core.Request(req);
                }
            if (!cancelled && t >= cancelAt)
            {
                cancelled = true;
                now = Math.Round(t * 1000) - 1;
                sb.Append(T()).Append(",CANCEL,4,500\n");
                core.Cancel(4);
            }
            now = Math.Round(t * 1000); // the log keeps ms; the live judge here uses the same ms so replay can match exactly
            var seats = new SeatPose[4];
            for (int slot = 1; slot <= 4; slot++)
            {
                var s = Pose(Doing(slot, t), t, slot, jitter);
                if (quantize) CameraLogFormat.Quantize(s);
                seats[MotionBrain.TileOfSlot(slot)] = s;
            }
            sb.Append(T()).Append(",P,").Append(CameraLogFormat.Ar(1)).Append(",0.0").Append('\n');
            for (int slot = 1; slot <= 4; slot++)
            {
                sb.Append(T()).Append(",J,").Append(slot).Append(',');
                CameraLogFormat.AppendJoints(sb, seats[MotionBrain.TileOfSlot(slot)]);
                sb.Append('\n');
            }
            core.Process(now, seats, 1, 0);
            for (int slot = 1; slot <= 4; slot++)
                sb.Append(T()).Append(",F,").Append(slot).Append(",1,Player,").Append(core.GetTracking(slot)).Append(',').Append(core.Brain.Row(slot))
                    .Append(",,,,,,").Append(CameraLogFormat.Moves(core.Brain.Solo(slot))).Append(",,,,,,\n");
        }
        liveGes = ges; liveTeamX = tx; liveTeamEagle = te;
        return sb.ToString();
    }

    public static void Run(Action<bool, string> check)
    {
        var model = RowingModel.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rowing-model.json")));

        // thresholds: defaults equal the rule constants, parse/diff round-trip
        check(MoveThresholds.Default.Diff() == "" && MoveThresholds.Default.EagleSpread == MoveRules.EagleSpread, "replay: default thresholds are the game's rule constants");
        var parsed = MoveThresholds.Parse("EagleSpread=1.5; CrocGap=0.55", out var err);
        check(parsed != null && err == null && parsed.Diff() == "EagleSpread=1.5; CrocGap=0.55" && MoveThresholds.Default.EagleSpread == 1.7,
            "replay: a threshold set parses over the defaults without touching them");
        check(MoveThresholds.Parse("Eagle=1", out err) == null && err != null, "replay: an unknown threshold name is rejected");

        // closeness: an eagle pose 0.1 shoulder widths short of the spread threshold names that condition
        var near = new MoveJudge();
        var short1 = Pose(Act.Eagle, 0, 2, false);
        short1.landmarks[MoveRules.L_WR].x = .66; short1.landmarks[MoveRules.R_WR].x = .34; // spread 1.6 (< 1.7)
        for (int i = 0; i < 10; i++) near.Step(i * 66.7, short1.landmarks, 1);
        var nm = near.Near(MoveKind.Eagle);
        check(!near.On[(int)MoveKind.Eagle] && nm.Cond == "EagleSpread" && Math.Abs(nm.Slack + .1) < 1e-6 && nm.Above,
            $"replay: near-miss names the failing eagle condition and its shortfall ({nm.Cond} {nm.Slack:0.000})");
        var nx = MoveRules.NearX(Pose(Act.X, 0, 1, false).landmarks, 1, MoveThresholds.Default);
        check(nx.Known && nx.Slack > 0, "replay: a crossed-wrist X frame has positive slack on every X condition");

        // live log → replay with the game's thresholds: identical judgments when the judge sees the logged precision
        var log = LiveLog(model, quantize: true, jitter: true, out var liveGes, out var liveTx, out var liveTe);
        var dump = Environment.GetEnvironmentVariable("REPLAY_DUMP"); // 경로를 주면 합성 경기 로그를 남긴다(Unity 재생 벤치 화면 확인용)
        if (!string.IsNullOrEmpty(dump)) File.WriteAllText(dump, log);
        var r = CameraLogReplay.Run(log, model);
        check(r.HasJoints && r.EventId.EndsWith("258") && r.ClientVersion == "test", "replay: reads P/J lines and the #meta line");
        check(r.Compared > 1500 && r.MovesSame == r.Compared && r.RowSame == r.Compared && r.TrackSame == r.Compared,
            $"replay: every compared seat-frame matches the live moves, rowing and tracking ({r.MovesSame}/{r.Compared}, row {r.RowSame}, track {r.TrackSame})");
        int same = 0, hit = 0;
        foreach (var q in r.Requests)
        {
            if ((q.LoggedMs == null) == (q.ReplayMs == null) && (q.LoggedMs == null || Math.Abs(q.LoggedMs.Value - q.ReplayMs.Value) < 1)) same++;
            if (q.ReplayMs != null) hit++;
        }
        check(r.Requests.Count == 4 && same == 4 && hit == 2 && liveGes == 2, $"replay: every request has the same outcome and latency as live ({same}/4, hits {hit})");
        check(r.LoggedTeamX == liveTx && r.ReplayTeamX == liveTx && liveTx == 1 && r.LoggedTeamEagle == liveTe && r.ReplayTeamEagle == liveTe && liveTe == 1,
            $"replay: always-on team X and team eagle fire the same as live (X {r.ReplayTeamX}/{liveTx}, eagle {r.ReplayTeamEagle}/{liveTe})");
        var o = r.Requests.Find(q => q.Id == 2);
        check(o != null && o.ReplayMs == null && o.Near.Count == 1 && o.Near[0].slot == 2 && o.Near[0].near.Best.Known && o.Near[0].near.Best.Slack < 0
              && o.Near[0].near.Best.Cond.StartsWith("O"),
            $"replay: a timed-out O request reports how far the rower was from O ({(o != null && o.Near.Count > 0 ? o.Near[0].near.Best.Cond + " " + o.Near[0].near.Best.Slack.ToString("0.00") : "none")})");
        var x = r.Requests.Find(q => q.Id == 3);
        check(x != null && x.Near.Count == 2 && x.Near.TrueForAll(s => s.near.Share >= MoveRules.Share), "replay: a team request reports both rowers' closeness");
        var c = r.Requests.Find(q => q.Id == 4);
        check(c != null && c.LoggedCancelled && !c.Counted, "replay: a request the game withdrew early is a cancel, not a miss");
        check(log.Contains(",NEAR,2,2,CircleO,"), "replay: the live judge writes the same NEAR line format to the log");

        // unquantized live input (what the game really sees) still replays the same at the log precision
        var exact = CameraLogReplay.Run(LiveLog(model, quantize: false, jitter: true, out _, out _, out _), model);
        check(exact.Compared > 0 && exact.MovesSame >= exact.Compared * .99, $"replay: full-precision live input still matches at log precision ({exact.MovesSame}/{exact.Compared})");

        // another threshold set changes the outcome: a far wider eagle spread loses the eagle request and the team eagle
        var strict = CameraLogReplay.Run(log, model, MoveThresholds.Parse("EagleSpread=3", out _));
        var e1 = strict.Requests.Find(q => q.Id == 1);
        check(strict.Thresholds == "EagleSpread=3" && e1 != null && e1.LoggedMs != null && e1.ReplayMs == null && strict.ReplayTeamEagle == 0,
            "replay: a stricter eagle threshold misses the logged eagle request and team eagle");
        check(r.OffRequestOnSec[(int)MoveKind.Eagle] > 1 && strict.OffRequestOnSec[(int)MoveKind.Eagle] == 0,
            $"replay: eagle-on time without a request is measured per threshold set ({r.OffRequestOnSec[(int)MoveKind.Eagle]:0.0}s -> {strict.OffRequestOnSec[(int)MoveKind.Eagle]:0.0}s)");

        // logs from before S15P31A206-258 have no joints and cannot be replayed
        var old = CameraLogReplay.Run("#meta {\"schema\":1,\"eventId\":\"x\"}\nt,kind\n0.100,F,1,1,Player,Tracked,None,,,,,,-,,,,,,\n", model);
        check(!old.HasJoints && old.Compared == 0 && old.Frames == 0, "replay: an old log without joints is reported as not replayable");

        // tutorial rowing instructions (RREQ / RREQEND): scored per instruction after the settle time, an empty seat counts as not seen
        var tut = new System.Text.StringBuilder("#meta {\"schema\":1,\"eventId\":\"tut\"}\nt,kind\n");
        for (var ms = 0; ms <= 9000; ms += 100)
        {
            tut.Append((ms / 1000.0).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append(",P,0.56250,0.0\n");
            if (ms == 0) tut.Append("0.050,RREQ,1,Forward,3000\n");
            if (ms == 3000) tut.Append("3.000,RREQEND,1,Forward,done\n");
            if (ms == 4000) tut.Append("4.000,RREQ,2,Backward,8000\n");
            if (ms == 5500) tut.Append("5.500,RREQEND,2,Backward,skip\n");
        }
        var ti = CameraLogReplay.Run(tut.ToString(), model);
        var f1 = ti.RowInstructions.Find(q => q.Slot == 1);
        var b2 = ti.RowInstructions.Find(q => q.Slot == 2);
        check(ti.RowInstructions.Count == 2 && f1.Dir == RowState.Forward && f1.End == "done" && Math.Abs(f1.EndMs - 3000) < 1e-6
              && b2.Dir == RowState.Backward && b2.End == "skip" && Math.Abs(b2.EndMs - 5500) < 1e-6,
            $"replay: tutorial rowing instructions are read with their direction, end time and end reason ({ti.RowInstructions.Count})");
        check(Math.Abs(f1.Sec - 2.0) < 0.15 && Math.Abs(f1.LostSec - f1.Sec) < 1e-9 && f1.CorrectSec == 0 && ti.RaceForwardSec == 0 && ti.RaceBackwardSec == 0,
            $"replay: an instruction is scored from {CameraLogReplay.InstructionSettleMs / 1000:0.#} s after it starts, an empty seat as not seen ({f1.Sec:0.00}s, lost {f1.LostSec:0.00}s)");

        // local copies hold the camera session (seat O check before RACE,begin, scenes after RACE,end); only the race is read, like the server copy
        string Local(bool raceLines)
        {
            var s = new System.Text.StringBuilder("#meta {\"schema\":1,\"eventId\":\"local\"}\nt,kind\n");
            for (var ms = 0; ms <= 8000; ms += 100)
            {
                var t = (ms / 1000.0).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
                if (raceLines && ms == 2000) s.Append("2.000,RACE,begin,local,local\n");
                s.Append(t).Append(",P,0.56250,0.0\n");
                if (ms == 1000) s.Append("1.000,REQ,1,1,A,CircleO,15000\n");   // seat O check before the race
                if (ms == 3000) s.Append("3.000,REQ,2,2,A,Eagle,4000\n");      // in the race
                if (ms == 7000) s.Append("7.000,REQ,3,1,A,CircleO,4000\n");    // after the race
                if (raceLines && ms == 5900) s.Append("5.950,RACE,end,completed\n");
            }
            return s.ToString();
        }
        var whole = CameraLogReplay.Run(Local(false), model);
        var race = CameraLogReplay.Run(Local(true), model);
        check(whole.Requests.Count == 3 && Math.Abs(whole.Seconds - 8.0) < 1e-6 && race.Requests.Count == 1 && race.Requests[0].Id == 2
              && race.Frames == 40 && Math.Abs(race.Seconds - 3.9) < 1e-6,
            $"replay: with RACE lines only RACE,begin..RACE,end is read (requests {race.Requests.Count}/{whole.Requests.Count}, {race.Seconds:0.0}s of {whole.Seconds:0.0}s)");
    }
}
