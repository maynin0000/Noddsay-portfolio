using System;
using System.Collections.Generic;
using System.IO;
using Noddsay.Motion;

/// <summary>Tracking state the game sees: a brief camera drop (owner check withholding 1-2 frames while bowing) must not flip Tracked to Lost,
/// because the game cancels both bow requests of a team the moment one player is Lost (11-13 live log: ~100 of 164 failed bows).</summary>
internal static class CameraTrackingChecks
{
    private static SeatPose Pose()
    {
        var p = new SeatPose { present = true };
        for (int i = 0; i < p.landmarks.Length; i++) p.landmarks[i] = new PoseLandmark { x = .5, y = .5, visibility = 1 };
        p.landmarks[MoveRules.L_SH].x = .6; p.landmarks[MoveRules.L_SH].y = .4;
        p.landmarks[MoveRules.R_SH].x = .4; p.landmarks[MoveRules.R_SH].y = .4;
        p.landmarks[MoveRules.L_HIP].x = .6; p.landmarks[MoveRules.L_HIP].y = .8;
        p.landmarks[MoveRules.R_HIP].x = .4; p.landmarks[MoveRules.R_HIP].y = .8;
        p.landmarks[MoveRules.NOSE].y = .2;
        p.landmarks[MoveRules.L_WR].x = .55; p.landmarks[MoveRules.L_WR].y = .7;
        p.landmarks[MoveRules.R_WR].x = .45; p.landmarks[MoveRules.R_WR].y = .7;
        p.world[MoveRules.L_SH] = new Joint3(.2, -.5, 0); p.world[MoveRules.R_SH] = new Joint3(-.2, -.5, 0);
        p.world[MoveRules.L_HIP] = new Joint3(.15, 0, 0); p.world[MoveRules.R_HIP] = new Joint3(-.15, 0, 0);
        return p;
    }

    public static void Run(Action<bool, string> check)
    {
        var model = RowingModel.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rowing-model.json")));
        double now = 0;
        var cam = new CameraMotionCore(model, () => now);
        var events = new List<(int slot, TrackingState state)>();
        cam.TrackingChanged += e => events.Add((e.playerSlot, e.state));
        var frame = 0;
        void Frames(int count, bool slot1Present)
        {
            for (var n = 0; n < count; n++)
            {
                now = frame++ * (1000.0 / 12); // field camera ~12 fps
                var seats = new SeatPose[4];
                for (var slot = 1; slot <= 4; slot++) seats[MotionBrain.TileOfSlot(slot)] = slot == 1 && !slot1Present ? new SeatPose() : Pose();
                cam.Process(now, seats, 1, 0);
            }
        }
        Frames(36, true);
        var tracked = cam.GetTracking(1) == TrackingState.Tracked;
        events.Clear();
        Frames(2, false); // two withheld frames (~0.17 s)
        var stillTracked = cam.GetTracking(1) == TrackingState.Tracked && !events.Exists(e => e.slot == 1);
        Frames(12, true);
        Frames(4, false); // 4 frames (~0.33 s)
        var stillTracked2 = cam.GetTracking(1) == TrackingState.Tracked && !events.Exists(e => e.slot == 1);
        Frames(12, true);
        Frames(9, false); // 9 frames (~0.75 s): really gone
        var lost = cam.GetTracking(1) == TrackingState.Lost && events.Exists(e => e.slot == 1 && e.state == TrackingState.Lost);
        events.Clear();
        Frames(1, true);
        var back = cam.GetTracking(1) == TrackingState.Tracked && events.Exists(e => e.slot == 1 && e.state == TrackingState.Tracked);
        check(tracked && stillTracked && stillTracked2, "tracking: a seat missing for under 0.5 s stays Tracked (no Lost flicker for the game to cancel bows on)");
        check(lost && back, "tracking: a seat missing for over 0.5 s goes Lost, and is Tracked again on the first frame it is seen");
    }
}
