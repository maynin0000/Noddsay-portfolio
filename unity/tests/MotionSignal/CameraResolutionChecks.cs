using System;
using Noddsay.Motion;

/// <summary>Webcam resolution memory (CameraResolutionMemory): a webcam that fell back opens at that step next time,
/// keeps that step however old it is (the weekly re-measure reopened the camera and stalled the game again, 2026-11-23),
/// and ignores broken or future values.</summary>
static class CameraResolutionChecks
{
    public static void Run(Action<bool, string> check)
    {
        var day = new DateTime(2026, 11, 17);
        var stored = CameraResolutionMemory.Format(1, day);
        check(stored == "1|2026-11-17" && CameraResolutionMemory.Parse(stored, day, 2) == 1 && CameraResolutionMemory.Parse(stored, day.AddDays(6), 2) == 1,
            "camera resolution: a fallback step is reused for a week");
        check(CameraResolutionMemory.Parse(stored, day.AddDays(7), 2) == 1 && CameraResolutionMemory.Parse(stored, day.AddDays(400), 2) == 1,
            "camera resolution: the fallback step is kept after a week (no re-measure that reopens the camera and stalls the game)");
        check(CameraResolutionMemory.Parse("", day, 2) == 0 && CameraResolutionMemory.Parse("x|y", day, 2) == 0 && CameraResolutionMemory.Parse("1", day, 2) == 0
              && CameraResolutionMemory.Parse("1|2026-12-01", day, 2) == 0,
            "camera resolution: empty, broken or future values start from the default resolution");
        check(CameraResolutionMemory.Parse(CameraResolutionMemory.Format(5, day), day, 2) == 2 && CameraResolutionMemory.Parse("-3|2026-11-17", day, 2) == 0,
            "camera resolution: a stored step is clamped to the fallback steps there are");
    }
}
