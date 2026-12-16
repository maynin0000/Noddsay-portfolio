using System;
using System.IO;
using Noddsay.Gameplay;
using Noddsay.Motion;

/// <summary>Real camera classifier -> router -> repeated crocodile requests, driven by pose frames, not fake gestures.</summary>
internal static class CameraCrocodileChecks
{
    private sealed class Rig : IDisposable
    {
        public readonly CameraMotionCore Camera;
        public readonly VisionInputCore Router;
        public readonly CrocodileChallenge Challenge = new CrocodileChallenge(3);
        private double now;
        private int frame;

        public Rig()
        {
            var model = RowingModel.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rowing-model.json")));
            Camera = new CameraMotionCore(model, () => now);
            Router = new VisionInputCore(() => (float)(now / 1000));
            Router.SetSource(Camera); Router.SetRound(RoundState.Start);
            Challenge.Hold(0); Challenge.Hold(1);
            Router.GestureReceived += e =>
            {
                int team = Challenge.Accept(e.requestId, e.motionCode, e.playerSlot);
                if (team < 0) return;
                if (Challenge.IsComplete(team))
                {
                    for (int seat = 0; seat < CrocodileChallenge.SeatsPerTeam; seat++) Router.Cancel(Challenge.ClearRequest(team, seat));
                    Challenge.Release(team);
                }
                else Issue(team);
            };
        }

        public void Issue(int team)
        {
            for (int seat = 0; seat < CrocodileChallenge.SeatsPerTeam; seat++)
            {
                if (!Challenge.NeedsRequest(team, seat)) continue;
                int id = Router.AllocateRequestId();
                if (Router.Request(new MotionRequest { requestId = id, playerSlot = CrocodileChallenge.SeatSlot(team, seat),
                    team = (Team)team, motionCodes = new[] { MotionCode.CrocClap }, windowMs = 4000 })) Challenge.SetRequest(team, seat, id);
            }
        }

        public void Frames(int count, bool open, int slot = 1, bool present = true)
        {
            for (int n = 0; n < count; n++)
            {
                now = frame++ * (1000.0 / 30);
                var seats = new[] { new SeatPose(), new SeatPose(), new SeatPose(), new SeatPose() };
                seats[MotionBrain.TileOfSlot(slot)] = Pose(open, present);
                Camera.Process(now, seats, 1, 0); Router.Tick();
            }
        }

        public void Dispose() => Router.Dispose();
    }

    private static SeatPose Pose(bool open, bool present)
    {
        var p = new SeatPose { present = present };
        for (int i = 0; i < p.landmarks.Length; i++) p.landmarks[i] = new PoseLandmark { x = .5, y = .5, visibility = 1 };
        p.landmarks[MoveRules.L_SH].x = .6; p.landmarks[MoveRules.L_SH].y = .4;
        p.landmarks[MoveRules.R_SH].x = .4; p.landmarks[MoveRules.R_SH].y = .4;
        p.landmarks[MoveRules.L_HIP].x = .6; p.landmarks[MoveRules.L_HIP].y = .8;
        p.landmarks[MoveRules.R_HIP].x = .4; p.landmarks[MoveRules.R_HIP].y = .8;
        p.landmarks[MoveRules.NOSE].y = .2;
        // 3D shoulders and hips (metres): the seat gate needs a distance scale to keep the rower as a player
        p.world[MoveRules.L_SH] = new Joint3(.2, -.5, 0); p.world[MoveRules.R_SH] = new Joint3(-.2, -.5, 0);
        p.world[MoveRules.L_HIP] = new Joint3(.15, 0, 0); p.world[MoveRules.R_HIP] = new Joint3(-.15, 0, 0);
        p.landmarks[MoveRules.L_WR].y = open ? .2 : .6;
        p.landmarks[MoveRules.R_WR].y = .6;
        return p;
    }

    public static void Run(Action<bool, string> check)
    {
        using (var rig = new Rig())
        {
            rig.Issue(0); rig.Issue(1);
            rig.Frames(31, true); rig.Frames(8, false);
            check(rig.Challenge.Claps(0) == 1 && rig.Challenge.IsHeld(0), "real camera: one open-close cycle counts once across immediate re-requests");
            rig.Frames(20, false);
            check(rig.Challenge.Claps(0) == 1, "real camera: held Croc detection and closed arms cannot complete the next request");
            rig.Frames(31, true); rig.Frames(8, false);
            check(rig.Challenge.Claps(0) == 2 && rig.Challenge.IsHeld(0), "real camera: a second physical cycle adds exactly one clap");
            rig.Frames(20, false); rig.Frames(31, true); rig.Frames(8, false);
            check(rig.Challenge.Claps(0) == 3 && rig.Challenge.State(0) == CrocodileTeamState.Escaped, "real camera: three distinct cycles release the team");
            check(rig.Challenge.Claps(1) == 0 && rig.Challenge.IsHeld(1), "real camera: team A's cycles never count for team B");
        }
        foreach (int slot in new[] { 2, 3, 4 })
            using (var rig = new Rig())
            {
                int team = (slot - 1) / CrocodileChallenge.SeatsPerTeam;
                rig.Issue(team); rig.Frames(31, true, slot); rig.Frames(12, false, slot);
                check(rig.Challenge.Claps(team) == 1 && rig.Challenge.Claps(1 - team) == 0, "real camera: seat " + slot + " contributes once to its own team");
            }
        using (var rig = new Rig())
        {
            rig.Frames(31, true); rig.Frames(4, false);
            rig.Issue(0); rig.Frames(8, false);
            check(rig.Challenge.Claps(0) == 0, "real camera: a cycle predating the request is not reused");
        }
        // 쉬지 않고 이어 치는 박수(벌림 0.5초 · 다묾 0.2초): 벌린 입 비율이 30% 아래로 안 내려가도 다문 입이 나오면 다음 박수를 센다(11-19 경기 2P 4초 동안 0번)
        using (var rig = new Rig())
        {
            rig.Issue(0); rig.Frames(31, true); rig.Frames(6, false);
            for (int n = 0; n < 2; n++) { rig.Frames(15, true); rig.Frames(6, false); }
            check(rig.Challenge.Claps(0) == 3 && rig.Challenge.State(0) == CrocodileTeamState.Escaped, "real camera: back-to-back claps without a pause each count");
        }
        {
            var judge = new MoveJudge();
            double t = 0;
            void Run(int count, bool open) { for (int n = 0; n < count; n++) { judge.Step(t, Pose(open, true).landmarks, 1); t += 1000.0 / 30; } }
            Run(31, true); Run(6, false);
            for (int n = 0; n < 4; n++) { Run(15, true); Run(6, false); }
            check(judge.CrocSequence == 5, "real camera: five back-to-back open-close cycles count five claps, the re-opening frame never counts the last close again");
            Run(30, false);
            check(judge.CrocSequence == 5, "real camera: holding the mouth shut adds no clap");
        }
        using (var rig = new Rig())
        {
            rig.Issue(0); rig.Frames(31, true); rig.Frames(4, false);
            rig.Frames(1, false, present: false); rig.Frames(8, false);
            check(rig.Challenge.Claps(0) == 1, "real camera: tracking recovery cannot reuse a previous detected cycle");
        }
    }
}
