using System;
using Noddsay.Motion;

/// <summary>Person detection pick: among confident, distinct people inside the seat's share, take the nearest (largest) one.</summary>
internal static class DetectionPickerChecks
{
    private const int Size = 224, Stride = 12;

    /// <summary>One candidate per anchor: centre (cx, cy) in detector pixels, body size = |kp2 − kp1|, box w/h ≈ 2 × size.</summary>
    private static (float[] scores, float[] boxes, float[,] anchors) Build(params (float score, float cx, float cy, float size)[] c)
    {
        var scores = new float[c.Length];
        var boxes = new float[c.Length * Stride];
        var anchors = new float[c.Length, 4];
        for (int i = 0; i < c.Length; i++)
        {
            scores[i] = c[i].score;
            anchors[i, 0] = c[i].cx / Size; anchors[i, 1] = c[i].cy / Size; // anchor at the centre, so box offsets are 0
            int o = i * Stride;
            boxes[o + 2] = 2 * c[i].size; boxes[o + 3] = 3 * c[i].size;
            boxes[o + 4] = 0; boxes[o + 5] = 0;                 // kp1 = hip centre
            boxes[o + 6] = 0; boxes[o + 7] = -c[i].size;        // kp2 one body size above
        }
        return (scores, boxes, anchors);
    }

    private static bool Share(float x, float y) => x >= 50 && x < 174;

    public static void Run(Action<bool, string> check)
    {
        // a sharp small person behind (0.95) and the player half-hidden (0.70, three times larger, two overlapping anchors)
        var (s, b, a) = Build((0.95f, 110, 80, 20), (0.70f, 112, 120, 60), (0.66f, 115, 122, 58));
        var r = DetectionPicker.Pick(s, b, Stride, a, Size, Share);
        check(r.People == 2 && r.Anchor == 1 && r.Switched && Math.Abs(r.Size - 60) < 0.01 && r.TopAnchor == 0,
            $"detect pick: the nearer player wins over a sharper person behind ({r.People} people, chose {r.Anchor})");
        var old = DetectionPicker.Pick(s, b, Stride, a, Size, Share, preferNearest: false);
        check(old.Anchor == 0 && !old.Switched, "detect pick: the old rule (highest score) is still available for comparison");

        // the neighbour's big body pokes into this tile's picture (outside the share): keep our own player
        (s, b, a) = Build((0.90f, 200, 110, 70), (0.80f, 100, 110, 50));
        r = DetectionPicker.Pick(s, b, Stride, a, Size, Share);
        check(r.Anchor == 1 && r.InShare == 1, "detect pick: a larger neighbour outside the share is not taken");

        // only out-of-share people: fall back to the most confident (the landmark step then drops it as before)
        (s, b, a) = Build((0.90f, 20, 110, 40), (0.85f, 200, 110, 70));
        r = DetectionPicker.Pick(s, b, Stride, a, Size, Share);
        check(r.Anchor == 0 && r.InShare == 0, "detect pick: with nobody inside the share the highest score is kept");

        // a faint blob below half the best score is not a person
        (s, b, a) = Build((0.95f, 110, 100, 40), (0.40f, 80, 60, 90));
        r = DetectionPicker.Pick(s, b, Stride, a, Size, Share);
        check(r.People == 1 && r.Anchor == 0, "detect pick: a weak large blob (below half the best score) is ignored");

        // a huge false box (bigger than the frame) is not taken as the nearest person
        (s, b, a) = Build((0.60f, 110, 100, 50), (0.40f, 112, 110, 400));
        r = DetectionPicker.Pick(s, b, Stride, a, Size, Share, maxSize: 200);
        check(r.Anchor == 0 && r.People == 2, "detect pick: a box larger than the size cap is never the nearest person");

        (s, b, a) = Build((0.20f, 110, 100, 40));
        r = DetectionPicker.Pick(s, b, Stride, a, Size, Share);
        check(r.Anchor == -1 && r.People == 0, "detect pick: nothing above the 0.3 score means nobody");

        // seat owner known (hip at 100,120, size ~50): a bigger, sharper person elsewhere loses to the one where the owner was (S15P31A206-268)
        (s, b, a) = Build((0.95f, 170, 80, 70), (0.70f, 102, 118, 45));
        float Cost(float x, float y, float size)
        {
            var d = Math.Sqrt((x - 100) * (x - 100) + (y - 120) * (y - 120));
            return d > 30 ? float.PositiveInfinity : (float)(d / 50 + Math.Abs(Math.Log(size / 50)));
        }
        r = DetectionPicker.Pick(s, b, Stride, a, Size, Share, ownerCost: Cost);
        check(r.People == 2 && r.Anchor == 1 && r.ByOwner, $"detect pick: with a seat owner the candidate where the owner was wins over the largest (chose {r.Anchor})");
        r = DetectionPicker.Pick(s, b, Stride, a, Size, Share, ownerCost: (x, y, z) => float.PositiveInfinity);
        check(r.People == 2 && r.Anchor == -1, "detect pick: when no candidate can be the owner nobody is taken");
    }
}
