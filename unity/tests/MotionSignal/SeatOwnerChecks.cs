using System;
using Noddsay.Motion;

/// <summary>Seat owner lock (S15P31A206-268): follow the registered player, never hand the seat to someone standing behind, swap only by an explicit O.</summary>
internal static class SeatOwnerChecks
{
    private const double Frame = 83; // ~12 fps, like the field camera

    private static float[] Solid(byte r, byte g, byte b)
    {
        var px = new byte[64 * 4];
        for (var k = 0; k < 64; k++) { px[4 * k] = r; px[4 * k + 1] = g; px[4 * k + 2] = b; px[4 * k + 3] = 255; }
        return SeatOwner.Histogram(px, 64);
    }

    private static readonly float[] Maroon = Solid(0x70, 0x20, 0x30), Blue = Solid(0x30, 0x50, 0xB0), White = Solid(0xF0, 0xF0, 0xEE), Green = Solid(0x30, 0xA0, 0x40);

    private static SeatOwner.Obs Body(double x, float[] color, double scale = 0.30, double torso = 0.30, double upright = 0.95, double y = 0.70, double shoulder = 0.15, double top = double.NaN, double head = 0.09) =>
        new SeatOwner.Obs { X = x, HipX = x, HipY = y, Scale = scale, Torso = torso, Shoulder = shoulder, Upright = upright, Color = color, Top = top, Head = head };

    public static void Run(Action<bool, string> check)
    {
        check(SeatOwner.ColorShare(Maroon, Solid(0x72, 0x22, 0x30)) > 0.95 && SeatOwner.ColorShare(Maroon, Blue) < 0.05 && SeatOwner.ColorShare(Maroon, White) < 0.05,
            "owner colour: the same shirt overlaps, a different shirt does not");

        var o = new SeatOwner();
        double t = 0;
        var unowned = true;
        for (var k = 0; k < 10; k++, t += Frame) unowned &= o.Check(0, Body(0.60, Maroon), t, out _) == SeatOwner.Decision.Accept;
        check(unowned && o.StateOf(0) == SeatOwner.State.None, "owner: without a registration every person passes (old behaviour)");

        var reg = o.Register(0, t, "O");
        check(reg != null && reg.StartsWith("REG,O") && o.StateOf(0) == SeatOwner.State.Tracking && o.Guarding(0), "owner: the O check registers the person seen in the last 0.6 s");

        // steady rowing with small jitter, then a deep bow toward the camera (torso shrinks, colour can't be read) and back up
        var ok = true;
        for (var k = 0; k < 24; k++, t += Frame) ok &= o.Check(0, Body(0.60 + 0.004 * Math.Sin(k), Maroon, 0.30 * (1 + 0.04 * Math.Sin(3 * k))), t, out _) == SeatOwner.Decision.Accept;
        double[] torso = { 0.27, 0.23, 0.19, 0.16, 0.13, 0.12, 0.12, 0.14, 0.18, 0.22, 0.26, 0.29 };
        foreach (var tl in torso) { ok &= o.Check(0, Body(0.60, tl < 0.18 ? null : Maroon, 0.30, tl, tl / 0.30), t, out _) == SeatOwner.Decision.Accept; t += Frame; }
        // hands in front of the torso (half the box skin) and hips jittering at the bottom edge of the picture: still the owner
        var skinHalf = new float[SeatOwner.ColorBins];
        var skin = Solid(0xE0, 0xB0, 0x90);
        for (var k = 0; k < skinHalf.Length; k++) skinHalf[k] = 0.5f * (Maroon[k] + skin[k]);
        for (var k = 0; k < 12; k++, t += Frame) ok &= o.Check(0, Body(0.60, k % 2 == 0 ? skinHalf : Maroon, y: k % 2 == 0 ? 0.86 : 0.99), t, out _) == SeatOwner.Decision.Accept;
        // a fast bow toward the camera: hair covers the chest (colour changes) while the torso length drops — the head is below the shoulders, so colour is not used
        var hair = Solid(0x20, 0x18, 0x18);
        var bowTop = Body(0.60, Maroon);
        ok &= o.Check(0, bowTop, t, out _) == SeatOwner.Decision.Accept; t += Frame;
        var bowDown = Body(0.61, hair, 0.29, 0.19, 0.6);
        bowDown.HeadDown = true;
        for (var k = 0; k < 4; k++, t += Frame) ok &= o.Check(0, bowDown, t, out _) == SeatOwner.Decision.Accept;
        ok &= o.Check(0, bowTop, t, out _) == SeatOwner.Decision.Accept; t += Frame;
        check(ok && o.StateOf(0) == SeatOwner.State.Tracking, "owner: rowing, deep bows (hair over the chest), hands over the torso and hips jittering at the frame edge stay with the owner (no hold)");

        // a deep bow with the head down and an odd torso colour (hair, shadow) passes without a hold: colour is not read with the head down
        var noHold = true;
        foreach (var tl in new[] { 0.19, 0.15, 0.12, 0.12, 0.15, 0.19 }) { var bw = Body(0.60, Blue, 0.30, tl, tl / 0.30); bw.HeadDown = true; noHold &= o.Check(0, bw, t, out _) == SeatOwner.Decision.Accept; t += Frame; }
        for (var k = 0; k < 3; k++, t += Frame) noHold &= o.Check(0, Body(0.60, Maroon), t, out _) == SeatOwner.Decision.Accept;
        check(noHold && o.StateOf(0) == SeatOwner.State.Tracking, "owner: an odd torso colour during a head-down bow never holds the seat");

        // mid-bow the landmarks jump to the upright person right behind (blue shirt, head up): rejected at once, never judged; apply=false does not change state
        foreach (var tl in new[] { 0.25, 0.21, 0.17, 0.14, 0.12, 0.12 }) { var bw = Body(0.60, null, 0.30, tl, tl / 0.30); bw.HeadDown = tl < 0.18; o.Check(0, bw, t, out _); t += Frame; }
        var peek = o.Check(0, Body(0.61, Blue, 0.27, 0.28, 0.95, 0.68), t, out _, apply: false);
        var stillTracking = o.StateOf(0) == SeatOwner.State.Tracking;
        var first = o.Check(0, Body(0.61, Blue, 0.27, 0.28, 0.95, 0.68), t, out _); // 1st alarmed frame: withheld from the judge
        t += Frame;
        var second = o.Check(0, Body(0.61, Blue, 0.27, 0.28, 0.95, 0.68), t, out var rej); // 2nd in a row: rejected
        t += Frame;
        var again = o.Check(0, Body(0.61, Blue, 0.27, 0.28, 0.95, 0.68), t, out _);
        t += Frame;
        check(peek == SeatOwner.Decision.Hold && stillTracking && first == SeatOwner.Decision.Hold && second == SeatOwner.Decision.Reject && rej != null && rej.StartsWith("REJECT,color") && again == SeatOwner.Decision.Reject && o.StateOf(0) == SeatOwner.State.Searching,
            $"owner: the upright person behind (another shirt) is withheld on the first frame and rejected on the second, then stays out; a peek (apply=false) leaves the state alone ({rej})");
        var bowed = Body(0.60, null, 0.30, 0.12, 0.40);
        bowed.HeadDown = true;
        var found = o.Check(0, bowed, t, out var fn);
        t += Frame;
        check(found == SeatOwner.Decision.Accept && fn != null && fn.StartsWith("FOUND"), "owner: the bowed owner (head down, colour not read) is taken back by place");
        for (var k = 0; k < 4; k++, t += Frame) o.Check(0, Body(0.60, Maroon), t, out _);

        // the owner reference is frozen while bowed: a bowed frame far to the side does not move the owner position
        var ownerX = 0.60;
        var side = Body(0.66, null, 0.30, 0.12, 0.40); side.HeadDown = true;
        o.Check(0, side, t, out _); t += Frame;
        var backHome = o.Check(0, Body(0.60, Maroon), t, out _); t += Frame;
        check(backHome == SeatOwner.Decision.Accept, $"owner: the reference position is not updated by bowed frames (owner still at {ownerX})");

        // swap: the owner leaves. 3 s later the seat opens; a stranger is withheld from the judge while a request is open and never adopted then;
        // with no request open, someone standing in the owner's spot for 1 s becomes the owner. A person further back is never adopted.
        for (var k = 0; k < 40; k++, t += Frame) o.Missing(0, t);
        var open3s = o.StateOf(0) == SeatOwner.State.Open;
        o.HasRequest[0] = true;
        var withheld = true;
        string adopt = null;
        for (var k = 0; k < 16; k++, t += Frame) { withheld &= o.Check(0, Body(0.62, Green, 0.31), t, out var n) == SeatOwner.Decision.Reject; if (n != null && n.StartsWith("ADOPT")) adopt = n; }
        var noAdoptDuringRequest = adopt == null && o.StateOf(0) == SeatOwner.State.Open;
        o.HasRequest[0] = false;
        for (var k = 0; k < 16 && adopt == null; k++, t += Frame) { o.Check(0, Body(0.62, Green, 0.31), t, out var n); if (n != null && n.StartsWith("ADOPT")) adopt = n; }
        check(open3s && withheld && noAdoptDuringRequest && adopt != null && adopt.StartsWith("ADOPT,stand") && o.StateOf(0) == SeatOwner.State.Tracking,
            $"owner: 3 s absent opens the seat; a stranger is withheld and not adopted while a request is open; standing 1 s in the spot with no request adopts ({adopt})");

        // the original player comes back within 10 s (the substitute left): the original owner is restored
        for (var k = 0; k < 3; k++, t += Frame) o.Missing(0, t);
        var restore = o.Check(0, Body(0.60, Maroon), t, out var bn);
        t += Frame;
        check(restore == SeatOwner.Decision.Accept && bn != null && bn.StartsWith("BACK,prev"), "owner: the original owner returning within 10 s gets the seat back");

        // box rule (11-12 test, 1P): the owner's standing face top and hip height are the box. A face above the box top AND hips above the
        // standing hips is a taller person farther back (the one right behind): rejected on that very frame, before the colour alarm could run.
        var o3 = new SeatOwner();
        double t3 = 0;
        for (var k = 0; k < 8; k++, t3 += Frame) o3.Check(2, Body(0.60, Maroon, top: 0.23), t3, out _);
        o3.Register(2, t3, "O");
        var boxOk = true;
        for (var k = 0; k < 6; k++, t3 += Frame) boxOk &= o3.Check(2, Body(0.60, Maroon, y: 0.70 + 0.03 * Math.Sin(k), top: 0.23 - 0.01 * (k % 2)), t3, out _) == SeatOwner.Decision.Accept; // rowing: hips jitter
        var tiptoe = o3.Check(2, Body(0.60, Maroon, y: 0.68, top: 0.18), t3, out _); t3 += Frame; // face 0.05 up, hips 0.02 up: still the owner
        var bow = Body(0.60, null, 0.30, 0.16, 0.5, top: 0.45, head: -0.05); bow.HeadDown = true;
        boxOk &= o3.Check(2, bow, t3, out _) == SeatOwner.Decision.Accept; t3 += Frame;
        var tall = Body(0.61, Blue, 0.32, 0.27, 0.95, 0.60, top: 0.09);
        var jump = o3.Check(2, tall, t3, out var jn); t3 += Frame;
        check(boxOk && tiptoe == SeatOwner.Decision.Accept && jump == SeatOwner.Decision.Reject && jn != null && jn.StartsWith("REJECT,box") && o3.StateOf(2) == SeatOwner.State.Searching,
            $"owner: a face above the standing face with hips above the standing hips is rejected on the first frame; a small rise is not ({jn})");
        // while searching: the taller person keeps coming (other shirt) → never found; a mixed skeleton (their face, a torso colour only half the owner's,
        // hips up) → not found; the owner straightening up (own shirt, own height) → found
        var stillOut = true;
        for (var k = 0; k < 6; k++, t3 += Frame) stillOut &= o3.Check(2, tall, t3, out _) == SeatOwner.Decision.Reject;
        var mixedColor = new float[SeatOwner.ColorBins];
        for (var k = 0; k < mixedColor.Length; k++) mixedColor[k] = 0.47f * Maroon[k] + 0.53f * hair[k];
        var mixedOut = o3.Check(2, Body(0.61, mixedColor, 0.31, 0.26, 0.95, 0.52, top: 0.09), t3, out _); t3 += Frame;
        var rise = o3.Check(2, Body(0.60, Maroon, top: 0.23), t3, out var rn); t3 += Frame;
        check(stillOut && mixedOut == SeatOwner.Decision.Reject && rise == SeatOwner.Decision.Accept && rn != null && rn.StartsWith("FOUND"),
            $"owner: while searching, the taller person and a mixed skeleton (their face, a half-owner colour, hips up) are never found; the owner standing back up is ({rn})");
        // the owner steps toward the camera (face higher, hips lower): accepted at once — only "face up AND hips up" is someone else.
        // The box stays where it was, so a taller person behind the now-closer owner is still caught (hips up against the standing hips)
        for (var k = 0; k < 4; k++, t3 += Frame) o3.Check(2, Body(0.60, Maroon, top: 0.23), t3, out _);
        var closer = Body(0.60, Maroon, 0.34, 0.33, 0.95, 0.78, top: 0.12, head: 0.11);
        var closerOk = true;
        for (var k = 0; k < 6; k++, t3 += Frame) closerOk &= o3.Check(2, closer, t3, out _) == SeatOwner.Decision.Accept;
        var tallBehind = Body(0.61, Blue, 0.34, 0.30, 0.95, 0.56, top: 0.02, head: 0.11);
        var caught = o3.Check(2, tallBehind, t3, out var tb); t3 += Frame;
        var backCloser = o3.Check(2, closer, t3, out var bc); t3 += Frame;
        check(closerOk && caught == SeatOwner.Decision.Reject && tb != null && tb.StartsWith("REJECT,box") && backCloser == SeatOwner.Decision.Accept && bc != null && bc.StartsWith("FOUND"),
            $"owner: stepping toward the camera is fine; a taller person behind is still caught, and the closer owner is found again at once ({tb})");
        // the owner walks away a few steps (face and hips rise together, a little per frame): the box follows, nothing is rejected
        var walkOk = true;
        for (var k = 1; k <= 20; k++, t3 += Frame) walkOk &= o3.Check(2, Body(0.60, Maroon, 0.30 - 0.004 * k, 0.30 - 0.004 * k, 0.95, 0.70 - 0.01 * k, top: 0.23 - 0.008 * k, head: 0.09 - 0.001 * k), t3, out _) == SeatOwner.Decision.Accept;
        for (var k = 20; k >= 1; k--, t3 += Frame) walkOk &= o3.Check(2, Body(0.60, Maroon, 0.30 - 0.004 * k, 0.30 - 0.004 * k, 0.95, 0.70 - 0.01 * k, top: 0.23 - 0.008 * k, head: 0.09 - 0.001 * k), t3, out _) == SeatOwner.Decision.Accept;
        check(walkOk && o3.StateOf(2) == SeatOwner.State.Tracking, "owner: walking away and back (face and hips rising together, gradually) never trips the box");
        for (var k = 0; k < 40; k++, t3 += Frame) o3.Check(2, Body(0.60, Maroon, top: 0.23), t3, out _); // standing again long enough for the distance reference (40-frame median) to settle
        // escape hatch: while searching, a person above the box whose shirt is unmistakably the owner's (share ≥ 0.5) is withheld for 2 s and then taken,
        // with the box re-anchored there. A mixed skeleton (the person behind, with the bowed owner's shirt showing in the torso box) never lasts that long
        o3.Check(2, tallBehind, t3, out _); t3 += Frame;
        var highOwner = Body(0.60, Maroon, 0.32, 0.30, 0.95, 0.60, top: 0.10, head: 0.10);
        var hatchFrames = 0; string hn = null;
        for (var k = 0; k < 40; k++, t3 += Frame) { if (o3.Check(2, highOwner, t3, out var n) == SeatOwner.Decision.Accept) { hn = n; break; } hatchFrames++; }
        t3 += Frame;
        var settled = true;
        for (var k = 0; k < 4; k++, t3 += Frame) settled &= o3.Check(2, highOwner, t3, out _) == SeatOwner.Decision.Accept;
        check(hatchFrames >= 22 && hatchFrames <= 26 && hn != null && hn.StartsWith("FOUND") && settled && o3.StateOf(2) == SeatOwner.State.Tracking,
            $"owner: an unmistakable shirt colour above the box is withheld 2 s while searching, then taken and the box moves there ({hatchFrames} frames; {hn})");
        // the seat opens (owner gone 3 s): a taller person behind standing in the spot is never auto-adopted (O only); a skeleton whose hips are below
        // the picture (the landmarker drifted into nothing) counts as nobody; a person of the owner's height is adopted
        for (var k = 0; k < 40; k++, t3 += Frame) o3.Missing(2, t3);
        var opened = o3.StateOf(2) == SeatOwner.State.Open;
        string tallAdopt = null, miss = null, ghostAdopt = null;
        var tall2 = Body(0.61, Blue, 0.33, 0.30, 0.95, 0.50, top: -0.05, head: 0.11);
        for (var k = 0; k < 20; k++, t3 += Frame) { o3.Check(2, tall2, t3, out var n); if (n != null && n.StartsWith("ADOPT")) tallAdopt = n; if (n != null && n.StartsWith("OPENMISS")) miss = n; }
        for (var k = 0; k < 20; k++, t3 += Frame) { o3.Check(2, Body(0.61, Green, 0.33, 0.30, 0.95, 2.1, top: 0.8, head: 0.4), t3, out var n); if (n != null && n.StartsWith("ADOPT")) ghostAdopt = n; }
        var noTall = tallAdopt == null && ghostAdopt == null && o3.StateOf(2) == SeatOwner.State.Open;
        string sameHeight = null;
        for (var k = 0; k < 20 && sameHeight == null; k++, t3 += Frame) { o3.Check(2, Body(0.61, Green, 0.33, 0.30, 0.95, 0.62, top: 0.11, head: 0.10), t3, out var n); if (n != null && n.StartsWith("ADOPT")) sameHeight = n; }
        check(opened && noTall && miss != null && miss.StartsWith("OPENMISS,box") && sameHeight != null && sameHeight.StartsWith("ADOPT,stand"),
            $"owner: while the seat is open a taller person behind or an off-picture skeleton is never auto-adopted, one of the owner's height is ({miss}; {sameHeight})");
        // a skeleton drifting out of the picture while tracking counts as nobody: the seat searches, the owner's reference position is not dragged along
        for (var k = 0; k < 4; k++, t3 += Frame) o3.Check(2, Body(0.61, Green, 0.33, 0.30, 0.95, 0.62, top: 0.11, head: 0.10), t3, out _);
        var ghostOut = true;
        for (var k = 0; k < 6; k++, t3 += Frame) ghostOut &= o3.Check(2, Body(1.3, Green, 0.33, 0.30, 0.95, 2.3, top: 2.0, head: 0.1), t3, out _) == SeatOwner.Decision.Reject;
        var ghostSearch = o3.StateOf(2) == SeatOwner.State.Searching;
        var ownerBack = o3.Check(2, Body(0.61, Green, 0.33, 0.30, 0.95, 0.62, top: 0.11, head: 0.10), t3, out var gb); t3 += Frame;
        check(ghostOut && ghostSearch && ownerBack == SeatOwner.Decision.Accept && gb != null && gb.StartsWith("FOUND"),
            $"owner: an off-picture skeleton is treated as nobody and the owner is found again where they were ({gb})");

        // an inflated torso reference (registered on a stretched skeleton) heals: the owner standing with a normal torso is 'unstable' at first
        // and stable again within ~2 s, instead of staying 'bowed' for the whole race (11-12 1P)
        var o4 = new SeatOwner();
        double t4 = 0;
        for (var k = 0; k < 8; k++, t4 += Frame) o4.Check(3, Body(0.30, Maroon, torso: 0.45), t4, out _);
        o4.Register(3, t4, "O");
        var normal = Body(0.30, Maroon, torso: 0.30);
        var unstableAtFirst = !o4.IsStable(3, normal);
        var healFrames = -1;
        for (var k = 0; k < 60; k++, t4 += Frame) { o4.Check(3, normal, t4, out _); if (o4.IsStable(3, normal)) { healFrames = k; break; } }
        check(unstableAtFirst && healFrames > 10 && healFrames < 50 && o4.StateOf(3) == SeatOwner.State.Tracking, $"owner: an inflated torso reference heals within a few seconds of normal standing ({healFrames} frames)");

        // an O by a stranger while the owner is tracked is ignored (no new owner); the owner's own O only refreshes
        var o2 = new SeatOwner();
        double t2 = 0;
        for (var k = 0; k < 8; k++, t2 += Frame) o2.Check(1, Body(0.40, Maroon), t2, out _);
        o2.Register(1, t2, "O");
        for (var k = 0; k < 8; k++, t2 += Frame) o2.Check(1, Body(0.40, Maroon), t2, out _);
        var refresh = o2.Register(1, t2, "O");
        for (var k = 0; k < 8; k++, t2 += Frame) o2.Check(1, Body(0.41, Blue, 0.21), t2, out _); // the person behind got through for a moment (rejected frames still fill Recent)
        var ignored = o2.Register(1, t2, "O");
        check(refresh != null && refresh.StartsWith("REFRESH") && ignored != null && ignored.StartsWith("IGNORE") && o2.StateOf(1) != SeatOwner.State.None && SeatOwner.ColorShare(o2.OwnerColor(1), Maroon) > 0.9,
            $"owner: the owner's O refreshes, a stranger's O while the seat has an owner is ignored ({ignored})");

        // position blacklist is off: a rejected location is not excluded from detection
        check(!o2.IsRejected(1, 0.41, 0.70, t2), "owner: rejected locations are not blacklisted for detection (switch off)");

        o2.Enabled = false;
        check(o2.Check(1, Body(0.90, Green, 0.5), t2, out _) == SeatOwner.Decision.Accept && o2.StateOf(1) == SeatOwner.State.None, "owner: the switch turns the lock off (old behaviour)");
        o2.Enabled = true;
        o2.Clear();
        check(o2.StateOf(1) == SeatOwner.State.None, "owner: clearing at the end of a race forgets every owner");

        // dodging (Christmas snowman throws, 11-22): leaning hard to the side moves the shoulders faster than the follow limit.
        // Without the dodge flag that is a hold (judging stops); with it the owner is kept, yet another shirt is still turned away.
        SeatOwner Owned(out double at)
        {
            var so = new SeatOwner();
            at = 0;
            for (var k = 0; k < 10; k++, at += Frame) so.Check(2, Body(0.60, Maroon), at, out _);
            so.Register(2, at, "O");
            for (var k = 0; k < 12; k++, at += Frame) so.Check(2, Body(0.60, Maroon), at, out _);
            return so;
        }
        var plain = Owned(out var tp);
        check(plain.Check(2, Body(0.78, Maroon), tp, out _) == SeatOwner.Decision.Hold, "owner: a fast sideways shift is held when not dodging");
        var dodge = Owned(out var td);
        dodge.Leaning[2] = true;
        var kept = true;
        foreach (var x in new[] { 0.70, 0.78, 0.80, 0.74, 0.66, 0.61 }) { kept &= dodge.Check(2, Body(x, Maroon), td, out _) == SeatOwner.Decision.Accept; td += Frame; }
        dodge.Leaning[2] = false;
        for (var k = 0; k < 4; k++, td += Frame) kept &= dodge.Check(2, Body(0.60, Maroon), td, out _) == SeatOwner.Decision.Accept;
        check(kept && dodge.StateOf(2) == SeatOwner.State.Tracking, "owner: leaning out and back while dodging keeps the owner without a hold");
        dodge.Leaning[2] = true;
        var other = SeatOwner.Decision.Accept;
        for (var k = 0; k < 3; k++, td += Frame) other = dodge.Check(2, Body(0.62, Green), td, out _);
        check(other == SeatOwner.Decision.Reject, "owner: a different shirt is still turned away while dodging");
    }
}
