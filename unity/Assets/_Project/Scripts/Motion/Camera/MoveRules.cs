// 한 사람 명령 동작 규칙(UnityEngine 없이) — 실험실 moves.mjs(O · 독수리 · 눈 가리기 · 피하기 왼/오 · 상상도 못한 정체 · 숙이기 · 악어박수)와
// escape.mjs(탈출 X)를 그대로 옮겼다. 학습 없이 관절 위치로 본다. 손가락 인식은 안 쓴다(상상도 못한 정체는 손목이 거의 멈춘 것으로 본다).
// 몸 기준 좌표: 원점 = 두 어깨 가운데, x+ = 찍히는 사람 왼쪽(원본 영상, 거울 아님), y+ = 아래. ar = 영상 세로 ÷ 가로.
using System;
using System.Collections.Generic;

namespace Noddsay.Motion
{
    // moves.mjs MOVE_KINDS 순서
    public enum MoveKind { O, Eagle, Peek, DodgeLeft, DodgeRight, Surprise, Bow, Croc }

    public struct P2
    {
        public double x, y;
        public P2(double x, double y) { this.x = x; this.y = y; }
    }

    // 영상 좌표 관절 → 몸 기준 두 손목 · 코 · 엉덩이 가운데(어깨너비 단위), 두 손목 사이, 몸 기울기(tan), 몸통(어깨너비 단위, 0 아래로는 안 내려감), 몸통 길이 단위 두 손목(tl · tr)
    public sealed class BodyPoints
    {
        public P2 lw, rw, nose, tl, tr;
        public P2 hip;              // 엉덩이 가운데(어깨너비 단위, 부호 그대로 — 어깨보다 위면 음수)
        public double spread, lean, torso;
        public double upper;        // 윗몸 기울기: 코 - 엉덩이 가운데 가로 ÷ 몸통(+ = 자기 왼쪽). 고개 · 윗몸을 옆으로 빼는 피하기
        public double tilt;         // 고개 기울기(도): 두 눈을 잇는 선의 각도(+ = 자기 왼쪽으로 꺾음 — 왼쪽 눈이 내려감)
    }

    // 한 사람 동작 기준값 묶음(S15P31A206-258). 기본값은 아래 MoveRules 상수 그대로이고 게임은 늘 Default를 쓴다.
    // 다른 묶음은 재생 벤치(CameraLogReplay) · 그림자 판정이 같은 장면을 다른 기준으로 돌려 볼 때만 만든다. 이름은 MoveRules 상수 이름과 같다.
    public sealed class MoveThresholds
    {
        public static readonly MoveThresholds Default = new();

        public double WinMs = MoveRules.WinMs, Share = MoveRules.Share, StillMs = MoveRules.StillMs;
        public double OAbove = MoveRules.OAbove, OStill = MoveRules.OStill;
        public double EagleSpread = MoveRules.EagleSpread, EagleLow = MoveRules.EagleLow, EagleStill = MoveRules.EagleStill;
        public double PeekX = MoveRules.PeekX, PeekLow = MoveRules.PeekLow, PeekAbove = MoveRules.PeekAbove, PeekStill = MoveRules.PeekStill;
        public double Lean = MoveRules.Lean, UpperLean = MoveRules.UpperLean, HeadTilt = MoveRules.HeadTilt;
        public double UpHigh = MoveRules.UpHigh, UpOut = MoveRules.UpOut, DownLow0 = MoveRules.DownLow0, DownLow1 = MoveRules.DownLow1,
            DownOut = MoveRules.DownOut, UpStill = MoveRules.UpStill;
        public double BowNose = MoveRules.BowNose, BowTorso = MoveRules.BowTorso, BowHip = MoveRules.BowHip;
        public double CrocGap = MoveRules.CrocGap, CrocDx = MoveRules.CrocDx, CrocHigh = MoveRules.CrocHigh, CrocLow0 = MoveRules.CrocLow0,
            CrocLow1 = MoveRules.CrocLow1, ShutGap = MoveRules.ShutGap, ShutDx = MoveRules.ShutDx;
        public double EscapeCross = MoveRules.EscapeCross, EscapeGather = MoveRules.EscapeGather, EscapeGap = MoveRules.EscapeGap, EscapeEye = MoveRules.EscapeEye;

        static readonly Dictionary<string, (Func<MoveThresholds, double> get, Action<MoveThresholds, double> set)> k_Fields = new()
        {
            ["WinMs"] = (t => t.WinMs, (t, v) => t.WinMs = v), ["Share"] = (t => t.Share, (t, v) => t.Share = v), ["StillMs"] = (t => t.StillMs, (t, v) => t.StillMs = v),
            ["OAbove"] = (t => t.OAbove, (t, v) => t.OAbove = v), ["OStill"] = (t => t.OStill, (t, v) => t.OStill = v),
            ["EagleSpread"] = (t => t.EagleSpread, (t, v) => t.EagleSpread = v), ["EagleLow"] = (t => t.EagleLow, (t, v) => t.EagleLow = v),
            ["EagleStill"] = (t => t.EagleStill, (t, v) => t.EagleStill = v),
            ["PeekX"] = (t => t.PeekX, (t, v) => t.PeekX = v), ["PeekLow"] = (t => t.PeekLow, (t, v) => t.PeekLow = v),
            ["PeekAbove"] = (t => t.PeekAbove, (t, v) => t.PeekAbove = v), ["PeekStill"] = (t => t.PeekStill, (t, v) => t.PeekStill = v),
            ["Lean"] = (t => t.Lean, (t, v) => t.Lean = v), ["UpperLean"] = (t => t.UpperLean, (t, v) => t.UpperLean = v), ["HeadTilt"] = (t => t.HeadTilt, (t, v) => t.HeadTilt = v),
            ["UpHigh"] = (t => t.UpHigh, (t, v) => t.UpHigh = v), ["UpOut"] = (t => t.UpOut, (t, v) => t.UpOut = v),
            ["DownLow0"] = (t => t.DownLow0, (t, v) => t.DownLow0 = v), ["DownLow1"] = (t => t.DownLow1, (t, v) => t.DownLow1 = v),
            ["DownOut"] = (t => t.DownOut, (t, v) => t.DownOut = v), ["UpStill"] = (t => t.UpStill, (t, v) => t.UpStill = v),
            ["BowNose"] = (t => t.BowNose, (t, v) => t.BowNose = v), ["BowTorso"] = (t => t.BowTorso, (t, v) => t.BowTorso = v),
            ["BowHip"] = (t => t.BowHip, (t, v) => t.BowHip = v),
            ["CrocGap"] = (t => t.CrocGap, (t, v) => t.CrocGap = v), ["CrocDx"] = (t => t.CrocDx, (t, v) => t.CrocDx = v),
            ["CrocHigh"] = (t => t.CrocHigh, (t, v) => t.CrocHigh = v), ["CrocLow0"] = (t => t.CrocLow0, (t, v) => t.CrocLow0 = v),
            ["CrocLow1"] = (t => t.CrocLow1, (t, v) => t.CrocLow1 = v), ["ShutGap"] = (t => t.ShutGap, (t, v) => t.ShutGap = v),
            ["ShutDx"] = (t => t.ShutDx, (t, v) => t.ShutDx = v),
            ["EscapeCross"] = (t => t.EscapeCross, (t, v) => t.EscapeCross = v), ["EscapeGather"] = (t => t.EscapeGather, (t, v) => t.EscapeGather = v),
            ["EscapeGap"] = (t => t.EscapeGap, (t, v) => t.EscapeGap = v), ["EscapeEye"] = (t => t.EscapeEye, (t, v) => t.EscapeEye = v),
        };

        public static IEnumerable<string> Names => k_Fields.Keys;
        public MoveThresholds Clone() => (MoveThresholds)MemberwiseClone();
        public bool TryGet(string name, out double value)
        {
            value = 0;
            if (name == null || !k_Fields.TryGetValue(name, out var f)) return false;
            value = f.get(this);
            return true;
        }

        public bool TrySet(string name, double value)
        {
            if (name == null || !k_Fields.TryGetValue(name, out var f) || double.IsNaN(value) || double.IsInfinity(value)) return false;
            f.set(this, value);
            return true;
        }

        // "EagleSpread=1.6; EagleLow=1.2" 같은 글을 기본값 위에 덮어쓴다. 모르는 이름 · 숫자가 아닌 값이 있으면 null(error에 까닭)
        public static MoveThresholds Parse(string text, out string error)
        {
            error = null;
            var t = Default.Clone();
            foreach (var part in (text ?? "").Split(new[] { ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length != 2 || !double.TryParse(kv[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
                    || !t.TrySet(kv[0].Trim(), v))
                {
                    error = "기준값을 못 읽었어요: " + part.Trim();
                    return null;
                }
            }
            return t;
        }

        // 기본값과 다른 것만 "이름=값; …"(같으면 빈 글)
        public string Diff()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in k_Fields)
            {
                double a = kv.Value.get(this), d = kv.Value.get(Default);
                if (a == d) continue;
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(kv.Key).Append('=').Append(a.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
    }

    // 요청한 동작에 얼마나 가까웠나(S15P31A206-258). 동작 규칙의 조건 중 가장 모자란 것 하나.
    // Slack: 그 조건의 여유(+면 맞음, -면 그만큼 모자람, 단위는 그 기준값과 같음 — 대개 어깨너비). 모든 조건이 맞으면 가장 작은 여유.
    // Cond: 그 조건의 기준 이름(MoveThresholds 필드 이름). Above: true면 Value > Threshold여야 맞음, false면 Value < Threshold.
    public struct NearMiss
    {
        public double Slack, Value, Threshold;
        public string Cond;
        public bool Above;
        public bool Known => Cond != null;
        public static NearMiss None => new() { Slack = double.NegativeInfinity };

        internal void Need(string cond, double value, double threshold, bool above)
        {
            var slack = above ? value - threshold : threshold - value;
            if (Cond != null && slack >= Slack) return;
            Slack = slack;
            Cond = cond;
            Value = value;
            Threshold = threshold;
            Above = above;
        }

        internal static NearMiss Better(NearMiss a, NearMiss b) => !b.Known || (a.Known && a.Slack >= b.Slack) ? a : b;
        internal static NearMiss Worse(NearMiss a, NearMiss b) => !b.Known || (a.Known && a.Slack <= b.Slack) ? a : b;
    }

    public static class MoveRules
    {
        public const int NOSE = 0, L_EYE = 2, R_EYE = 5, L_SH = 11, R_SH = 12, L_EL = 13, R_EL = 14, L_WR = 15, R_WR = 16, L_INDEX = 19, R_INDEX = 20, L_HIP = 23, R_HIP = 24;
        public const double WinMs = 500, Share = 0.3, StillMs = 300;   // 최근 0.5초 중 30% 이상이면 켬, 손목 이동은 최근 0.3초
        public const double CrocSeqMs = 800, CrocShutMs = 200, CrocHoldMs = 500;
        public static readonly int KindCount = Enum.GetValues(typeof(MoveKind)).Length;

        // moves.mjs MOVE_RULE(값 설명은 그 파일)
        public const double OAbove = 0.25, OStill = 0.5;
        // 독수리: 두 손목 사이 > 어깨너비 1.7, 두 손목이 어깨선 아래 1.0보다 위(2026-11-06 실제 2인 경기에서 1P가 손을 가슴 높이로 벌려
        //   아이템 독수리 요청(둘 다 3초 안)이 42번 중 3번만 성공해 2.0 → 1.7, 0.5 → 1.0. 같은 경기 기록 재계산: 성공 2 → 10 / 41,
        //   노 젓는 중 잘못 켜짐 1P 0 → 4번 · 2P 3 → 9번(각 4~5분), 숙이기 · 악어박수 요청 중 켜짐 0 그대로)
        public const double EagleSpread = 1.7, EagleLow = 1.0, EagleStill = 0.5;
        public const double PeekX = 0.4, PeekLow = 0.15, PeekAbove = 0.3, PeekStill = 0.15;
        // 피하기: 몸 기울기(어깨 가운데 - 엉덩이 가운데 가로 ÷ 몸통, + = 자기 왼쪽)가 그 사람 평소 자세보다 0.25(약 14도) 넘게 기욺.
        //   평소 자세 = 1~20초 전 숙이지 않은 장면 기울기 중앙값(MoveJudge.LeanZero). 2026-11-22 크리스마스 맵 피하기 연결 때: 카메라 원근 탓에
        //   똑바로 서도 운영 48판 중앙값 1P +0.12 · 2P +0.07 · 3P -0.05 · 4P -0.10이라 가장자리 자리는 한쪽 피하기가 훨씬 어려웠다.
        //   노 젓는 평소 2.5초 창에서 잘못 켜짐(왼 · 오 각각): 예전(그대로 0.3) 3.2% → 평소 자세 기준 0.25 2.7%, 자리별 1.6~3.8%.
        public const double Lean = 0.25;
        // 평소 자세 창 20초: 같은 날 2차 시험 녹화 재생에서 1P가 요청 전 12초 동안 그쪽으로 기울어 있다가(윗몸 -0.44, 30초로 보면 평소 -0.27) 더 크게 기울었는데,
        //   4초 창은 기운 자세를 평소로 잡아 놓쳤다. 운영 48판 요청 중 판정(어깨 또는 윗몸) 잘못 켜짐 4초 3.5% → 20초 2.9% → 30초 2.8%.
        public const double LeanBaseFromMs = 20000, LeanBaseToMs = 1000; public const int LeanBaseMin = 10;
        // 피하기 요청 중에만 더 보는 윗몸 기울기(코 - 엉덩이 가운데, 평소 자세 기준) 0.45(MoveJudge.DodgeLeftWide · DodgeRightWide).
        //   2026-11-22 크리스마스 맵 시험: 허리를 굽혀 고개를 옆으로 빼는 사람은 어깨 기준이 0.15에 그쳤는데 이 값은 0.5 — 이 기준이면 1팀 두 사람이
        //   눈이 닿기 0.56초 전(요청 뒤 2.39초)에 인정됐다. 노 젓는 평소 2.5초 창 잘못 켜짐 4.6%라 요청 밖 판정(On · 노 젓기 멈춤)에는 안 쓴다.
        public const double UpperLean = 0.45;
        // 피하기 요청 중에만 더 보는 고개 기울기(두 눈 잇는 선, 평소 자세 기준) 20도. 2026-11-22 2차 카메라 시험(4명, 노트북 카메라 8.8fps): 몸통은 세운 채
        //   목만 30~40도 꺾어 피하는 사람이 많아 어깨 · 윗몸 기준으로는 16번 중 6번을 놓쳤는데, 이 기준을 더하면 놓친 것 중 4번이 눈 도착 전에 인정된다(남은 것은
        //   허리를 90도 꺾어 관절 모델이 얼굴도 못 잡은 경우와 게임이 던지기를 취소한 경우). 운영 48판 요청 중 잘못 켜짐 2.9% → 7.8%(요청 밖 판정에는 안 씀).
        public const double HeadTilt = 20;
        public const double UpHigh = 0, UpOut = 0.4, DownLow0 = 0.4, DownLow1 = 1.45, DownOut = 0.5, UpStill = 1.0;
        // 숙이기: 코가 어깨선보다 어깨너비 0.3 위까지 와도 인정(2026-11-05 실제 플레이에서 허리만 굽히고 고개를 드는 사람이 안 잡혀 0 → -0.3,
        //   녹화 요청 채점 숙이기 10/12 → 11/12, 노 젓기 구간에서 숙이기 켜짐 0% 그대로). 몸통/어깨 < 1이 같이 맞아야 한다.
        public const double BowNose = -0.3, BowTorso = 1.0;
        // 숙이기 뼈대 타당성: 엉덩이 가운데가 어깨선보다 어깨너비 0.25 넘게 위면 사람 모양이 아니다(2026-11-12 재생 · 실제 로그: 뒷사람에게 넘어간 자리에 붙은
        //   쓰레기 뼈대 — 엉덩이가 어깨 위, 코가 엉덩이 아래 — 가 '코 아래 + 몸통 짧음'을 만족해 숙이기로 판정됐다. 재생 1P 성공 20개 중 13개, 실제 52개 중 6개가 가짜.
        //   진짜 숙이기는 깊게 숙여 어깨가 엉덩이 아래로 가도 −0.11까지만 내려갔다).
        public const double BowHip = -0.25;
        public const double CrocGap = 0.6, CrocDx = 0.5, CrocHigh = -0.15, CrocLow0 = 0.1, CrocLow1 = 1.15, ShutGap = 0.3, ShutDx = 0.35;

        public static BodyPoints Body(PoseLandmark[] lm, double ar)
        {
            if (lm == null) return null;
            double cx = (lm[L_SH].x + lm[R_SH].x) / 2, cy = (lm[L_SH].y + lm[R_SH].y) / 2, sw = Math.Abs(lm[L_SH].x - lm[R_SH].x);
            if (sw == 0) sw = 1e-3;
            var tor = Math.Max((lm[L_HIP].y + lm[R_HIP].y) / 2 - cy, 1e-3);
            P2 B(int k) => new P2((lm[k].x - cx) / sw, (lm[k].y - cy) * ar / sw);
            P2 T(int k) => new P2((lm[k].x - cx) / tor / ar, (lm[k].y - cy) / tor);
            var b = new BodyPoints { lw = B(L_WR), rw = B(R_WR), nose = B(NOSE), tl = T(L_WR), tr = T(R_WR) };
            b.hip = new P2(((lm[L_HIP].x + lm[R_HIP].x) / 2 - cx) / sw, ((lm[L_HIP].y + lm[R_HIP].y) / 2 - cy) * ar / sw);
            b.spread = b.lw.x - b.rw.x;
            b.lean = (cx - (lm[L_HIP].x + lm[R_HIP].x) / 2) / tor / ar;
            b.upper = (lm[NOSE].x - (lm[L_HIP].x + lm[R_HIP].x) / 2) / tor / ar;
            b.tilt = Math.Atan2((lm[L_EYE].y - lm[R_EYE].y) * ar, lm[L_EYE].x - lm[R_EYE].x) * 180 / Math.PI;
            b.torso = tor * ar / sw;
            return b;
        }

        static void Jaws(BodyPoints b, out P2 hi, out P2 lo, out double gap, out double dx)
        {
            hi = b.tl.y < b.tr.y ? b.tl : b.tr;
            lo = b.tl.y < b.tr.y ? b.tr : b.tl;
            gap = lo.y - hi.y;
            dx = Math.Abs(b.tl.x - b.tr.x);
        }

        // 악어박수 다문 입(벌린 입 뒤에만 쓴다)
        public static bool CrocShut(BodyPoints b) => CrocShut(b, MoveThresholds.Default);

        public static bool CrocShut(BodyPoints b, MoveThresholds t)
        {
            if (b == null) return false;
            Jaws(b, out _, out var lo, out var gap, out var dx);
            return gap < t.ShutGap && dx < t.ShutDx && lo.y > 0 && lo.y < t.CrocLow1;
        }

        // 장면 하나가 어느 동작인가. move = 최근 0.3초 두 손목 이동 중 큰 쪽(모르면 무한대). 악어박수는 '벌린 입'만 본다.
        public static void Frame(BodyPoints b, double move, bool[] hit) => Frame(b, move, hit, MoveThresholds.Default);

        public static void Frame(BodyPoints b, double move, bool[] hit, MoveThresholds t)
        {
            Array.Clear(hit, 0, hit.Length);
            if (b == null) return;
            P2 lw = b.lw, rw = b.rw, nose = b.nose;
            Jaws(b, out var hi, out var lo, out var gap, out var dx);
            bool Up(P2 a, P2 c) => a.y < t.UpHigh && Math.Abs(a.x) > t.UpOut && c.y > t.DownLow0 && c.y < t.DownLow1 && Math.Abs(c.x) > t.DownOut && Math.Sign(a.x) != Math.Sign(c.x);
            hit[(int)MoveKind.O] = lw.y < nose.y - t.OAbove && rw.y < nose.y - t.OAbove && move < t.OStill;
            hit[(int)MoveKind.Eagle] = b.spread > t.EagleSpread && lw.y < t.EagleLow && rw.y < t.EagleLow && move < t.EagleStill;
            hit[(int)MoveKind.Peek] = Math.Abs(lw.x) < t.PeekX && Math.Abs(rw.x) < t.PeekX && lw.y < t.PeekLow && rw.y < t.PeekLow
                && lw.y > nose.y - t.PeekAbove && rw.y > nose.y - t.PeekAbove && b.spread > 0 && move < t.PeekStill;
            hit[(int)MoveKind.DodgeLeft] = b.lean > t.Lean && b.torso >= t.BowTorso;
            hit[(int)MoveKind.DodgeRight] = b.lean < -t.Lean && b.torso >= t.BowTorso;
            hit[(int)MoveKind.Surprise] = move < t.UpStill && (Up(lw, rw) || Up(rw, lw));
            hit[(int)MoveKind.Bow] = nose.y > t.BowNose && b.torso < t.BowTorso && b.hip.y > t.BowHip;
            hit[(int)MoveKind.Croc] = gap > t.CrocGap && dx < t.CrocDx && hi.y < t.CrocHigh && lo.y > t.CrocLow0 && lo.y < t.CrocLow1;
        }

        // 이 장면이 그 동작에 얼마나 가까웠나: Frame의 조건을 하나씩 재서 가장 모자란 조건(악어박수는 벌린 입). 사람이 없으면 None.
        public static NearMiss Near(BodyPoints b, double move, MoveKind kind, MoveThresholds t)
        {
            var w = new NearMiss();
            if (b == null) return NearMiss.None;
            P2 lw = b.lw, rw = b.rw, nose = b.nose;
            switch (kind)
            {
                case MoveKind.O:
                    w.Need("OAbove", nose.y - lw.y, t.OAbove, true);
                    w.Need("OAbove", nose.y - rw.y, t.OAbove, true);
                    w.Need("OStill", move, t.OStill, false);
                    break;
                case MoveKind.Eagle:
                    w.Need("EagleSpread", b.spread, t.EagleSpread, true);
                    w.Need("EagleLow", lw.y, t.EagleLow, false);
                    w.Need("EagleLow", rw.y, t.EagleLow, false);
                    w.Need("EagleStill", move, t.EagleStill, false);
                    break;
                case MoveKind.Peek:
                    w.Need("PeekX", Math.Abs(lw.x), t.PeekX, false);
                    w.Need("PeekX", Math.Abs(rw.x), t.PeekX, false);
                    w.Need("PeekLow", lw.y, t.PeekLow, false);
                    w.Need("PeekLow", rw.y, t.PeekLow, false);
                    w.Need("PeekAbove", lw.y - nose.y, -t.PeekAbove, true);
                    w.Need("PeekAbove", rw.y - nose.y, -t.PeekAbove, true);
                    w.Need("PeekSpread", b.spread, 0, true);
                    w.Need("PeekStill", move, t.PeekStill, false);
                    break;
                case MoveKind.DodgeLeft:
                case MoveKind.DodgeRight:
                    w.Need("Lean", kind == MoveKind.DodgeLeft ? b.lean : -b.lean, t.Lean, true);
                    w.Need("BowTorso", b.torso, t.BowTorso, true);
                    break;
                case MoveKind.Surprise:
                    w = NearMiss.Better(NearUp(lw, rw, t), NearUp(rw, lw, t));
                    w.Need("UpStill", move, t.UpStill, false);
                    break;
                case MoveKind.Bow:
                    w.Need("BowNose", nose.y, t.BowNose, true);
                    w.Need("BowTorso", b.torso, t.BowTorso, false);
                    w.Need("BowHip", b.hip.y, t.BowHip, true);
                    break;
                case MoveKind.Croc:
                    Jaws(b, out var hi, out var lo, out var gap, out var dx);
                    w.Need("CrocGap", gap, t.CrocGap, true);
                    w.Need("CrocDx", dx, t.CrocDx, false);
                    w.Need("CrocHigh", hi.y, t.CrocHigh, false);
                    w.Need("CrocLow0", lo.y, t.CrocLow0, true);
                    w.Need("CrocLow1", lo.y, t.CrocLow1, false);
                    break;
            }
            return w;
        }

        // 상상도 못한 정체 한쪽(Frame의 Up): a 손은 위로 바깥, c 손은 아래로 반대쪽 바깥
        static NearMiss NearUp(P2 a, P2 c, MoveThresholds t)
        {
            var u = new NearMiss();
            u.Need("UpHigh", a.y, t.UpHigh, false);
            u.Need("UpOut", Math.Abs(a.x), t.UpOut, true);
            u.Need("DownLow0", c.y, t.DownLow0, true);
            u.Need("DownLow1", c.y, t.DownLow1, false);
            u.Need("DownOut", Math.Abs(c.x), t.DownOut, true);
            var side = Math.Min(Math.Abs(a.x), Math.Abs(c.x));
            u.Need("UpSide", Math.Sign(a.x) != Math.Sign(c.x) ? side : -side, 0, true);
            return u;
        }

        // ---- 탈출 X(escape.mjs) ----
        public const double EscapeCross = 0.05, EscapeGather = 0.25, EscapeGap = 0.15, EscapeEye = 0.32;

        // 두 검지와 두 눈 사이 평균 거리(어깨너비 단위). 눈 가리기는 검지가 눈 위라 작다.
        public static double IndexEyeGap(PoseLandmark[] lm, double ar)
        {
            var sw = Math.Abs(lm[L_SH].x - lm[R_SH].x);
            if (sw == 0) sw = 1e-3;
            double D(int a, int b) { double dx = lm[a].x - lm[b].x, dy = (lm[a].y - lm[b].y) * ar; return Math.Sqrt(dx * dx + dy * dy) / sw; }
            return (D(L_INDEX, L_EYE) + D(R_INDEX, R_EYE) + D(L_INDEX, R_EYE) + D(R_INDEX, L_EYE)) / 4;
        }

        // 두 손목이 팔꿈치보다 위 + (손목이 서로 반대편으로 엇갈림 또는 검지가 눈에서 떨어진 채 가운데에 모임)
        public static bool IsXFrame(PoseLandmark[] lm, double ar) => IsXFrame(lm, ar, MoveThresholds.Default);

        public static bool IsXFrame(PoseLandmark[] lm, double ar, MoveThresholds t)
        {
            if (lm == null) return false;
            double cx = (lm[L_SH].x + lm[R_SH].x) / 2, sw = Math.Abs(lm[L_SH].x - lm[R_SH].x);
            if (sw == 0) sw = 1e-3;
            double Bx(int k) => (lm[k].x - cx) / sw;
            if (!(lm[L_WR].y < lm[L_EL].y && lm[R_WR].y < lm[R_EL].y)) return false;
            var crossed = Bx(L_WR) < -t.EscapeCross && Bx(R_WR) > t.EscapeCross;
            // 손목이 엇갈렸으면 얼굴 앞(검지가 눈 가까이)이어도 X: 눈 가리기는 두 손이 제 쪽 눈 위라 엇갈리지 않는다.
            // 2026-11-05 경기에서 얼굴 높이로 한 X가 눈 가리기로 판정돼 탈출을 놓쳤다. 녹화 5개 탈출 요청 11/12 → 12/12, 눈 가리기 구간 X 켜짐 4.7% 그대로.
            if (crossed) return true;
            if (IndexEyeGap(lm, ar) <= t.EscapeEye) return false;
            var gathered = Math.Abs(Bx(L_WR)) < t.EscapeGather && Math.Abs(Bx(R_WR)) < t.EscapeGather && Math.Abs(Bx(L_WR) - Bx(R_WR)) < t.EscapeGap;
            return crossed || gathered;
        }

        // 탈출 X에 얼마나 가까웠나(IsXFrame 조건): 두 손목이 팔꿈치 위(어깨너비 단위) 그리고 (엇갈림 또는 눈에서 뗀 채 모음 중 더 가까운 쪽)
        public static NearMiss NearX(PoseLandmark[] lm, double ar, MoveThresholds t)
        {
            if (lm == null) return NearMiss.None;
            double cx = (lm[L_SH].x + lm[R_SH].x) / 2, sw = Math.Abs(lm[L_SH].x - lm[R_SH].x);
            if (sw == 0) sw = 1e-3;
            double Bx(int k) => (lm[k].x - cx) / sw;
            var up = new NearMiss();
            up.Need("EscapeWristUp", (lm[L_EL].y - lm[L_WR].y) * ar / sw, 0, true);
            up.Need("EscapeWristUp", (lm[R_EL].y - lm[R_WR].y) * ar / sw, 0, true);
            var crossed = new NearMiss();
            crossed.Need("EscapeCross", -Bx(L_WR), t.EscapeCross, true);
            crossed.Need("EscapeCross", Bx(R_WR), t.EscapeCross, true);
            var gathered = new NearMiss();
            gathered.Need("EscapeEye", IndexEyeGap(lm, ar), t.EscapeEye, true);
            gathered.Need("EscapeGather", Math.Abs(Bx(L_WR)), t.EscapeGather, false);
            gathered.Need("EscapeGather", Math.Abs(Bx(R_WR)), t.EscapeGather, false);
            gathered.Need("EscapeGap", Math.Abs(Bx(L_WR) - Bx(R_WR)), t.EscapeGap, false);
            return NearMiss.Worse(up, NearMiss.Better(crossed, gathered));
        }
    }

    // 한 사람 실시간 판정(moves.mjs moveJudge + escape.mjs escapeJudge). 장면마다 Step을 부르면 지금 켜진 동작을 돌려준다.
    public sealed class MoveJudge
    {
        struct Hist { public double t; public bool[] hit; public bool shut, wideL, wideR; }
        struct Pts { public double t; public P2 lw, rw; }
        readonly List<Hist> m_Hist = new();
        readonly List<Pts> m_Pts = new();
        readonly List<(double t, bool x)> m_X = new();
        readonly MoveThresholds m_T;
        double? m_T0, m_OpenT;
        bool m_Armed = true;
        double m_CrocUntil = double.NegativeInfinity, m_CrocT = double.NegativeInfinity;
        readonly List<(double t, double lean, double upper, double tilt)> m_Lean = new(); // 숙이지 않은 장면의 몸 · 윗몸 · 고개 기울기(피하기 평소 자세)
        readonly List<double> m_LeanSort = new();
        BodyPoints m_LastBody;
        PoseLandmark[] m_LastLm;
        double m_LastAr, m_LastMove = double.PositiveInfinity;

        public MoveJudge(MoveThresholds thresholds = null) => m_T = thresholds ?? MoveThresholds.Default;

        public MoveThresholds Thresholds => m_T;
        public readonly bool[] On = new bool[MoveRules.KindCount];
        /// <summary>최근 창(0.5초)에서 그 동작 장면의 비율(악어박수는 벌린 입). 기준(30%) 이상이면 켜진다 — 근접 점수용.</summary>
        public readonly double[] Share = new double[MoveRules.KindCount];
        public double EscapeShare { get; private set; }
        /// <summary>Advances only for a new open-close cycle, independently of the held detection flag.</summary>
        public long CrocSequence { get; private set; }
        public bool Escape { get; private set; }
        public bool Any { get; private set; }
        /// <summary>피하기 평소 자세: 1~20초 전 숙이지 않은 장면 몸 기울기 중앙값(모자라면 직전 값, 처음엔 0). 피하기 판정 · 근접 점수는 이만큼 뺀 기울기를 쓴다.</summary>
        public double LeanZero { get; private set; }
        /// <summary>윗몸 기울기(코 - 엉덩이 가운데)의 평소 자세. <see cref="LeanZero"/>와 같은 장면들의 중앙값.</summary>
        public double UpperZero { get; private set; }
        /// <summary>고개 기울기(두 눈 잇는 선, 도)의 평소 자세.</summary>
        public double TiltZero { get; private set; }
        /// <summary>피하기 요청 때만 쓰는 넓은 판정: 몸 기울기(Lean) · 윗몸 기울기(UpperLean) · 고개 기울기(HeadTilt) 중 하나가 최근 0.5초 중 30% 이상. On(노 젓기 멈춤)에는 안 들어간다.</summary>
        public bool DodgeLeftWide { get; private set; }
        public bool DodgeRightWide { get; private set; }

        // 마지막 장면이 그 동작에 얼마나 가까웠나(MoveRules.Near · NearX, 사람이 없으면 None)
        public NearMiss Near(MoveKind kind) => MoveRules.Near(m_LastBody, m_LastMove, kind, m_T);
        public NearMiss NearEscape() => MoveRules.NearX(m_LastLm, m_LastAr, m_T);

        public void Step(double t, PoseLandmark[] lm, double ar)
        {
            m_T0 ??= t;
            var ready = t - m_T0.Value >= m_T.WinMs * 0.8;
            // 탈출 X: 최근 0.5초 중 X 장면이 30% 이상
            m_X.Add((t, MoveRules.IsXFrame(lm, ar, m_T)));
            while (m_X.Count > 0 && m_X[0].t <= t - m_T.WinMs) m_X.RemoveAt(0);
            var xn = 0;
            foreach (var h in m_X) if (h.x) xn++;
            EscapeShare = xn / (double)m_X.Count;
            Escape = ready && EscapeShare >= m_T.Share;

            var b = MoveRules.Body(lm, ar);
            var move = double.PositiveInfinity;
            if (b != null)
            {
                m_Pts.Add(new Pts { t = t, lw = b.lw, rw = b.rw });
                while (m_Pts[0].t < t - m_T.StillMs) m_Pts.RemoveAt(0);
                // 최근 0.3초 안의 어느 장면과 비교해도 가장 많이 떨어진 거리
                if (m_Pts.Count > 1)
                {
                    move = double.NegativeInfinity;
                    foreach (var p in m_Pts)
                    {
                        double dl = Math.Sqrt((b.lw.x - p.lw.x) * (b.lw.x - p.lw.x) + (b.lw.y - p.lw.y) * (b.lw.y - p.lw.y));
                        double dr = Math.Sqrt((b.rw.x - p.rw.x) * (b.rw.x - p.rw.x) + (b.rw.y - p.rw.y) * (b.rw.y - p.rw.y));
                        move = Math.Max(move, Math.Max(dl, dr));
                    }
                }
                // 피하기는 그 사람 평소 자세(1~20초 전 기울기 중앙값)에서 기운 만큼 본다(MoveRules.Lean 주석)
                while (m_Lean.Count > 0 && m_Lean[0].t < t - MoveRules.LeanBaseFromMs) m_Lean.RemoveAt(0);
                m_LeanSort.Clear();
                foreach (var l in m_Lean) if (l.t <= t - MoveRules.LeanBaseToMs) m_LeanSort.Add(l.lean);
                if (m_LeanSort.Count >= MoveRules.LeanBaseMin)
                {
                    m_LeanSort.Sort(); LeanZero = m_LeanSort[m_LeanSort.Count / 2];
                    m_LeanSort.Clear();
                    foreach (var l in m_Lean) if (l.t <= t - MoveRules.LeanBaseToMs) m_LeanSort.Add(l.upper);
                    m_LeanSort.Sort(); UpperZero = m_LeanSort[m_LeanSort.Count / 2];
                    m_LeanSort.Clear();
                    foreach (var l in m_Lean) if (l.t <= t - MoveRules.LeanBaseToMs) m_LeanSort.Add(l.tilt);
                    m_LeanSort.Sort(); TiltZero = m_LeanSort[m_LeanSort.Count / 2];
                }
                if (b.torso >= m_T.BowTorso) m_Lean.Add((t, b.lean, b.upper, b.tilt));
                b.lean -= LeanZero;
                b.upper -= UpperZero;
                b.tilt -= TiltZero;
            }
            m_LastBody = b;
            m_LastLm = lm;
            m_LastAr = ar;
            m_LastMove = move;
            var hit = new bool[MoveRules.KindCount];
            MoveRules.Frame(b, move, hit, m_T);
            bool upright = b != null && b.torso >= m_T.BowTorso;
            m_Hist.Add(new Hist { t = t, hit = hit, shut = MoveRules.CrocShut(b, m_T),
                wideL = upright && (b.lean > m_T.Lean || b.upper > m_T.UpperLean || b.tilt > m_T.HeadTilt),
                wideR = upright && (b.lean < -m_T.Lean || b.upper < -m_T.UpperLean || b.tilt < -m_T.HeadTilt) });
            while (m_Hist[0].t <= t - m_T.WinMs) m_Hist.RemoveAt(0);
            for (var k = 0; k < MoveRules.KindCount; k++)
            {
                var n = 0;
                foreach (var h in m_Hist) if (h.hit[k]) n++;
                Share[k] = n / (double)m_Hist.Count;
                On[k] = k != (int)MoveKind.Croc && ready && Share[k] >= m_T.Share;
            }
            // 악어박수: 벌린 입이 최근 0.5초 중 30% 이상이 된 뒤 0.8초 안에 다문 입이 최근 0.2초 중 절반 이상이면 켜고 0.5초 유지.
            // 한 번 켠 뒤에는 벌린 입 판정이 꺼지거나 다문 입이 나와야 다음 박수를 본다. 다문 입으로 바로 준비하는 건 쉬지 않고 이어 치는 박수 때문이다
            // (11-19 경기: 0.85초 간격으로 치면 벌린 입 비율이 30% 아래로 안 내려가 4초 동안 박수 3번을 하나도 못 셈).
            // 직전 박수 뒤 0.8초 안의 박수는 다시 벌린 뒤 다문 장면이 있어야 센다 — 다시 벌린 첫 장면이 직전 박수의 다문 장면으로 한 번 더 세지 않게.
            var last = m_Hist[m_Hist.Count - 1];
            var open = ready && Share[(int)MoveKind.Croc] >= m_T.Share;
            if (open && m_Armed && last.hit[(int)MoveKind.Croc]) m_OpenT = t;
            if (!open || last.shut) m_Armed = true;
            int recent = 0, shut = 0, shutAfterOpen = 0;
            foreach (var h in m_Hist)
                if (h.t > t - MoveRules.CrocShutMs)
                {
                    recent++;
                    if (!h.shut) continue;
                    shut++;
                    if (m_OpenT != null && h.t > m_OpenT.Value) shutAfterOpen++;
                }
            var fresh = t - m_CrocT >= MoveRules.CrocSeqMs || shutAfterOpen > 0;
            if (m_OpenT != null && t - m_OpenT.Value < MoveRules.CrocSeqMs && shut >= recent / 2.0 && fresh)
            {
                m_CrocUntil = t + MoveRules.CrocHoldMs;
                m_CrocT = t;
                CrocSequence++;
                m_OpenT = null;
                m_Armed = false;
            }
            On[(int)MoveKind.Croc] = t < m_CrocUntil;
            int wl = 0, wr = 0;
            foreach (var h in m_Hist) { if (h.wideL) wl++; if (h.wideR) wr++; }
            DodgeLeftWide = ready && wl / (double)m_Hist.Count >= m_T.Share;
            DodgeRightWide = ready && wr / (double)m_Hist.Count >= m_T.Share;
            Any = Escape;
            foreach (var o in On) Any |= o;
        }
    }
}
