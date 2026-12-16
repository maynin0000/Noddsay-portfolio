using System;
using System.Collections.Generic;
using System.IO;
using Noddsay.Motion;

/// <summary>Real camera classifier -> router: the standing team Eagle (item use, S15P31A206-250), driven by pose frames.</summary>
internal static class CameraEagleChecks
{
    private sealed class Rig : IDisposable
    {
        public readonly CameraMotionCore Camera;
        public readonly VisionInputCore Router;
        public readonly List<(Team team, MotionCode code)> Fired = new List<(Team, MotionCode)>();
        private double now;
        private int frame;

        public Rig()
        {
            var model = RowingModel.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rowing-model.json")));
            Camera = new CameraMotionCore(model, () => now);
            Router = new VisionInputCore(() => (float)(now / 1000));
            Router.SetSource(Camera); Router.SetRound(RoundState.Start);
            Router.TeamMotionReceived += (team, code) => Fired.Add((team, code));
        }

        public int Count(Team team) { int n = 0; foreach (var f in Fired) if (f.team == team) n++; return n; }

        /// <summary>Frames at 30 per second; eagle[slot - 1] = that rower holds the eagle pose (all four rowers present).</summary>
        public void Frames(int count, params bool[] eagle)
        {
            for (int n = 0; n < count; n++)
            {
                now = frame++ * (1000.0 / 30);
                var seats = new SeatPose[4];
                for (int slot = 1; slot <= 4; slot++) seats[MotionBrain.TileOfSlot(slot)] = Pose(slot - 1 < eagle.Length && eagle[slot - 1]);
                Camera.Process(now, seats, 1, 0); Router.Tick();
            }
        }

        public int Ask(int slot, MotionCode code)
        {
            int id = Router.AllocateRequestId();
            Router.Request(new MotionRequest { requestId = id, playerSlot = slot, team = (Team)((slot - 1) / 2), motionCodes = new[] { code }, windowMs = 4000 });
            return id;
        }

        public void Dispose() => Router.Dispose();
    }

    /// <summary>Standing rower; the eagle pose spreads both wrists wide just below the shoulder line (MoveRules.EagleSpread / EagleLow).</summary>
    private static SeatPose Pose(bool eagle)
    {
        var p = new SeatPose { present = true };
        for (int i = 0; i < p.landmarks.Length; i++) p.landmarks[i] = new PoseLandmark { x = .5, y = .5, visibility = 1 };
        p.landmarks[MoveRules.L_SH].x = .6; p.landmarks[MoveRules.L_SH].y = .4;
        p.landmarks[MoveRules.R_SH].x = .4; p.landmarks[MoveRules.R_SH].y = .4;
        p.landmarks[MoveRules.L_HIP].x = .6; p.landmarks[MoveRules.L_HIP].y = .8;
        p.landmarks[MoveRules.R_HIP].x = .4; p.landmarks[MoveRules.R_HIP].y = .8;
        p.landmarks[MoveRules.NOSE].y = .2;
        // 3D shoulders and hips (metres) so the seat gate can measure the rower's distance and keep them as a player
        p.world[MoveRules.L_SH] = new Joint3(.2, -.5, 0); p.world[MoveRules.R_SH] = new Joint3(-.2, -.5, 0);
        p.world[MoveRules.L_HIP] = new Joint3(.15, 0, 0); p.world[MoveRules.R_HIP] = new Joint3(-.15, 0, 0);
        if (eagle)
        {
            p.landmarks[MoveRules.L_WR].x = .75; p.landmarks[MoveRules.L_WR].y = .45;
            p.landmarks[MoveRules.R_WR].x = .25; p.landmarks[MoveRules.R_WR].y = .45;
        }
        else
        {
            p.landmarks[MoveRules.L_WR].x = .55; p.landmarks[MoveRules.L_WR].y = .7;
            p.landmarks[MoveRules.R_WR].x = .45; p.landmarks[MoveRules.R_WR].y = .7;
        }
        return p;
    }

    public static void Run(Action<bool, string> check)
    {
        using (var rig = new Rig())
        {
            rig.Frames(30);
            rig.Frames(30, true, false);
            check(rig.Fired.Count == 0, "team eagle: one rower's eagle alone fires nothing");
            rig.Frames(30, true, true);
            check(rig.Count(Team.A) == 1 && rig.Count(Team.B) == 0 && rig.Fired[0].code == MotionCode.Eagle,
                "team eagle: both rowers' eagle fires once for their own team without any request");
            check(rig.Camera.PendingRequests == 0 && rig.Router.PendingRequests == 0, "team eagle: nothing is requested, so rowing is never paused");
            rig.Frames(90, true, true);
            check(rig.Count(Team.A) == 1, "team eagle: a held pose fires only once");
            rig.Frames(8, false, false); rig.Frames(30, true, true);
            check(rig.Count(Team.A) == 1, "team eagle: a flicker shorter than the re-arm time is not a new pose");
            rig.Frames(45, true, false); rig.Frames(30, true, true);
            check(rig.Count(Team.A) == 2, "team eagle: one rower re-posing after a real release while the partner holds fires again");
            rig.Frames(45, false, false, true, true);
            check(rig.Count(Team.B) == 1 && rig.Count(Team.A) == 2, "team eagle: team B fires on its own seats only");
        }
        using (var rig = new Rig())
        {
            rig.Frames(30);
            int bow = rig.Ask(1, MotionCode.Bow);
            rig.Frames(30, true, true);
            check(rig.Fired.Count == 0, "team eagle: a rower with a pending request does not count");
            rig.Router.Cancel(bow);
            rig.Frames(15, true, true);
            check(rig.Fired.Count == 0, "team eagle: a pose held through a request does not fire right after it");
            rig.Frames(45, false, false); rig.Frames(30, true, true);
            check(rig.Count(Team.A) == 1, "team eagle: a fresh pose after the request fires");
        }
        using (var rig = new Rig())
        {
            rig.Frames(30);
            rig.Frames(30, true, true);
            rig.Router.SetRound(RoundState.End);
            rig.Frames(45, false, false); rig.Frames(30, true, true);
            check(rig.Count(Team.A) == 1, "team eagle: nothing fires outside the Start round");
        }
    }
}
