// 두 명 동작 규칙(UnityEngine 없이) — 실험실 pairs.mjs(울라울라 · 상상도 못한 정체(둘이) · 패트와매트 · 퓨전 · 짜란)를 그대로 옮겼다.
// 한 팀 두 사람을 같이 본다. A = 원본 영상 왼쪽 사람(화면 거울로는 오른쪽), B = 원본 영상 오른쪽 사람. 몸통 길이 단위,
// 사람마다 '상대 쪽'으로 부호를 맞춘다(px > 0 = 상대 쪽). 기준값 · 까닭은 pairs.mjs PAIR_RULE 주석.
// 단 울라울라 높이 · 속도와 짜란 소개 손은 2026-11-20 운영 관절 로그로 완화해 pairs.mjs와 다르다(아래 상수 주석).
using System;
using System.Collections.Generic;

namespace Noddsay.Motion
{
    public enum PairKind { Hula, Surprise, Patmat, Fusion, Tada }

    public static class PairRules
    {
        public const double SameMs = 1000; // 둘이 똑같이: 두 사람이 이 시간 안에 각자 켜지면 성공
        // 울라울라(사람마다): 먼 손목 0.4 넘게 한쪽으로, 가까운 손목은 반대쪽 0.15 안, 어깨~골반선 높이, 높은 손목 몸통 가운데(0.5) 위, 0.3초 이동 0.9 미만, 1초 중 80%
        // 2026-11-20 완화(가슴 높이 0.65 → 골반선 1.0, 높은 손목 0.3 → 0.5, 이동 0.6 → 0.9): 운영 48판 울라울라 요청 18개 중 성공 6 → 11(CameraLogReplay) —
        // 실패는 한 손을 허리까지 내린 자세 · 흔드는 속도였다. 두 손 다 허리(높은 손목 제한 없음)까지 풀면 요청 밖 켜짐이 3 → 26초로 늘어(노 젓기 자세) 0.5에서 멈췄다.
        public const double HulaFar = 0.4, HulaNear = -0.15, HulaY0 = -0.4, HulaY1 = 1.0, HulaTop = 0.5, HulaStill = 0.9, HulaWinMs = 1000, HulaShare = 0.8;
        // 높고 낮은 손(퓨전 두 사람)
        public const double HlHigh = -0.2, HlLow = 0.2, HlSpread = 0.7, HlToward = 0.15;
        // 짜란 소개하는 사람: 손이 위아래로 적당히 벌어져 있으면 된다(위 손 어깨선 위 · 아래 손 어깨선 아래 0.2 · 위아래 0.5, 짝 쪽으로 뻗지 않아도 됨).
        // 2026-11-20 완화: 11-19 1P는 위 손을 머리 위로 똑바로 들어 '두 손 다 짝 쪽(0.15)'에 걸려 3.5초 동안 못 켰다. 운영 48판 짜란 요청 20개 중 성공 13 → 15(CameraLogReplay).
        public const double TadaHigh = 0, TadaLow = 0.2, TadaSpread = 0.5;
        // 짜란 포즈 잡는 사람: 두 손목이 얼굴 옆
        public const double PoseY0 = -0.6, PoseY1 = -0.15, PoseX = 0.5;
        // 패트와매트: 안쪽 손목 맞댐 + 바깥 손은 아래 · 상대 반대쪽으로 안 뻗음 + 맞잡은 손 멈춤, 상상도 못한 정체 직후 0.7초는 안 켬
        public const double PatToward = 0.35, PatY0 = -0.25, PatY1 = 0.45, PatGap = 0.4, PatOutHigh = -0.2, PatOutAway = -0.7, PatStill = 0.15, PatQuietMs = 700;

        public struct W { public double px, x, y; }

        public sealed class Person
        {
            public W inner, outer, hi, lo;
            public W[] w;
        }

        public static Person Points(PoseLandmark[] lm, double ar, int side)
        {
            var b = MoveRules.Body(lm, ar);
            if (b == null) return null;
            double s = side == 0 ? 1 : -1;
            var w = new[] { new W { px = b.tl.x * s, x = b.tl.x, y = b.tl.y }, new W { px = b.tr.x * s, x = b.tr.x, y = b.tr.y } };
            var p = new Person { w = w };
            if (w[0].px >= w[1].px) { p.inner = w[0]; p.outer = w[1]; } else { p.inner = w[1]; p.outer = w[0]; }
            if (w[0].y < w[1].y) { p.hi = w[0]; p.lo = w[1]; } else { p.hi = w[1]; p.lo = w[0]; }
            return p;
        }

        // 한 사람: 울라울라 쪽(+1/-1, 아니면 0), 높고 낮은 손(퓨전), 짜란 소개, 포즈
        public static void PersonFrame(Person pp, double move, out int hula, out bool hl, out bool present, out bool pose)
        {
            hula = 0; hl = false; present = false; pose = false;
            if (pp == null) return;
            var w = pp.w;
            var dir = Math.Sign(w[0].x + w[1].x);
            double a0 = w[0].x * dir, a1 = w[1].x * dir;
            var sameSide = dir != 0 && Math.Max(a0, a1) > HulaFar && Math.Min(a0, a1) > HulaNear;
            var atChest = w[0].y > HulaY0 && w[0].y < HulaY1 && w[1].y > HulaY0 && w[1].y < HulaY1 && Math.Min(w[0].y, w[1].y) < HulaTop;
            hula = sameSide && atChest && move < HulaStill ? dir : 0;
            hl = pp.hi.y < HlHigh && pp.lo.y > HlLow && pp.lo.y - pp.hi.y > HlSpread && w[0].px > HlToward && w[1].px > HlToward;
            present = pp.hi.y < TadaHigh && pp.lo.y > TadaLow && pp.lo.y - pp.hi.y > TadaSpread;
            bool InPose(W p) => p.y > PoseY0 && p.y < PoseY1 && Math.Abs(p.x) < PoseX;
            pose = InPose(w[0]) && InPose(w[1]) && Math.Sign(w[0].x) != Math.Sign(w[1].x);
        }

        // 두 사람 안쪽 손목 사이 거리(두 사람 몸통 길이 평균 단위, 화면 가로 · 세로를 같은 길이로)
        public static double InnerGap(PoseLandmark[] a, PoseLandmark[] b, double ar)
        {
            double Tor(PoseLandmark[] lm) => Math.Max(((lm[MoveRules.L_HIP].y + lm[MoveRules.R_HIP].y) / 2 - (lm[MoveRules.L_SH].y + lm[MoveRules.R_SH].y) / 2) * ar, 1e-3);
            var pa = a[MoveRules.L_WR].x > a[MoveRules.R_WR].x ? a[MoveRules.L_WR] : a[MoveRules.R_WR];
            var pc = b[MoveRules.L_WR].x < b[MoveRules.R_WR].x ? b[MoveRules.L_WR] : b[MoveRules.R_WR];
            double dx = pa.x - pc.x, dy = (pa.y - pc.y) * ar;
            return Math.Sqrt(dx * dx + dy * dy) / ((Tor(a) + Tor(b)) / 2);
        }

        // hlA · presA · poseA · patA = A 사람 몫(퓨전 높고 낮은 손 · 짜란 소개 · 짜란 포즈 · 패트와매트 한쪽)만 맞음 — 요청 근접 점수(PNEAR 줄)에서 누가 자기 몫을 못 했는지 본다
        public struct Hit { public int hulaA, hulaB; public bool patmat, fusion, tada, hlA, hlB, presA, presB, poseA, poseB, patA, patB; }

        // 두 사람 장면 하나. move = 최근 0.3초 두 손목 이동 중 큰 쪽, still = 작은 쪽.
        public static Hit Frame(PoseLandmark[] a, PoseLandmark[] b, double ar, double moveA, double moveB, double stillA, double stillB)
        {
            var h = new Hit();
            if (a == null || b == null) return h;
            Person A = Points(a, ar, 0), B = Points(b, ar, 1);
            PersonFrame(A, moveA, out h.hulaA, out h.hlA, out h.presA, out h.poseA);
            PersonFrame(B, moveB, out h.hulaB, out h.hlB, out h.presB, out h.poseB);
            bool Chest(Person p) => p.inner.px > PatToward && p.inner.y > PatY0 && p.inner.y < PatY1;
            h.patA = A != null && Chest(A) && A.outer.y > PatOutHigh && A.outer.px > PatOutAway && stillA < PatStill;
            h.patB = B != null && Chest(B) && B.outer.y > PatOutHigh && B.outer.px > PatOutAway && stillB < PatStill;
            h.patmat = h.patA && h.patB && InnerGap(a, b, ar) < PatGap;
            h.fusion = h.hlA && h.hlB;
            h.tada = (h.poseA && h.presB) || (h.presA && h.poseB); // 누가 소개하고 누가 포즈해도 된다
            return h;
        }
    }

    // 한 팀 실시간 판정(pairs.mjs pairJudge). 장면마다 두 사람 관절과 사람마다 상상도 못한 정체가 켜졌는지를 넘긴다.
    public sealed class PairJudge
    {
        struct Pt { public double t; public P2 l, r; }
        readonly List<Pt>[] m_Pts = { new(), new() };
        readonly List<(double t, PairRules.Hit hit)> m_Hist = new();
        readonly List<(double t, PairRules.Hit hit)> m_HulaHist = new();
        readonly double[] m_LastSurprise = { double.NegativeInfinity, double.NegativeInfinity };
        readonly double[] m_LastHulaT = { double.NegativeInfinity, double.NegativeInfinity };
        readonly int[] m_LastHulaSide = { 0, 0 };
        readonly double[] m_HulaShare = new double[2]; // 이 장면 사람마다 한쪽 울라울라 비율(장면마다 새로 — 할당 없이 재사용)
        double? m_T0;

        public readonly bool[] On = new bool[Enum.GetValues(typeof(PairKind)).Length];
        public bool Any { get; private set; }
        // 요청 근접 점수(PNEAR 줄, 게임은 쓰지 않음): 이 장면 사람마다 자기 몫이 맞았나(A = 원본 영상 왼쪽 사람), 동작마다 최근 1초 비율
        // (패트와매트 · 퓨전 · 짜란 = 두 사람이 같이 맞은 장면 비율, 울라울라 = 두 사람 중 낮은 쪽의 한쪽 울라울라 비율, 상상도 못한 정체 = 0)
        public readonly bool[] PartA = new bool[Enum.GetValues(typeof(PairKind)).Length], PartB = new bool[Enum.GetValues(typeof(PairKind)).Length];
        public readonly double[] Share = new double[Enum.GetValues(typeof(PairKind)).Length];

        // 사람마다 최근 0.3초 손목마다 이동(몸통 단위) → (큰 쪽, 작은 쪽)
        (double move, double still) MoveOf(int i, PoseLandmark[] lm, double ar, double t)
        {
            var b = lm != null ? MoveRules.Body(lm, ar) : null;
            if (b == null) return (double.PositiveInfinity, double.PositiveInfinity);
            var q = m_Pts[i];
            q.Add(new Pt { t = t, l = b.tl, r = b.tr });
            while (q[0].t < t - MoveRules.StillMs) q.RemoveAt(0);
            if (q.Count < 2) return (double.PositiveInfinity, double.PositiveInfinity);
            double ml = double.NegativeInfinity, mr = double.NegativeInfinity;
            foreach (var p in q)
            {
                ml = Math.Max(ml, Math.Sqrt((b.tl.x - p.l.x) * (b.tl.x - p.l.x) + (b.tl.y - p.l.y) * (b.tl.y - p.l.y)));
                mr = Math.Max(mr, Math.Sqrt((b.tr.x - p.r.x) * (b.tr.x - p.r.x) + (b.tr.y - p.r.y) * (b.tr.y - p.r.y)));
            }
            return (Math.Max(ml, mr), Math.Min(ml, mr));
        }

        public void Step(double t, PoseLandmark[] a, PoseLandmark[] b, double ar, bool surpriseA, bool surpriseB)
        {
            m_T0 ??= t;
            var (moveA, stillA) = MoveOf(0, a, ar, t);
            var (moveB, stillB) = MoveOf(1, b, ar, t);
            var hit = PairRules.Frame(a, b, ar, moveA, moveB, stillA, stillB);
            m_Hist.Add((t, hit));
            while (m_Hist[0].t <= t - MoveRules.WinMs) m_Hist.RemoveAt(0);
            if (surpriseA) m_LastSurprise[0] = t;
            if (surpriseB) m_LastSurprise[1] = t;
            int pat = 0, fus = 0, tada = 0;
            foreach (var h in m_Hist) { if (h.hit.patmat) pat++; if (h.hit.fusion) fus++; if (h.hit.tada) tada++; }
            var n = (double)m_Hist.Count;
            var ready = t - m_T0.Value >= MoveRules.WinMs * 0.8;
            // 사람마다 울라울라 쪽이 최근 1초 중 80% 이상이면 그 사람 울라울라
            m_HulaHist.Add((t, hit));
            while (m_HulaHist[0].t <= t - PairRules.HulaWinMs) m_HulaHist.RemoveAt(0);
            var hulaShare = m_HulaShare;
            hulaShare[0] = hulaShare[1] = 0;
            for (var i = 0; i < 2; i++)
                foreach (var side in new[] { 1, -1 })
                {
                    var c = 0;
                    foreach (var h in m_HulaHist) if ((i == 0 ? h.hit.hulaA : h.hit.hulaB) == side) c++;
                    hulaShare[i] = Math.Max(hulaShare[i], c / (double)m_HulaHist.Count);
                    if (t - m_T0.Value >= PairRules.HulaWinMs * 0.8 && c / (double)m_HulaHist.Count >= PairRules.HulaShare) { m_LastHulaT[i] = t; m_LastHulaSide[i] = side; }
                }
            bool Same(double x, double y) => t - x < PairRules.SameMs && t - y < PairRules.SameMs;
            On[(int)PairKind.Hula] = Same(m_LastHulaT[0], m_LastHulaT[1]) && m_LastHulaSide[0] == m_LastHulaSide[1];
            On[(int)PairKind.Surprise] = Same(m_LastSurprise[0], m_LastSurprise[1]);
            // 상상도 못한 정체를 둘이 나란히 하면 올린 안쪽 손끼리 붙어 패트와매트와 모양이 같아서, 직후 0.7초는 패트와매트를 안 켠다
            var surpriseNear = t - m_LastSurprise[0] < PairRules.PatQuietMs || t - m_LastSurprise[1] < PairRules.PatQuietMs;
            On[(int)PairKind.Patmat] = ready && pat / n >= MoveRules.Share && !surpriseNear;
            On[(int)PairKind.Fusion] = ready && fus / n >= MoveRules.Share;
            On[(int)PairKind.Tada] = ready && tada / n >= MoveRules.Share;
            Any = false;
            foreach (var o in On) Any |= o;
            PartA[(int)PairKind.Hula] = hit.hulaA != 0; PartB[(int)PairKind.Hula] = hit.hulaB != 0;
            PartA[(int)PairKind.Surprise] = surpriseA; PartB[(int)PairKind.Surprise] = surpriseB;
            PartA[(int)PairKind.Patmat] = hit.patA; PartB[(int)PairKind.Patmat] = hit.patB;
            PartA[(int)PairKind.Fusion] = hit.hlA; PartB[(int)PairKind.Fusion] = hit.hlB;
            PartA[(int)PairKind.Tada] = hit.presA || hit.poseA; PartB[(int)PairKind.Tada] = hit.presB || hit.poseB;
            Share[(int)PairKind.Hula] = Math.Min(hulaShare[0], hulaShare[1]);
            Share[(int)PairKind.Patmat] = pat / n;
            Share[(int)PairKind.Fusion] = fus / n;
            Share[(int)PairKind.Tada] = tada / n;
        }
    }
}
