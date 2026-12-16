using System;
using System.Collections.Generic;
using System.IO;
using Noddsay.Motion;

/// <summary>
/// Dodge requests (Christmas snowman throws) through the real camera classifier: the lean is measured from each rower's own
/// recent posture, because the camera's perspective makes edge seats look tilted while standing straight
/// (production median: 1P +0.12, 4P -0.10).
/// </summary>
internal static class CameraDodgeChecks
{
    private sealed class Rig : IDisposable
    {
        public readonly CameraMotionCore Camera;
        public readonly VisionInputCore Router;
        public readonly List<GestureEvent> Got = new List<GestureEvent>();
        private double now;
        private int frame;

        public Rig()
        {
            var model = RowingModel.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rowing-model.json")));
            Camera = new CameraMotionCore(model, () => now);
            Router = new VisionInputCore(() => (float)(now / 1000));
            Router.SetSource(Camera); Router.SetRound(RoundState.Start);
            Router.GestureReceived += e => Got.Add(e);
        }

        public void Ask(MotionCode code, int slot = 1) =>
            Router.Request(new MotionRequest { requestId = Router.AllocateRequestId(), playerSlot = slot, team = (Team)((slot - 1) / 2), motionCodes = new[] { code }, windowMs = 3000 });

        // lean = (shoulder centre - hip centre) / torso, + = the rower's own left (raw camera image)
        public void Frames(double seconds, double lean, int slot = 1, double head = 0, double tilt = 0)
        {
            for (int n = 0; n < seconds * 30; n++)
            {
                now = frame++ * (1000.0 / 30);
                var seats = new[] { new SeatPose(), new SeatPose(), new SeatPose(), new SeatPose() };
                seats[MotionBrain.TileOfSlot(slot)] = Pose(lean, head, tilt);
                Camera.Process(now, seats, 1, 0); Router.Tick();
            }
        }

        public void Dispose() => Router.Dispose();
    }

    // head = how much further the nose is out to the side than the shoulders, in torso lengths (a head-first dodge)
    // tilt = head tilt in degrees (the line through the eyes), + = towards the rower's own left
    private static SeatPose Pose(double lean, double head = 0, double tilt = 0)
    {
        var p = new SeatPose { present = true };
        for (int i = 0; i < p.landmarks.Length; i++) p.landmarks[i] = new PoseLandmark { x = .5, y = .6, visibility = 1 };
        double sx = .5 + .4 * lean; // torso .4 tall (shoulders .4, hips .8), so this shoulder shift is that lean
        p.landmarks[MoveRules.L_SH] = new PoseLandmark { x = sx + .1, y = .4, visibility = 1 };
        p.landmarks[MoveRules.R_SH] = new PoseLandmark { x = sx - .1, y = .4, visibility = 1 };
        p.landmarks[MoveRules.L_HIP] = new PoseLandmark { x = .56, y = .8, visibility = 1 };
        p.landmarks[MoveRules.R_HIP] = new PoseLandmark { x = .44, y = .8, visibility = 1 };
        p.landmarks[MoveRules.NOSE] = new PoseLandmark { x = sx + .4 * head, y = .22, visibility = 1 };
        double ex = .03 * Math.Cos(tilt * Math.PI / 180), ey = .03 * Math.Sin(tilt * Math.PI / 180), nx = sx + .4 * head;
        p.landmarks[MoveRules.L_EYE] = new PoseLandmark { x = nx + ex, y = .2 + ey, visibility = 1 };
        p.landmarks[MoveRules.R_EYE] = new PoseLandmark { x = nx - ex, y = .2 - ey, visibility = 1 };
        p.landmarks[MoveRules.L_WR] = new PoseLandmark { x = sx + .12, y = .75, visibility = 1 };
        p.landmarks[MoveRules.R_WR] = new PoseLandmark { x = sx - .12, y = .75, visibility = 1 };
        // 3D shoulders and hips (metres): the seat gate needs a distance scale to keep the rower as a player
        p.world[MoveRules.L_SH] = new Joint3(.2, -.5, 0); p.world[MoveRules.R_SH] = new Joint3(-.2, -.5, 0);
        p.world[MoveRules.L_HIP] = new Joint3(.15, 0, 0); p.world[MoveRules.R_HIP] = new Joint3(-.15, 0, 0);
        return p;
    }

    public static void Run(Action<bool, string> check)
    {
        // 1P stands tilted +0.15 by perspective; a lean of 0.27 to the right (only -0.12 on screen) answers a right dodge
        using (var rig = new Rig())
        {
            rig.Frames(4, .15);
            rig.Ask(MotionCode.DodgeRight);
            rig.Frames(.3, .15);
            check(rig.Got.Count == 0, "dodge: standing in the usual posture does not answer");
            rig.Frames(.8, -.12);
            check(rig.Got.Count == 1 && rig.Got[0].motionCode == MotionCode.DodgeRight && rig.Got[0].playerSlot == 1,
                "dodge: a tilted edge seat leaning right from its own posture answers a right dodge");
        }
        // standing tilted +0.32 by perspective is not a left dodge (the old absolute 0.3 counted it at once)
        using (var rig = new Rig())
        {
            rig.Frames(4, .32);
            rig.Ask(MotionCode.DodgeLeft);
            rig.Frames(2, .32);
            check(rig.Got.Count == 0, "dodge: a seat that only looks tilted is not dodging");
            rig.Frames(.8, .62);
            check(rig.Got.Count == 1 && rig.Got[0].motionCode == MotionCode.DodgeLeft, "dodge: leaning further left from there answers");
        }
        // the wrong way never answers, and the other seat of the team is judged on its own (both must dodge: two requests)
        using (var rig = new Rig())
        {
            rig.Frames(4, 0, 2);
            rig.Ask(MotionCode.DodgeLeft, 2);
            rig.Frames(1, -.35, 2);
            check(rig.Got.Count == 0, "dodge: leaning the other way does not answer");
            rig.Frames(1, .35, 2);
            check(rig.Got.Count == 1 && rig.Got[0].playerSlot == 2 && rig.Got[0].motionCode == MotionCode.DodgeLeft, "dodge: seat 2 answers its own request");
        }
        // a head-first dodge (bending at the waist, 11-22 Christmas test: shoulders 0.15 but the head 0.5 aside) answers a request,
        // yet never counts as a dodge outside requests, so rowing is not paused by it
        using (var rig = new Rig())
        {
            rig.Frames(4, 0);
            rig.Ask(MotionCode.DodgeRight);
            rig.Frames(.8, -.1, head: -.5);
            check(rig.Got.Count == 1 && rig.Got[0].motionCode == MotionCode.DodgeRight, "dodge: a head-first lean answers a dodge request");
        }
        {
            var judge = new MoveJudge();
            double t = 0;
            for (int n = 0; n < 150; n++, t += 1000.0 / 30) judge.Step(t, Pose(0).landmarks, 1);
            for (int n = 0; n < 24; n++, t += 1000.0 / 30) judge.Step(t, Pose(.1, .5).landmarks, 1);
            check(judge.DodgeLeftWide && !judge.On[(int)MoveKind.DodgeLeft] && !judge.Any, "dodge: the head-first lean is request-only and does not stop rowing");
            for (int n = 0; n < 24; n++, t += 1000.0 / 30) judge.Step(t, Pose(.1, .2).landmarks, 1);
            check(!judge.DodgeLeftWide, "dodge: a small head tilt is not a dodge");
        }
        // only the neck bent, the body upright (11-22 second test: 30-40 degrees, shoulders and nose hardly moved): answers a request
        using (var rig = new Rig())
        {
            rig.Frames(4, 0);
            rig.Ask(MotionCode.DodgeRight);
            rig.Frames(.5, 0, tilt: -10);
            check(rig.Got.Count == 0, "dodge: a 10 degree head tilt does not answer");
            rig.Frames(.6, 0, tilt: -32);
            check(rig.Got.Count == 1 && rig.Got[0].motionCode == MotionCode.DodgeRight, "dodge: bending only the neck 32 degrees to the right answers a right dodge");
        }
        {
            var judge = new MoveJudge();
            double t = 0;
            for (int n = 0; n < 150; n++, t += 1000.0 / 30) judge.Step(t, Pose(0, 0, 4).landmarks, 1);
            for (int n = 0; n < 24; n++, t += 1000.0 / 30) judge.Step(t, Pose(0, 0, 34).landmarks, 1);
            check(judge.DodgeLeftWide && !judge.DodgeRightWide && !judge.On[(int)MoveKind.DodgeLeft], "dodge: the head tilt is measured from the usual tilt and stays request-only");
        }
    }
}
