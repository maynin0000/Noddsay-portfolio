using System;
using System.Collections.Generic;
using System.IO;
using Noddsay.Motion;

/// <summary>
/// Shadow judging (S15P31A206-259): candidate thresholds run beside the live judge on the same frames and requests,
/// never reach the game, and report outcomes in the race summary. The default-threshold shadow must agree with the live judge.
/// </summary>
internal static class CameraShadowChecks
{
    private static Dictionary<string, object> Group(Dictionary<string, object> shadow, string motion)
    {
        foreach (var o in (List<object>)shadow["requests"])
        {
            var g = (Dictionary<string, object>)o;
            if ((string)g["motion"] == motion) return g;
        }
        return null;
    }

    private static int N(Dictionary<string, object> g, string key) => g == null ? -1 : Convert.ToInt32(g[key]);

    public static void Run(Action<bool, string> check)
    {
        var model = RowingModel.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rowing-model.json")));

        var errors = new List<string>();
        var picked = CameraShadow.ParseCandidates("# comment\nA: EagleSpread=1.5\nB: Share=0.3\nC: CrocGap=0.5\nD: EagleLow=1.2\nE: Nope=1\n", errors);
        check(picked.Count == 2 && picked[0].name == "A" && picked[1].name == "C" && errors.Count == 3,
            $"shadow: candidates parse, skip defaults/unknown names and stop at two ({picked.Count} kept, {errors.Count} skipped)");

        double now = 0;
        var live = new CameraMotionCore(model, () => now);
        live.SetRound(RoundState.Start);
        var baseline = new CameraShadow(CameraShadow.BaselineName, MoveThresholds.Default, model);
        var strict = new CameraShadow("strict eagle", MoveThresholds.Parse("EagleSpread=3", out _), model);
        var shadows = new[] { baseline, strict };
        var shadowLines = new List<string>();
        strict.Log = line => shadowLines.Add(line);
        var liveHit = new HashSet<int>();
        var reacted = new List<int>();
        int liveX = 0, liveEagle = 0;
        live.GestureDetected += e => { liveHit.Add(e.requestId); reacted.Add(e.requestId); };
        live.TeamEscapeDetected += _ => liveX++;
        live.TeamMotionDetected += (_, c) => { if (c == MotionCode.Eagle) liveEagle++; };
        var stats = new CameraRaceStats(() => now);
        stats.Begin(Guid.NewGuid(), DateTimeOffset.Now, live.GetTracking, live.GetRow);
        live.GestureDetected += e => stats.Gesture(e.requestId);
        live.RequestNear += stats.Near;

        var requests = new List<(double at, MotionRequest req)>
        {
            (5, new MotionRequest { requestId = 1, playerSlot = 1, team = Team.A, motionCodes = new[] { MotionCode.Eagle }, windowMs = 3000 }),
            (10, new MotionRequest { requestId = 2, playerSlot = 2, team = Team.A, motionCodes = new[] { MotionCode.CircleO }, windowMs = 3000 }),
            (15, new MotionRequest { requestId = 3, playerSlot = 0, team = Team.B, motionCodes = new[] { MotionCode.EscapeX }, windowMs = 4000 }),
            (35, new MotionRequest { requestId = 4, playerSlot = 2, team = Team.A, motionCodes = new[] { MotionCode.Bow }, windowMs = 3000 }),
        };
        var cancelled = false;
        const double fps = 15;
        for (int n = 0; n < 40 * fps; n++)
        {
            double t = n / fps;
            now = Math.Round(t * 1000);
            foreach (var (at, req) in requests)
                if (at > t - 1 / fps && at <= t)
                {
                    stats.Request(req);
                    foreach (var s in shadows) s.Request(req, now);
                    live.Request(req);
                }
            if (!cancelled && t >= 35.5)
            {
                cancelled = true;
                stats.CancelRequest(4);
                foreach (var s in shadows) s.Cancel(4, now, liveHit.Contains(4));
                live.Cancel(4);
            }
            var seats = new SeatPose[4];
            for (int slot = 1; slot <= 4; slot++)
                seats[MotionBrain.TileOfSlot(slot)] = CameraReplayChecks.Pose(CameraReplayChecks.Doing(slot, t), t, slot, false);
            foreach (var s in shadows) s.Process(now, now, seats, 1); // shadows first, like CameraMotionSource
            live.Process(now, seats, 1, 0);
            stats.Frame(live.GetTracking, null, 0);
            foreach (var id in reacted) // the game withdraws a request as soon as the live judge answers it
            {
                stats.CancelRequest(id);
                foreach (var s in shadows) s.Cancel(id, now, liveHit.Contains(id));
                live.Cancel(id);
            }
            reacted.Clear();
        }

        var b = (Dictionary<string, object>)MiniJson.Parse(baseline.End(now));
        var s2 = (Dictionary<string, object>)MiniJson.Parse(strict.End(now));
        check((string)b["name"] == CameraShadow.BaselineName && (string)b["thresholds"] == "" && (string)s2["thresholds"] == "EagleSpread=3",
            "shadow: each result names its threshold set");
        check(N(Group(b, "Eagle"), "recognized") == 1 && N(Group(b, "CircleO"), "timedOut") == 1 && N(Group(b, "EscapeX"), "recognized") == 1
              && N(Group(b, "Bow"), "cancelled") == 1 && Convert.ToInt32(b["teamEscapes"]) == liveX && Convert.ToInt32(b["teamEagles"]) == liveEagle && liveEagle == 1,
            "shadow: the default-threshold shadow agrees with the live judge on every request and team move");
        check(N(Group(s2, "Eagle"), "recognized") == 0 && N(Group(s2, "Eagle"), "timedOut") == 1 && N(Group(s2, "Eagle"), "cancelled") == 0,
            "shadow: a request the game withdrew after the live hit still runs to its window for a stricter candidate (a miss, not a cancel)");
        check(Convert.ToInt32(s2["teamEagles"]) == 0 && N(Group(s2, "EscapeX"), "recognized") == 1, "shadow: the stricter eagle loses the team eagle but keeps escape X");
        var bOff = (Dictionary<string, object>)b["offRequestOnSec"];
        var sOff = (Dictionary<string, object>)s2["offRequestOnSec"];
        check(bOff.ContainsKey("Eagle") && Convert.ToDouble(bOff["Eagle"]) > 1 && !sOff.ContainsKey("Eagle"),
            "shadow: move-on time without a request is reported per threshold set");
        check(((List<object>)b["forwardSec"]).Count == 4, "shadow: forward rowing seconds per seat");
        check(shadowLines.Exists(l => l.StartsWith("GES,3,")) && shadowLines.Exists(l => l.StartsWith("TEAMX,")) && !shadowLines.Exists(l => l.StartsWith("GES,1,")),
            "shadow: the shadow writes its own detections as log lines (never sent to the game)");

        var summary = stats.End(true, new CameraInfo { Name = "cam", Width = 640, Height = 360 }, null,
            new RaceMeta { ClientVersion = "test", MapId = "synthetic", MapVersion = "local", RulesVersion = "local" }, "[" + baseline.End(now) + "," + strict.End(now) + "]");
        var dump = Environment.GetEnvironmentVariable("SUMMARY_DUMP"); // 경로를 주면 확장 칸이 들어간 요약 예시를 남긴다(백엔드 시험용)
        if (!string.IsNullOrEmpty(dump)) File.WriteAllText(dump, summary);
        var parsed = (Dictionary<string, object>)MiniJson.Parse(summary);
        check(parsed.ContainsKey("shadow") && ((List<object>)parsed["shadow"]).Count == 2 && Convert.ToInt32(parsed["schema"]) == 1,
            "shadow: the race summary carries the shadow results as an extension field");
        var latency = (List<object>)parsed["latency"];
        var eagleMs = latency.Find(o => (string)((Dictionary<string, object>)o)["motion"] == "Eagle");
        check(eagleMs != null && ((List<object>)((Dictionary<string, object>)eagleMs)["ms"]).Count == 1 && latency.Count == 2,
            "summary: latency lists every recognized request's ms per motion group (to pool medians across games)");
        var near = parsed.ContainsKey("near") ? (List<object>)parsed["near"] : new List<object>();
        var o2 = near.Count == 1 ? (Dictionary<string, object>)near[0] : null;
        check(o2 != null && (string)o2["motion"] == "CircleO" && Convert.ToInt32(o2["slot"]) == 2 && ((string)o2["cond"]).StartsWith("O")
              && Convert.ToDouble(o2["slack"]) < 0 && o2["above"] is bool,
            "summary: near lists the timed-out request's closeness (cancelled and recognized requests are left out)");
        var stats3 = new CameraRaceStats(() => now);
        stats3.Begin(Guid.NewGuid(), DateTimeOffset.Now, live.GetTracking, live.GetRow);
        var start = now;
        stats3.Request(new MotionRequest { requestId = 9, playerSlot = 0, team = Team.A, motionCodes = new[] { MotionCode.Tada }, windowMs = 5000 });
        now = start + 4950; stats3.CancelRequest(9);
        stats3.Request(new MotionRequest { requestId = 10, playerSlot = 0, team = Team.A, motionCodes = new[] { MotionCode.Hula }, windowMs = 5000 });
        now = start + 6000; stats3.CancelRequest(10);
        var s3 = (Dictionary<string, object>)MiniJson.Parse(stats3.End(true, new CameraInfo { Name = "cam", Width = 640, Height = 360 }, null,
            new RaceMeta { ClientVersion = "test", MapId = "synthetic", MapVersion = "local", RulesVersion = "local" }));
        Dictionary<string, object> G(string m) { foreach (var x in (List<object>)s3["requests"]) if ((string)((Dictionary<string, object>)x)["motion"] == m) return (Dictionary<string, object>)x; return null; }
        check(N(G("Tada"), "timedOut") == 1 && N(G("Hula"), "cancelled") == 1,
            "summary: a defence request withdrawn 50 ms before its window ends counts as a timeout, one withdrawn early as a cancel");
        var stats2 = new CameraRaceStats(() => now);
        stats2.Begin(Guid.NewGuid(), DateTimeOffset.Now, live.GetTracking, live.GetRow);
        var big = "[{\"name\":\"" + new string('x', 20000) + "\"}]";
        var trimmed = stats2.End(true, new CameraInfo { Name = "cam", Width = 640, Height = 360 }, null,
            new RaceMeta { ClientVersion = "test", MapId = "synthetic", MapVersion = "local", RulesVersion = "local" }, big);
        check(!trimmed.Contains("\"shadow\"") && System.Text.Encoding.UTF8.GetByteCount(trimmed) <= 16 * 1024, "shadow: a shadow block that would break the 16KB summary limit is left out");
    }
}
