using System;
using System.IO;
using Noddsay.Motion;

/// <summary>
/// The rowing window still judges when the camera slows down: 2026-11-23 production games ran at 7-8 frames/s, the 1.2 s
/// window held only 8-9 frames, the old 10-frame minimum skipped every judgement and all four boats stopped rowing for
/// up to 50 s. A thin window that covers most of the 1.2 s is judged; a short burst right after a gap is not.
/// </summary>
internal static class RowingWindowChecks
{
    // Upright rower facing the camera, both hands circling in front of the chest (one stroke per second).
    private static (PoseLandmark[] lm, Joint3[] world) Pose(double ms)
    {
        var lm = new PoseLandmark[33];
        var world = new Joint3[33];
        for (var i = 0; i < 33; i++) { lm[i] = new PoseLandmark { x = 0.5, y = 0.5, visibility = 0.9 }; world[i] = new Joint3(0, 0, 0); }
        void Set(int k, double x, double y, double z) { lm[k] = new PoseLandmark { x = x, y = y, visibility = 0.9 }; world[k] = new Joint3((x - 0.5) * 0.9, (0.5 - y) * 0.9, z); }
        var a = 2 * Math.PI * ms / 1000;
        Set(11, 0.58, 0.40, 0); Set(12, 0.42, 0.40, 0);                       // shoulders
        Set(23, 0.56, 0.70, 0); Set(24, 0.44, 0.70, 0);                       // hips
        Set(25, 0.56, 0.85, 0); Set(26, 0.44, 0.85, 0);                       // knees
        var hy = 0.48 + 0.08 * Math.Sin(a); var hz = -0.25 + 0.12 * Math.Cos(a);
        Set(13, 0.60, 0.50, -0.1); Set(14, 0.40, 0.50, -0.1);                // elbows
        Set(15, 0.55, hy, hz); Set(16, 0.45, hy, hz);                         // wrists
        return (lm, world);
    }

    // Feeds one rower at `fps` for `seconds` (optionally starting after a gap) and reports whether the last step was judged.
    private static bool Judged(RowingModel model, double fps, double seconds, double startMs = 0)
    {
        var live = new RowingLive(model);
        var judged = false;
        for (var ms = startMs; ms <= startMs + seconds * 1000; ms += 1000 / fps)
        {
            var (lm, world) = Pose(ms);
            live.Step(ms, lm, world, false);
            judged = live.LastSdy >= 0;
        }
        return judged;
    }

    public static void Run(Action<bool, string> check)
    {
        var model = RowingModel.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rowing-model.json")));

        check(Judged(model, 20, 3), "rowing window: a normal camera (20 frames/s) is judged");
        check(Judged(model, 7, 3), "rowing window: a slow camera (7 frames/s, 8 frames in 1.2 s) is still judged");
        check(Judged(model, 5, 3), "rowing window: 5 frames/s (6 frames covering 1 s of the window) is still judged");
        check(!Judged(model, 4, 3), "rowing window: below the frame minimum (4 frames/s, 5 frames) is not judged");
        check(!Judged(model, 20, 0.4), "rowing window: a short burst (9 frames in 0.4 s) is not judged before the window fills");
        check(Judged(model, 20, 0.5), "rowing window: a normal camera is judged after half a second (11 frames) as before");

        var frames = new System.Collections.Generic.List<RowFrame>();
        for (var i = 0; i < RowingFeatures.MinFrames; i++) frames.Add(RowingFeatures.Frame(i * 60, Pose(i * 60).lm, Pose(i * 60).world));
        check(RowingFeatures.Window(frames) == null, "rowing window: the minimum frame count alone over 0.3 s is not enough");
        frames.Clear();
        for (var i = 0; i < RowingFeatures.MinFrames; i++) frames.Add(RowingFeatures.Frame(i * 170, Pose(i * 170).lm, Pose(i * 170).world));
        check(RowingFeatures.Window(frames) != null, "rowing window: the minimum frame count spread over most of the window is judged");
    }
}
