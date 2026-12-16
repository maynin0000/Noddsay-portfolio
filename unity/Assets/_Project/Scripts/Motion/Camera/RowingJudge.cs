// 노 젓기 판정(UnityEngine 없이) — 실험실 learn.mjs(frameFeatures · windowFeatures · predict · judgeProbs · liveJudge · quietWhileCommand)와
// 4명 인식 시험(people-test.mjs judgeRowing)의 실시간 흐름을 그대로 옮겼다. 모델은 train-model.mjs가 만든 rowing-model.json(랜덤포레스트).
// 흐름: 장면마다 몸 기준 손 위치(FrameFeatures) → 0.1초마다 최근 1.2초 움직임 특징 40개(WindowFeatures) → 숲 확률(직전과 6:4로 섞음)
//   → 거의 안 움직이면 · '안 함'이 1등이면 · 확률이 낮으면 안 함, 후진은 확률 0.8 + 2번 연속일 때만 → 명령 동작이 켜져 있으면 안 함.
using System;
using System.Collections.Generic;

namespace Noddsay.Motion
{
    public enum RowDir { None, Forward, Backward }

    // 한 장면 특징: 몸 기준(어깨 가운데 원점, 어깨너비 단위, y 위가 +, z 카메라에서 멀어지면 +) 두 손 가운데 · 왼손 · 오른손, 팔 길이, 자세 단서.
    public sealed class RowFrame
    {
        public double t;
        public double[] m = new double[3], lw = new double[3], rw = new double[3];
        public double am, al, ar;
        public double kd, kf, kv, sy;
    }

    public static class RowingFeatures
    {
        const int L_SH = 11, R_SH = 12, L_EL = 13, R_EL = 14, L_WR = 15, R_WR = 16, L_HIP = 23, R_HIP = 24, L_KNEE = 25, R_KNEE = 26;
        const double MIN_VIS = 0.2; // 느슨하게: 조금 흐릿해도 버리지 않는다
        public const int Count = 40;
        public const int SDY = 21, SDZ = 22, MX = 27; // 위아래 움직임 크기 · 앞뒤 움직임 크기(3D) · 평균 좌우 위치

        static double Hypot(double a, double b) => Math.Sqrt(a * a + b * b);

        // learn.mjs frameFeatures. 어깨나 손이 안 보이면 null.
        public static RowFrame Frame(double t, PoseLandmark[] lm, Joint3[] world)
        {
            if (lm == null) return null;
            PoseLandmark ls = lm[L_SH], rs = lm[R_SH];
            if (ls.visibility < MIN_VIS || rs.visibility < MIN_VIS) return null;
            double sw = Hypot(ls.x - rs.x, ls.y - rs.y);
            if (!(sw > 0.01)) return null;
            double ox = (ls.x + rs.x) / 2.0, oy = (ls.y + rs.y) / 2.0;
            Joint3 wl = world[L_SH], wr = world[R_SH];
            double dx = wl.x - wr.x, dy = wl.y - wr.y, dz = wl.z - wr.z;
            double wsw = Math.Sqrt(dx * dx + dy * dy + dz * dz), oz = (wl.z + wr.z) / 2.0;
            bool hasZ = wsw > 0.05;
            double[] Pt(int k)
            {
                var p = lm[k];
                if (p.visibility < MIN_VIS) return null;
                return new[] { (p.x - ox) / sw, (oy - p.y) / sw, hasZ ? (world[k].z - oz) / wsw : 0 };
            }
            double lsx = (ls.x - ox) / sw, lsy = (oy - ls.y) / sw, rsx = (rs.x - ox) / sw, rsy = (oy - rs.y) / sw;
            var lwp = Pt(L_WR) ?? Pt(L_EL);
            var rwp = Pt(R_WR) ?? Pt(R_EL); // 손목이 안 보이면 팔꿈치로 대신
            if (lwp == null && rwp == null) return null;
            lwp ??= rwp;
            rwp ??= lwp;
            var f = new RowFrame { t = t, lw = lwp, rw = rwp };
            for (var i = 0; i < 3; i++) f.m[i] = (lwp[i] + rwp[i]) / 2;
            f.al = Hypot(lwp[0] - lsx, lwp[1] - lsy);
            f.ar = Hypot(rwp[0] - rsx, rwp[1] - rsy);
            f.am = (f.al + f.ar) / 2;
            double kd = 0, kf = 0;
            var n = 0;
            foreach (var (h, k) in new[] { (L_HIP, L_KNEE), (R_HIP, R_KNEE) })
            {
                if (lm[k].visibility < 0.3) continue;
                kd += world[k].y - world[h].y;
                kf += world[k].z - world[h].z;
                n++;
            }
            f.kd = n > 0 ? kd / n : 0;
            f.kf = n > 0 ? kf / n : 0;
            f.kv = (lm[L_KNEE].visibility + lm[R_KNEE].visibility) / 2.0;
            f.sy = oy;
            return f;
        }

        static double Mean(IList<double> a)
        {
            double s = 0;
            foreach (var v in a) s += v;
            return s / a.Count;
        }

        static double Sd(IList<double> a)
        {
            var m = Mean(a);
            double s = 0;
            foreach (var v in a) s += (v - m) * (v - m);
            return Math.Sqrt(s / a.Count);
        }

        static double Corr(IList<double> a, IList<double> b)
        {
            double ma = Mean(a), mb = Mean(b), sab = 0, saa = 0, sbb = 0;
            for (var i = 0; i < a.Count; i++)
            {
                double da = a[i] - ma, db = b[i] - mb;
                sab += da * db;
                saa += da * da;
                sbb += db * db;
            }
            return saa > 1e-12 && sbb > 1e-12 ? sab / Math.Sqrt(saa * sbb) : 0;
        }

        // 가운데 차분 속도(초당)
        static double[] Vel(IList<double> s, IList<double> t)
        {
            var v = new double[Math.Max(0, s.Count - 2)];
            for (var i = 1; i < s.Count - 1; i++) v[i - 1] = (s[i + 1] - s[i - 1]) / Math.Max(1e-3, (t[i + 1] - t[i - 1]) / 1000);
            return v;
        }

        // 궤적이 도는 방향과 크기: 부호 있는 면적 ÷ (두 축 흔들림 크기), 한 바퀴 원이면 약 ±1
        static double Loop(IList<double> a, IList<double> b)
        {
            double ma = Mean(a), mb = Mean(b), area = 0;
            for (var i = 0; i < a.Count - 1; i++) area += ((a[i] - ma) * (b[i + 1] - mb) - (a[i + 1] - ma) * (b[i] - mb)) / 2;
            return area / (Math.Max(Sd(a), 0.02) * Math.Max(Sd(b), 0.02) * 2 * Math.PI);
        }

        static double[] Inner(double[] s)
        {
            var r = new double[Math.Max(0, s.Length - 2)];
            Array.Copy(s, 1, r, 0, r.Length);
            return r;
        }

        static double[] SmoothT(double[] a, double[] t, double half = 100)
        {
            var r = new double[a.Length];
            for (var i = 0; i < a.Length; i++)
            {
                double s = 0;
                var n = 0;
                for (var j = 0; j < a.Length; j++)
                    if (Math.Abs(t[j] - t[i]) <= half) { s += a[j]; n++; }
                r[i] = s / n;
            }
            return r;
        }

        static double Skew(double[] a)
        {
            double m = Mean(a), s = Sd(a);
            if (!(s > 1e-9)) return 0;
            double acc = 0;
            foreach (var v in a) acc += Math.Pow((v - m) / s, 3);
            return acc / a.Length;
        }

        static double PeakDown(double[] v)
        {
            double up = 0, dn = 0;
            foreach (var x in v) { up = Math.Max(up, x); dn = Math.Max(dn, -x); }
            return up + dn > 1e-9 ? (dn - up) / (dn + up) : 0;
        }

        // 창에 장면이 얼마나 있어야 판정하나. 예전에는 10개(FullFrames)만 봤는데, 2026-11-23 운영 경기에서 카메라 처리가 초당 7~8장으로 떨어지자
        // 1.2초 창에 8~9개뿐이라 네 자리 모두 판정을 건너뛰어 노 젓기가 최대 50초 멈췄다(초당 7장일 때 판정 꺼짐 71%).
        // 그래서 10개가 안 돼도 MinFrames개 이상이 MinSpanMs 넘게 퍼져 있으면 판정한다. 시간도 보는 건 막 다시 잡힌 짧은 장면 묶음을 빼려고.
        // 초당 14장 넘는 운영 경기 16판을 초당 7장으로 솎아 원래 판정과 비교: 전진 잡음 0 → 83%, 안 젓는데 전진 3.2%(솎기만 해도 생기는 시점 차이 포함),
        // 전진 → 후진 0.03%. 장면이 10개 이상인 창은 예전과 같다.
        public const int FullFrames = 10, MinFrames = 6;
        public const double MinSpanMs = 800;

        public static bool Enough(IList<RowFrame> ok) =>
            ok.Count >= FullFrames || (ok.Count >= MinFrames && ok[ok.Count - 1].t - ok[0].t >= MinSpanMs);

        // learn.mjs windowFeatures: 한 창(시간순 장면 특징)의 움직임 특징 40개. 장면이 모자라면(Enough) null.
        public static double[] Window(IList<RowFrame> ok)
        {
            if (!Enough(ok)) return null;
            var n = ok.Count;
            var t = new double[n];
            for (var i = 0; i < n; i++) t[i] = ok[i].t;
            double[] Col(Func<RowFrame, double> g)
            {
                var c = new double[n];
                for (var i = 0; i < n; i++) c[i] = g(ok[i]);
                return c;
            }
            var x = new List<double>(Count);
            var points = new (Func<RowFrame, double[]> p, Func<RowFrame, double> arm)[] { (f => f.m, f => f.am), (f => f.lw, f => f.al), (f => f.rw, f => f.ar) };
            foreach (var (p, arm) in points)
            {
                double[] X = Col(f => p(f)[0]), Y = Col(f => p(f)[1]), Z = Col(f => p(f)[2]), A = Col(arm);
                x.Add(Corr(Inner(Y), Vel(Z, t)));
                x.Add(Corr(Inner(Z), Vel(Y, t)));
                x.Add(Loop(Z, Y));
                x.Add(Loop(X, Y));
                x.Add(Loop(Z, X));
                x.Add(Corr(Inner(Y), Vel(A, t)));
                x.Add(Loop(A, Y));
            }
            double[] MX_ = Col(f => f.m[0]), MY = Col(f => f.m[1]), MZ = Col(f => f.m[2]), MA = Col(f => f.am);
            x.Add(Sd(MY)); x.Add(Sd(MZ)); x.Add(Sd(MX_)); x.Add(Sd(MA)); x.Add(Mean(MY)); x.Add(Mean(MZ)); x.Add(Mean(MX_));
            x.Add(Mean(Col(f => f.kd))); x.Add(Mean(Col(f => f.kf))); x.Add(Mean(Col(f => f.kv))); x.Add(Mean(Col(f => f.sy)));
            // 손 높이 속도 비대칭: 두 손(치우침 · 올라가는 시간 · 내려가는 쪽 최고속도), 왼손(같음), 오른손(치우침 · 올라가는 시간)
            var asym = new (Func<RowFrame, double[]> p, int kinds)[] { (f => f.m, 3), (f => f.lw, 3), (f => f.rw, 2) };
            foreach (var (p, kinds) in asym)
            {
                var v = Vel(SmoothT(Col(f => p(f)[1]), t), t);
                x.Add(Skew(v));
                var upN = 0;
                foreach (var s in v) if (s > 0) upN++;
                x.Add(upN / (double)Math.Max(1, v.Length));
                if (kinds == 3) x.Add(PeakDown(v));
            }
            return x.ToArray();
        }
    }

    // train-model.mjs가 만든 랜덤포레스트(전진/후진/안 함). learn.mjs predict(forest)와 같다.
    public sealed class RowingModel
    {
        sealed class Tree { public int[] f, l, r; public double[] th; public double[][] p; }
        readonly Tree[] m_Trees;
        readonly int[] m_Cols;
        public readonly string[] Classes;
        public int FwdIndex { get; }
        public int BackIndex { get; }
        public int NoneIndex { get; }

        RowingModel(string[] classes, int[] cols, Tree[] trees)
        {
            Classes = classes;
            m_Cols = cols;
            m_Trees = trees;
            FwdIndex = Array.IndexOf(classes, "fwd");
            BackIndex = Array.IndexOf(classes, "back");
            NoneIndex = Array.IndexOf(classes, "none");
        }

        public static RowingModel FromJson(string json)
        {
            var root = (Dictionary<string, object>)MiniJson.Parse(json);
            var model = root.TryGetValue("model", out var mo) ? (Dictionary<string, object>)mo : root;
            var classes = ((List<object>)model["classes"]).ConvertAll(o => (string)o).ToArray();
            var cols = model.TryGetValue("cols", out var co) && co != null ? ((List<object>)co).ConvertAll(o => (int)(double)o).ToArray() : null;
            var trees = ((List<object>)model["trees"]).ConvertAll(o =>
            {
                var d = (Dictionary<string, object>)o;
                int[] Ints(string k) => ((List<object>)d[k]).ConvertAll(v => (int)(double)v).ToArray();
                return new Tree
                {
                    f = Ints("f"), l = Ints("l"), r = Ints("r"),
                    th = ((List<object>)d["th"]).ConvertAll(v => (double)v).ToArray(),
                    p = ((List<object>)d["p"]).ConvertAll(v => v == null ? null : ((List<object>)v).ConvertAll(q => (double)q).ToArray()).ToArray(),
                };
            }).ToArray();
            return new RowingModel(classes, cols, trees);
        }

        // 클래스 순서(Classes)대로 확률
        public double[] Probs(double[] x)
        {
            if (m_Cols != null)
            {
                var sel = new double[m_Cols.Length];
                for (var j = 0; j < m_Cols.Length; j++) sel[j] = x[m_Cols[j]];
                x = sel;
            }
            var acc = new double[Classes.Length];
            foreach (var t in m_Trees)
            {
                var i = 0;
                while (t.f[i] >= 0) i = x[t.f[i]] <= t.th[i] ? t.l[i] : t.r[i];
                for (var c = 0; c < acc.Length; c++) acc[c] += t.p[i][c];
            }
            for (var c = 0; c < acc.Length; c++) acc[c] /= m_Trees.Length;
            return acc;
        }
    }

    // 한 사람(자리)의 실시간 노 젓기 판정. Step을 장면마다 부르면 0.1초마다 새로 판정하고 지금 결정을 돌려준다.
    public sealed class RowingLive
    {
        // 앞으로는 쉽게, 뒤로는 빡빡하게(앞으로 저었는데 뒤로 가는 게 가장 치명적, 뒤로가 덜 잡히는 건 괜찮음 — 2026-11-05 플레이 의견):
        //   앞으로 = 앞 확률 ≥ MinConf이고 뒤보다 높음(안 함이 더 높아도), 뒤로 = 세 가지 중 뒤가 가장 높고 ≥ BackConf가 BackNeed번 연속.
        //   예전(실험실 learn.mjs judgeProbs)은 앞 = 가장 높고 ≥ 0.6, 뒤 = 가장 높고 ≥ 0.8 두 번 연속이었다.
        //   2026-11-05 4인 경기(1280×720 초당 10장) 로그 확률로 다시 판정: 뒤로 판정 11.1 → 1.7%, 앞으로 젓다 뒤로 튐 58 → 8번,
        //   쉬다 젓기 시작 → 첫 판정 0.90 → 0.67초(초당 30장 판 0.51 → 0.41초). 녹화 5개(4명): 전진 맞음 76.5 → 79.5%(반대 0%),
        //   후진 맞음 49.5 → 21.0%(반대 3.2 → 4.9%), 안 젓는데 젓기 6.8 → 9.9%.
        public const double MinConf = 0.5, BackConf = 0.9;
        // 움직임 문턱: 최근 1.2초 손 위아래 움직임(SDY, 어깨너비 단위)이 이보다 커야 젓기로 본다(2026-11-04 실제 웹캠 시험).
        // 예전(실험실 learn.mjs)에는 SDY > 0.08 또는 3D 앞뒤(SDZ) > 0.04였는데, 가만히 있는 사람의 3D 깊이 짐작 떨림(SDY 0.03~0.06, SDZ 0.05~0.12)이
        // SDZ 쪽으로 문턱을 넘어 '앞으로'가 깜빡였다(가만히 3분 44초에 1P 노 34번). 직접 저을 때 SDY는 0.62~0.74.
        // 0.2로 내린 뒤 꼼수 시험(정석이 아닌 손 흔들기 · 한 손 · 손목 등, SDY 중간값 0.14)에서 '앞으로'가 7%였고 그 순간 SDY는 0.21~0.27이라 0.3으로 올렸다:
        // 꼼수 7 → 3%, 정석 앞으로 45%(그대로) · 뒤로 49 → 48%. 녹화 5개(4명): 전진 맞음 79.2 → 76.5%, 후진 49.3% 그대로, 안 젓는데 젓기 11.2 → 6.8%.
        public const double MinMoveSdy = 0.3;
        const int BackVotes = 3, BackNeed = 3;             // 최근 판정 3번(0.3초) 모두 후진이어야 후진
        const double KeepMs = 2500, WindowMs = 1200, StepMs = 100;

        readonly RowingModel m_Model;
        readonly List<RowFrame> m_Live = new();
        readonly Queue<RowDir> m_Recent = new();
        double[] m_Probs;
        double m_LastPred = -1e9;

        public RowDir Current { get; private set; } = RowDir.None;
        // 기록 · 조정용: 마지막 판정의 섞인 확률(앞 · 뒤 · 안 함, 없으면 -1)과 움직임 크기(손 위아래 SDY · 3D 앞뒤 SDZ, 어깨너비 단위, 없으면 -1)
        public double LastFwd { get; private set; } = -1;
        public double LastBack { get; private set; } = -1;
        public double LastNone { get; private set; } = -1;
        public double LastSdy { get; private set; } = -1;
        public double LastSdz { get; private set; } = -1;
        public bool Left { get; private set; } // 두 손이 본인 왼쪽(원본 영상 x+)에서 저었나 — 쪽은 자리로 정해서 게임에는 안 보낸다

        public RowingLive(RowingModel model) => m_Model = model;

        // lm · world = 이 장면 관절(사람이 없으면 null), busy = 이 사람 혼자 동작이나 팀 두 명 동작이 켜져 있음(그동안 안 함).
        public RowDir Step(double t, PoseLandmark[] lm, Joint3[] world, bool busy)
        {
            var f = lm != null ? RowingFeatures.Frame(t, lm, world) : null;
            if (f != null) m_Live.Add(f);
            while (m_Live.Count > 0 && m_Live[0].t < t - KeepMs) m_Live.RemoveAt(0);
            if (t - m_LastPred < StepMs) return Current;
            m_LastPred = t;
            var win = m_Live.FindAll(q => q.t > t - WindowMs);
            var x = RowingFeatures.Window(win);
            if (x == null)
            {
                LastFwd = LastBack = LastNone = LastSdy = LastSdz = -1;
                m_Probs = null;
                m_Recent.Clear();
                Current = RowDir.None;
                return Current;
            }
            var p = m_Model.Probs(x);
            if (m_Probs != null)
                for (var c = 0; c < p.Length; c++) p[c] = 0.6 * m_Probs[c] + 0.4 * p[c];
            m_Probs = p;
            LastFwd = p[m_Model.FwdIndex]; LastBack = p[m_Model.BackIndex]; LastNone = p[m_Model.NoneIndex];
            LastSdy = x[RowingFeatures.SDY]; LastSdz = x[RowingFeatures.SDZ];
            var d = Judge(p, x);
            m_Recent.Enqueue(d);
            if (m_Recent.Count > BackVotes) m_Recent.Dequeue();
            if (d == RowDir.Backward)
            {
                var b = 0;
                foreach (var r in m_Recent) if (r == RowDir.Backward) b++;
                if (b < BackNeed) d = RowDir.None;
            }
            if (busy && d != RowDir.None) d = RowDir.None; // 명령 동작 중에는 젓기로 안 본다
            Current = d;
            return Current;
        }

        // 앞으로 쉽게 · 뒤로 빡빡하게(MinConf 위 설명)
        RowDir Judge(double[] p, double[] x)
        {
            if (!(x[RowingFeatures.SDY] > MinMoveSdy)) return RowDir.None; // 손이 위아래로 거의 안 움직임
            double fwd = p[m_Model.FwdIndex], back = p[m_Model.BackIndex], none = p[m_Model.NoneIndex];
            var d = fwd >= MinConf && fwd >= back ? RowDir.Forward
                : back > fwd && back > none && back >= BackConf ? RowDir.Backward : RowDir.None;
            if (d != RowDir.None) Left = x[RowingFeatures.MX] > 0;
            return d;
        }
    }
}
