using System;
using System.Collections.Generic;
using System.IO;
using Noddsay.Motion;

/// <summary>Camera log lines for the replay tool: ITEM (team items held), PNEAR (two-person request near score).</summary>
internal static class CameraLogLineChecks
{
    public static void Run(Action<bool, string> check)
    {
        Items(check);
        PairNear(check);
    }

    private static void Items(Action<bool, string> check)
    {
        var watch = new CameraItemWatch();
        var lines = new List<string>();
        void Emit(string l) => lines.Add(l);
        var none = new List<string>();
        watch.Observe(0, none, false, Emit);
        watch.Observe(1, none, false, Emit);
        check(string.Join(";", lines) == "1,start,-,-;2,start,-,-", "item watch writes the held items of both teams once at the start");
        lines.Clear();
        watch.Observe(0, none, false, Emit);
        check(lines.Count == 0, "item watch writes nothing while nothing changes");
        watch.Observe(0, none, true, Emit);
        watch.Observe(0, none, true, Emit);
        watch.Observe(0, new List<string> { "Wings" }, false, Emit);
        watch.Observe(0, new List<string> { "Wings", "Siren" }, false, Emit);
        watch.Observe(0, new List<string> { "Siren" }, false, Emit);
        check(string.Join(";", lines) == "1,roll,-,-;1,got,Wings,Wings;1,got,Siren,Wings|Siren;1,used,Wings,Siren",
            "item watch: roulette start once, each new item, the oldest item used, held list after each");
        watch.Reset();
        lines.Clear();
        watch.Observe(1, new List<string> { "LightningArrow" }, false, Emit);
        check(string.Join(";", lines) == "2,start,-,LightningArrow", "a new race starts over with the held list");
    }

    // Standing rower like CameraEagleChecks; hl = 'high and low hands toward the partner' (the fusion part of one person).
    // towardRight: the partner is to the right in the original image (PairJudge person A).
    private static SeatPose Pose(bool hl, bool towardRight)
    {
        var p = new SeatPose { present = true };
        for (int i = 0; i < p.landmarks.Length; i++) p.landmarks[i] = new PoseLandmark { x = .5, y = .5, visibility = 1 };
        p.landmarks[MoveRules.L_SH].x = .6; p.landmarks[MoveRules.L_SH].y = .4;
        p.landmarks[MoveRules.R_SH].x = .4; p.landmarks[MoveRules.R_SH].y = .4;
        p.landmarks[MoveRules.L_HIP].x = .6; p.landmarks[MoveRules.L_HIP].y = .8;
        p.landmarks[MoveRules.R_HIP].x = .4; p.landmarks[MoveRules.R_HIP].y = .8;
        p.landmarks[MoveRules.NOSE].y = .2;
        p.world[MoveRules.L_SH] = new Joint3(.2, -.5, 0); p.world[MoveRules.R_SH] = new Joint3(-.2, -.5, 0);
        p.world[MoveRules.L_HIP] = new Joint3(.15, 0, 0); p.world[MoveRules.R_HIP] = new Joint3(-.15, 0, 0);
        double s = towardRight ? 1 : -1;
        if (hl)
        {
            p.landmarks[MoveRules.L_WR].x = .5 + s * .15; p.landmarks[MoveRules.L_WR].y = .25;
            p.landmarks[MoveRules.R_WR].x = .5 + s * .12; p.landmarks[MoveRules.R_WR].y = .6;
        }
        else
        {
            p.landmarks[MoveRules.L_WR].x = .55; p.landmarks[MoveRules.L_WR].y = .7;
            p.landmarks[MoveRules.R_WR].x = .45; p.landmarks[MoveRules.R_WR].y = .7;
        }
        return p;
    }

    private static void PairNear(Action<bool, string> check)
    {
        check(MotionBrain.PairSlot(0, 0) == 2 && MotionBrain.PairSlot(0, 1) == 1 && MotionBrain.PairSlot(1, 0) == 4 && MotionBrain.PairSlot(1, 1) == 3,
            "pair judge person A is 2P / 4P and person B is 1P / 3P");
        var model = RowingModel.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rowing-model.json")));
        double now = 0;
        int frame = 0;
        var core = new CameraMotionCore(model, () => now);
        var near = new List<string>();
        core.RequestPairNear += (id, n) => near.Add(CameraLogFormat.PairNear(id, n));
        var solo = 0;
        core.RequestNear += (id, slot, n) => solo++;
        core.SetRound(RoundState.Start);
        void Frames(int count, bool hl2)
        {
            for (int k = 0; k < count; k++)
            {
                now = frame++ * (1000.0 / 30);
                var seats = new SeatPose[4];
                for (int slot = 1; slot <= 4; slot++)
                    seats[MotionBrain.TileOfSlot(slot)] = Pose(slot == 2 && hl2, slot == 2 || slot == 4);
                core.Process(now, seats, 1, 0);
            }
        }
        Frames(30, false);
        core.Request(new MotionRequest { requestId = 9, playerSlot = 0, team = Team.A, motionCodes = new[] { MotionCode.Fusion }, windowMs = 4000 });
        Frames(60, true); // 2P holds the fusion part, 1P does nothing
        core.Cancel(9);   // the game withdraws the request: the near score is written then
        check(near.Count == 1 && near[0] == "9,Fusion,0.00,1,0.00,2,1.00",
            "a two-person request writes one PNEAR line: team share, then each seat's own part (1P none, 2P all): " + string.Join(" | ", near));
        check(solo == 0, "a two-person request writes no solo NEAR line");
    }
}
