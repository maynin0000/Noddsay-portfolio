// 자리 거르기(UnityEngine 없이): 판정에 넣기 전에 자리마다 '플레이어로 볼 사람인가'를 정한다(2026-11-04 실제 웹캠 테스트).
//   · 뒷사람 · 사람 아닌 것: 빈 자리에 멀리 있는 다른 사람이나 화면 구석의 뭉개진 형체가 잡혀 노 젓기로 판정되며 배가 저절로 갔다
//     (뒷사람 어깨너비 화면의 1~5%, 플레이어는 7~14%. 혼자 잡힌 형체 하나가 110초 동안 1팀 노를 64번 저었다).
//     크기는 '거리 척도' = 화면 길이(가로 단위) ÷ 같은 관절의 3D 길이(미터, x·y만): 어깨 가운데~엉덩이 가운데 + 어깨 사이 + 엉덩이 사이.
//     숙이면 몸통이, 옆으로 돌면 어깨너비가 화면에서 줄지만 3D 길이도 같이 줄어서 카메라와의 거리만 남는다.
//     녹화 11개(4명 5 · 2인 6)에서 플레이어 최근 4초 중간값은 0.198 이상(한 사람 안에서는 1.1배 안팎).
//     C920 실측: 약 6m 뒤에 옆으로 앉은 사람 4초 중간값 0.10~0.13, 화면 구석 형체 0.017.
//     최근 4초 척도 중간값이 0.15보다 작으면(가로 화각 70도 웹캠에서 약 4.7m 밖. 90도 광각이면 3.6m라 이 값을 낮춰야 함) 뒷사람.
//     서 있는 다른 자리가 둘 이상이면 그 척도들의 중간값(짝수면 작은 쪽)의 절반보다 작아도 뒷사람.
//     가장 큰 한 명과 비교하면 한 사람이 카메라 앞으로 나올 때 나머지가 모두 뒷사람이 된다(녹화에서 플레이어끼리 최대 1.45배 차이).
//   · 서 있지 않음: 카메라 바로 앞 책상에 앉은 사람(1.5~2m)이 노 젓기로 판정되어 1팀 · 2팀 배가 갔다(76초에 노 100번 넘게).
//     앉으면 하체가 책상에 가려 엉덩이를 어깨 높이나 그 아래로 짐작한다. 화면 몸통 방향 = 엉덩이 → 어깨가 위쪽인 정도
//     (위 성분 ÷ 길이: 똑바로 서면 1, 옆으로 누우면 0, 거꾸로면 -1)가 최근 10초 동안 0.3을 넘은 적이 거의 없으면(90% 값 < 0.3) 플레이어로 보지 않는다.
//     앉은 두 사람은 장면 99% 값 0.19와 -0.33. 플레이어는 깊이 숙일 때 카메라가 높으면 잠깐 음수가 되므로(녹화 171517 4P)
//     '최근 10초 동안 서 있던 적이 있나'로 본다 — 숙이기 · 피하기는 몇 초라서 걸리지 않고, 계속 앉아 있는 사람만 걸린다.
//   · 앉은 다리: 카메라를 보고 똑바로 앉은 사람(약 3.5m, 상체만으로는 서 있는 플레이어와 같음)의 손 움직임이 노 젓기로 판정되어 40초에 1팀 노 21번.
//     3D 관절은 책상에 가린 다리도 앉은 모양(허벅지가 앞으로)으로 짐작한다: 앉은 4명은 무릎이 엉덩이보다 0.05~0.10m 아래 · 허벅지 59~75도,
//     녹화의 서 있는 플레이어는 0.25~0.40m · 2~10도(최근 10초 중간값 최악 0.17m · 37도). 최근 20초 중간값이 무릎 0.12m 미만이거나 허벅지 50도 넘으면 앉은 사람.
//     단 최근 3초가 확실히 선 다리(무릎 0.25m 넘게 아래 · 허벅지 30도 미만)면 바로 서 있는 것으로 본다(앉아 있다 일어선 사람이 오래 기다리지 않게).
//   · 너무 가까움: 엉덩이가 화면 아래로 벗어나면 숙이기 · 피하기 · 노 젓기 기준(몸통 길이)을 잴 수 없어 숙이기로 잘못 판정됐다.
//     엉덩이 가운데가 화면 밖(y > 1)인 채로 5초 넘으면 '자리 벗어남'(OutOfArea). 쪼그려 숙이면 엉덩이가 잠깐 화면 밖으로 나가서(녹화 4.2초) 길게 본다.
//   · 짧은 놓침(1초 미만)에는 기록을 지우지 않는다(다시 잡힌 직후 틀어진 관절 몇 장면으로 판정하지 않게). 처음 잡히거나 Reset 뒤 0.3초는 확인 중(뒷사람과 같이 거름).
// 거른 자리는 판정기에 사람 없음으로 넘긴다(그 자리 젓기 · 동작이 켜지지 않음).
using System;
using System.Collections.Generic;

namespace Noddsay.Motion
{
    public enum SeatVerdict { Empty, Player, Background, TooClose, NotStanding }

    public sealed class SeatGate
    {
        public const double SizeWindowMs = 4000, MinScale = 0.15, BackgroundRatio = 0.5;
        public const double UprightWindowMs = 10000, UprightPercentile = 0.9, MinUpright = 0.3;
        // 앉은 사람 거르기(서 있지 않음 · 앉은 다리)는 끈다(2026-11-04 사용자 결정: 4명이 플레이하면 뒤에 앉은 사람이 없고,
        // 뒤로 젓는 사람을 앉은 다리로 잘못 거르는 일이 젓는 시간의 17%까지 나왔다). 값은 계속 재서 로그 · 관절 보기에 남는다.
        public const bool FilterSeated = false;
        public const double LegWindowMs = 20000, LegQuickMs = 3000, SeatedKneeDrop = 0.12, SeatedThighDeg = 50, StandKneeDrop = 0.25, StandThighDeg = 30;
        public const double TooCloseMs = 5000, KeepWhileLostMs = 1000, SettleMs = 300;
        const double k_MinWorldLength = 0.05; // 3D 길이 합이 이보다 짧으면(뭉개진 관절) 그 장면 척도는 버린다
        const int L_SH = 11, R_SH = 12, L_HIP = 23, R_HIP = 24, L_KNEE = 25, R_KNEE = 26;

        readonly List<(double t, double scale, double upright, double knee, double thigh)>[] m_Win = new List<(double, double, double, double, double)>[MotionBrain.Seats];
        readonly double[] m_BelowSince = new double[MotionBrain.Seats];
        readonly double[] m_Since = new double[MotionBrain.Seats];     // 이 사람을 보기 시작한 시각(NaN = 없음)
        readonly double[] m_LastSeen = new double[MotionBrain.Seats];
        readonly bool[] m_Below = new bool[MotionBrain.Seats];
        readonly double[] m_Ref = new double[MotionBrain.Seats];
        readonly double[] m_Upright = new double[MotionBrain.Seats];
        readonly bool[] m_SeatedLegs = new bool[MotionBrain.Seats];
        readonly bool[] m_Redetected = new bool[MotionBrain.Seats];
        readonly double[] m_LastX = new double[MotionBrain.Seats];
        const double k_SameScale = 0.25, k_SameX = 0.06; // 다시 찾은 사람이 같은 사람인지: 척도 ±25%, 어깨 가운데 x ±0.06
        readonly List<double> m_Sort = new();
        public readonly SeatVerdict[] Verdict = new SeatVerdict[MotionBrain.Seats];

        public SeatGate()
        {
            for (var i = 0; i < MotionBrain.Seats; i++) { m_Win[i] = new List<(double, double, double, double, double)>(); Reset(i); }
        }

        // 그 칸 기록을 지운다(추적기가 그 칸 사람을 놓고 다시 찾을 때 — 다른 사람을 잡을 수 있어서).
        public void Reset(int tile)
        {
            m_Win[tile].Clear();
            m_Ref[tile] = m_Upright[tile] = 0;
            m_BelowSince[tile] = m_Since[tile] = m_LastSeen[tile] = double.NaN;
            m_Below[tile] = m_SeatedLegs[tile] = false;
        }

        // 추적기가 그 칸 사람을 놓고 다시 찾았다: 다음 장면 사람이 크기 · 위치가 다르면 기록을 지운다(같은 사람이면 이어 쓴다 —
        // 앉은 사람을 1초마다 다시 찾을 때 20초 다리 기록이 지워지면 짧은 기록의 흔들림으로 플레이어로 통과됐다).
        public void Redetected(int tile) => m_Redetected[tile] = true;

        // 최근 크기(거리 척도 4초 중간값). 사람이 없거나 잴 수 없으면 0.
        public double Size(int tile) => m_Ref[tile];

        // 최근 서 있는 정도(화면 몸통 방향의 10초 90% 값, 1 = 똑바로). 사람이 없으면 0.
        public double Upright(int tile) => m_Upright[tile];

        // 거리 척도 한 장면: 화면 길이(가로 단위, 세로는 ar로 맞춤) ÷ 3D 길이(미터). 잴 수 없으면 NaN.
        public static double ScaleOf(SeatPose s, double ar)
        {
            var l = s.landmarks;
            var w = s.world;
            double img = Len((l[L_SH].x + l[R_SH].x - l[L_HIP].x - l[R_HIP].x) / 2, (l[L_SH].y + l[R_SH].y - l[L_HIP].y - l[R_HIP].y) / 2 * ar)
                + Len(l[L_SH].x - l[R_SH].x, (l[L_SH].y - l[R_SH].y) * ar)
                + Len(l[L_HIP].x - l[R_HIP].x, (l[L_HIP].y - l[R_HIP].y) * ar);
            double world = Len((w[L_SH].x + w[R_SH].x - w[L_HIP].x - w[R_HIP].x) / 2, (w[L_SH].y + w[R_SH].y - w[L_HIP].y - w[R_HIP].y) / 2)
                + Len(w[L_SH].x - w[R_SH].x, w[L_SH].y - w[R_SH].y)
                + Len(w[L_HIP].x - w[R_HIP].x, w[L_HIP].y - w[R_HIP].y);
            return world < k_MinWorldLength ? double.NaN : img / world;
        }

        // 화면 몸통 방향 한 장면: 엉덩이 가운데 → 어깨 가운데 화살표의 위쪽 성분 ÷ 길이(가로 단위, 세로는 ar로 맞춤). 1 = 똑바로, -1 = 거꾸로.
        public static double UprightOf(SeatPose s, double ar)
        {
            var l = s.landmarks;
            double up = (l[L_HIP].y + l[R_HIP].y - l[L_SH].y - l[R_SH].y) / 2 * ar;
            double side = (l[L_SH].x + l[R_SH].x - l[L_HIP].x - l[R_HIP].x) / 2;
            var len = Len(up, side);
            return len > 1e-6 ? up / len : 0;
        }

        // 다리 한 장면(3D): 무릎 가운데가 엉덩이 가운데보다 아래인 거리(미터), 허벅지가 수직에서 앞뒤로 기운 각도(도).
        public static void LegOf(SeatPose s, out double kneeDrop, out double thighDeg)
        {
            var w = s.world;
            double hy = (w[L_HIP].y + w[R_HIP].y) / 2, hz = (w[L_HIP].z + w[R_HIP].z) / 2;
            double ky = (w[L_KNEE].y + w[R_KNEE].y) / 2, kz = (w[L_KNEE].z + w[R_KNEE].z) / 2;
            kneeDrop = ky - hy; // 3D y는 아래가 +
            thighDeg = Math.Atan2(Math.Abs(kz - hz), kneeDrop) * 180 / Math.PI;
        }

        static double Len(double x, double y) => Math.Sqrt(x * x + y * y);

        // 창 안 값(최근 sinceMs 이후, NaN 뺌)의 p 분위수. 값이 없으면 0. what: 0 척도, 1 서 있는 정도, 2 무릎, 3 허벅지
        double Percentile(List<(double t, double scale, double upright, double knee, double thigh)> q, double sinceMs, int what, double p)
        {
            m_Sort.Clear();
            foreach (var e in q)
            {
                if (e.t < sinceMs) continue;
                var v = what == 0 ? e.scale : what == 1 ? e.upright : what == 2 ? e.knee : e.thigh;
                if (!double.IsNaN(v)) m_Sort.Add(v);
            }
            if (m_Sort.Count == 0) return 0;
            m_Sort.Sort();
            return m_Sort[(int)Math.Floor((m_Sort.Count - 1) * p)];
        }

        // seats = 원본 영상 칸 순서(PoseTracker4.Seats), ar = 영상 세로/가로. 걸러진 자리는 output에 사람 없는 SeatPose를 넣는다.
        public void Apply(double tMs, SeatPose[] seats, double ar, SeatPose[] output, SeatPose empty)
        {
            for (var i = 0; i < MotionBrain.Seats; i++)
            {
                var s = seats[i];
                var q = m_Win[i];
                while (q.Count > 0 && q[0].t < tMs - LegWindowMs) q.RemoveAt(0);
                if (s == null || !s.present)
                {
                    // 1초 미만 놓침은 기록을 그대로 두고, 그보다 길면 다른 사람이 올 수 있으니 지운다
                    if (double.IsNaN(m_LastSeen[i]) || tMs - m_LastSeen[i] >= KeepWhileLostMs) Reset(i);
                    continue;
                }
                var scale = ScaleOf(s, ar);
                var x = (s.landmarks[L_SH].x + s.landmarks[R_SH].x) / 2;
                if (m_Redetected[i])
                {
                    m_Redetected[i] = false;
                    var same = m_Ref[i] > 0 && !double.IsNaN(scale) && Math.Abs(scale / m_Ref[i] - 1) < k_SameScale && Math.Abs(x - m_LastX[i]) < k_SameX;
                    if (!same) Reset(i);
                }
                if (double.IsNaN(m_Since[i])) m_Since[i] = tMs;
                m_LastSeen[i] = tMs;
                m_LastX[i] = x;
                LegOf(s, out var knee, out var thigh);
                q.Add((tMs, scale, UprightOf(s, ar), knee, thigh));
                m_Ref[i] = Percentile(q, tMs - SizeWindowMs, 0, 0.5);
                m_Upright[i] = Percentile(q, tMs - UprightWindowMs, 1, UprightPercentile);
                var seated = Percentile(q, double.NegativeInfinity, 2, 0.5) < SeatedKneeDrop || Percentile(q, double.NegativeInfinity, 3, 0.5) > SeatedThighDeg;
                var standingNow = Percentile(q, tMs - LegQuickMs, 2, 0.5) > StandKneeDrop && Percentile(q, tMs - LegQuickMs, 3, 0.5) < StandThighDeg;
                m_SeatedLegs[i] = seated && !standingNow;
                var lm = s.landmarks;
                m_Below[i] = (lm[L_HIP].y + lm[R_HIP].y) / 2 > 1;
                if (m_Below[i]) { if (double.IsNaN(m_BelowSince[i])) m_BelowSince[i] = tMs; }
                else m_BelowSince[i] = double.NaN;
            }
            for (var i = 0; i < MotionBrain.Seats; i++)
            {
                var s = seats[i];
                if (s == null || !s.present) { Verdict[i] = SeatVerdict.Empty; output[i] = empty; continue; }
                // 비교 기준: 엉덩이가 화면 안이고 서 있는 다른 자리들의 척도 중간값(둘 이상일 때만)
                m_Sort.Clear();
                for (var j = 0; j < MotionBrain.Seats; j++)
                    if (j != i && m_Ref[j] > 0 && !m_Below[j] && (!FilterSeated || (m_Upright[j] >= MinUpright && !m_SeatedLegs[j]))) m_Sort.Add(m_Ref[j]);
                double reference = 0;
                if (m_Sort.Count >= 2) { m_Sort.Sort(); reference = m_Sort[(m_Sort.Count - 1) / 2]; }
                var settling = tMs - m_Since[i] < SettleMs;
                var tooClose = !double.IsNaN(m_BelowSince[i]) && tMs - m_BelowSince[i] >= TooCloseMs;
                var background = settling || m_Ref[i] < MinScale || m_Ref[i] < BackgroundRatio * reference;
                var notStanding = FilterSeated && (m_Upright[i] < MinUpright || m_SeatedLegs[i]);
                Verdict[i] = tooClose ? SeatVerdict.TooClose : notStanding ? SeatVerdict.NotStanding : background ? SeatVerdict.Background : SeatVerdict.Player;
                output[i] = Verdict[i] == SeatVerdict.Player ? s : empty;
            }
        }
    }
}
