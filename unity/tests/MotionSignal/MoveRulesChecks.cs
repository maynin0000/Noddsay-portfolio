using System;
using Noddsay.Motion;

/// <summary>Move rules on raw landmarks: a bow needs a human-shaped skeleton (hips below the shoulders), so a garbage skeleton left on a stolen seat never counts.</summary>
internal static class MoveRulesChecks
{
    private static PoseLandmark[] Figure(double noseY, double shY, double hipY, double sw = 0.16)
    {
        var lm = new PoseLandmark[33];
        for (var i = 0; i < lm.Length; i++) lm[i] = new PoseLandmark { x = .5, y = .5, visibility = 1 };
        lm[MoveRules.NOSE] = new PoseLandmark { x = .5, y = noseY, visibility = 1 };
        lm[MoveRules.L_SH] = new PoseLandmark { x = .5 + sw / 2, y = shY, visibility = 1 };
        lm[MoveRules.R_SH] = new PoseLandmark { x = .5 - sw / 2, y = shY, visibility = 1 };
        lm[MoveRules.L_HIP] = new PoseLandmark { x = .5 + sw / 2.5, y = hipY, visibility = 1 };
        lm[MoveRules.R_HIP] = new PoseLandmark { x = .5 - sw / 2.5, y = hipY, visibility = 1 };
        lm[MoveRules.L_WR] = new PoseLandmark { x = .62, y = hipY, visibility = 1 };
        lm[MoveRules.R_WR] = new PoseLandmark { x = .38, y = hipY, visibility = 1 };
        return lm;
    }

    private static bool Bow(PoseLandmark[] lm)
    {
        var hit = new bool[8];
        MoveRules.Frame(MoveRules.Body(lm, 9.0 / 16), 0, hit);
        return hit[(int)MoveKind.Bow];
    }

    public static void Run(Action<bool, string> check)
    {
        // standing: nose well above the shoulders, torso 1.4 shoulder widths → not a bow
        check(!Bow(Figure(0.20, 0.35, 0.75)), "bow: a standing figure is not a bow");
        // a bow toward the camera: nose below the shoulder line, torso short — hips still below the shoulders
        check(Bow(Figure(0.50, 0.45, 0.59)), "bow: head below the shoulders with a short torso is a bow");
        // a deep bow where the shoulders dip just under the hips (11-12: −0.11 shoulder widths) still counts
        check(Bow(Figure(0.62, 0.55, 0.53)), "bow: shoulders dipping slightly below the hips (deep bow toward the camera) still counts");
        // garbage skeleton on a stolen seat (11-12 1P 222 s): nose 0.72, shoulders 0.69, hips 0.51 — hips 1.3 widths above the shoulders → never a bow
        var garbage = Figure(0.72, 0.69, 0.51, 0.08);
        check(!Bow(garbage), "bow: a skeleton whose hips sit above its shoulders is not a person shape and never a bow");
        var near = MoveRules.Near(MoveRules.Body(garbage, 9.0 / 16), 0, MoveKind.Bow, MoveThresholds.Default);
        check(near.Cond == "BowHip", $"bow: the near-miss names the hip check for that skeleton ({near.Cond})");
        // the threshold is a tunable like the others (replay bench can sweep it)
        var t = MoveThresholds.Default.Clone();
        check(t.TryGet("BowHip", out var v) && Math.Abs(v - MoveRules.BowHip) < 1e-9 && t.TrySet("BowHip", -5) && !Bow(garbage) && FrameWith(garbage, t),
            "bow: BowHip is a named threshold; loosening it in a copy lets the garbage through there only");
        Pairs(check);
    }

    // 두 사람 동작(2026-11-20 완화). 손목 자리는 몸통 단위(어깨선 0 · 골반선 1, 가로는 어깨 가운데에서), A = 원본 영상 왼쪽 사람(짝은 오른쪽).
    private static PoseLandmark[] Person(double cx, double lx, double ly, double rx, double ry)
    {
        var lm = new PoseLandmark[33];
        for (var i = 0; i < lm.Length; i++) lm[i] = new PoseLandmark { x = cx, y = .5, visibility = 1 };
        lm[MoveRules.NOSE] = new PoseLandmark { x = cx, y = .25, visibility = 1 };
        lm[MoveRules.L_SH] = new PoseLandmark { x = cx + .08, y = .4, visibility = 1 };
        lm[MoveRules.R_SH] = new PoseLandmark { x = cx - .08, y = .4, visibility = 1 };
        lm[MoveRules.L_HIP] = new PoseLandmark { x = cx + .06, y = .8, visibility = 1 };
        lm[MoveRules.R_HIP] = new PoseLandmark { x = cx - .06, y = .8, visibility = 1 };
        lm[MoveRules.L_WR] = new PoseLandmark { x = cx + .4 * lx, y = .4 + .4 * ly, visibility = 1 };
        lm[MoveRules.R_WR] = new PoseLandmark { x = cx + .4 * rx, y = .4 + .4 * ry, visibility = 1 };
        return lm;
    }

    private static void Pairs(Action<bool, string> check)
    {
        PairRules.Hit F(PoseLandmark[] a, PoseLandmark[] b, double move = 0) => PairRules.Frame(a, b, 1, move, move, 0, 0);
        var idle = Person(.7, .3, .9, -.3, .9);
        // 울라울라: 한 손은 가슴, 다른 손은 허리까지 내려도(11-19 2팀 3P 아래 손 0.7~0.8) 한쪽으로 모았으면 된다
        var hulaLow = Person(.3, .9, .2, .5, .85);
        check(F(hulaLow, idle).hulaA == 1, "hula: one hand at the chest and the other down at the waist, both to one side, counts");
        check(F(Person(.3, .9, .8, .5, .85), idle).hulaA == 0, "hula: both hands down at the waist (an oar hold) is not hula");
        check(F(hulaLow, idle, .8).hulaA == 1 && F(hulaLow, idle, 1.0).hulaA == 0, "hula: swaying a little faster still counts, flailing does not");
        // 짜란: 소개하는 사람은 손이 위아래로 벌어져 있으면 된다(위 손을 머리 위로 똑바로 들어도) — 누가 소개하든
        var presentUp = Person(.3, -.1, -.7, .8, .7);
        var pose = Person(.7, .3, -.4, -.3, -.4);
        check(F(presentUp, pose).tada && F(Person(.3, .3, -.4, -.3, -.4), Person(.7, .1, -.7, -.8, .7)).tada,
            "tada: hands split up and down is the presenter, on either side of the pair");
        check(!F(Person(.3, -.1, -.1, .8, .3), pose).tada, "tada: hands only slightly apart are not a presenter");
        check(!F(presentUp, Person(.7, .1, -.7, -.8, .7)).fusion, "fusion: still needs both hands toward the partner");
    }

    private static bool FrameWith(PoseLandmark[] lm, MoveThresholds t)
    {
        var hit = new bool[8];
        MoveRules.Frame(MoveRules.Body(lm, 9.0 / 16), 0, hit, t);
        return hit[(int)MoveKind.Bow];
    }
}
