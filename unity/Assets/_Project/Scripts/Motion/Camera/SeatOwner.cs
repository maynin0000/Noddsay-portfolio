// 자리 주인 고정 추적(S15P31A206-268, UnityEngine 없이 — Unity 밖 시험 프로그램에서도 같은 파일로 돌린다).
// 예전 추적은 매 장면 '이 칸 영역에 사람이 있나'(사람 확률 · 칸 몫)만 봤다. 그래서 플레이어가 숙이는 순간 바로 뒤에 붙어 선 사람이
// 영역 안에서 더 사람처럼 보이면 관절이 그 사람에게 넘어가고, 다음 장면 영역도 그 사람을 따라가 그대로 붙었다(11-11 현장).
// 이제는 칸마다 '자리 주인'을 기억하고 매 장면 '이 사람이 그 주인인가'를 본다.
//   등록: 출발 전 연결 확인에서 O를 성공한 순간 그 사람(최근 0.6초 관찰)을 주인으로. 경기 중 O(퀴즈)도 같은 사람이면 기록을 새로 고친다.
//   검사(따라가는 중):
//     ① 옷 색 — 똑바로 서서 고개를 든 사람인데 몸통에 주인 옷 색이 35%도 안 보이면(색 분포 겹침) 주인이 아니다 → 바로 거절.
//        (11-11 시험 녹화에 관절을 겹쳐 보니, 주인이 숙이는 순간 바로 뒤에 선 사람에게 관절이 붙는 일이 자리마다 되풀이됐고
//         그때 옷 색 경보가 울렸다. 숙여서 고개가 어깨선 아래로 내려간 주인은 색을 보지 않으므로 이 판정에 걸리지 않는다.)
//        손이 몸통 일부를 가려도 나머지에 주인 색이 보이면 괜찮다. 겉옷을 벗으면 거절되지만 3초 뒤 교대 대기에서 같은 자리에 1초 서 있으면 다시 주인.
//     ② 자리가 뚝 바뀜 — 어깨 가운데 가로 위치가 한 장면 사이에 0.08 + 초당 0.6보다 멀리 → 0.4초 보류(판정에서 뺌) 뒤
//        주인 색이 보이면 자리(어깨 가운데)가 같을 때, 색을 못 재면 자리와 거리 척도(±25%)가 같을 때 같은 사람, 아니면 거절.
//     (엉덩이 · 세로 위치 · 거리 척도는 한 장면 판정에 쓰지 않는다 — 엉덩이가 화면 끝에 걸리거나 숙이면 크게 흔들린다)
//   거절하면 그 장면은 판정에 넣지 않고, 추적기가 같은 장면에서 사람 찾기 후보를 더 봐서 주인을 바로 되찾는다(PoseTracker4).
//   다시 찾기: 놓친 동안에는 주인과 맞는 사람(자리 · 척도 · 색)만 받는다(다른 사람은 대신 잡지 않고 비워 둠).
//   교대: 주인이 3초 넘게 안 보이면 '넘겨받기 가능'. 그동안은 예전처럼 누구든 판정에 넣고(새 사람이 O를 할 수 있게),
//         주인을 마지막으로 본 위치 근처(가로 ±0.12, 주인보다 멀지 않음)에 똑바로 1초 선 사람이나 O를 한 사람을 새 주인으로.
//         원래 주인은 10초 기억해 그 안에 돌아오면 원래 주인으로 되돌린다.
// 값은 2026-11-11 정하고 11-06 녹화(두 사람 플레이)로 한 번 맞춘 것이다. 실사용 시험 녹화로 더 맞춘다. 판단마다 OWN 로그 줄(CameraMotionSource).
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Noddsay.Motion
{
    public sealed class SeatOwner
    {
        public enum State { None, Tracking, Holding, Searching, Open }
        public enum Decision { Accept, Hold, Reject }

        // 한 장면에서 잰 사람 하나(관절 찾기 결과)
        public struct Obs
        {
            public double X;            // 어깨 가운데 가로 위치(원본 영상 비율) — 자리 판단에 쓴다
            public double HipX, HipY;   // 엉덩이 가운데(원본 영상 비율, y 아래) — 사람 찾기 후보와 맞춰 보는 데만 쓴다
            public double Scale;        // 거리 척도(SeatGate.ScaleOf, 숙여도 거의 그대로 · 멀수록 작음), NaN = 못 잼
            public double Torso;        // 화면 몸통 길이(어깨 가운데 ~ 엉덩이 가운데, 가로 단위), 0 = 못 잼
            public double Shoulder;     // 화면 어깨너비(가로 단위), 0 = 못 잼
            public double Upright;      // 화면 몸통 방향(SeatGate.UprightOf, 1 = 똑바로)
            public bool HeadDown;       // 코가 어깨선 아래(카메라 쪽으로 숙여 머리가 가슴을 가림) — 이때는 옷 색을 안 본다
            public double Top;          // 얼굴 점(코 · 눈 · 귀) 가운데 가장 높은 곳의 y(원본 영상 비율, 아래로 증가), NaN = 못 잼 — 박스 규칙
            public double Head;         // 머리 높이: 어깨 가운데 y − 코 y(세로 비율), 서 있을 때 양수
            public float[] Color;       // 몸통 색 분포(Histogram), 못 재면 null
        }

        // ---- 기준값 ----
        public const double MoveBase = 0.08, MoveSpeed = 0.6;  // 따라가는 중 어깨 가운데가 움직일 수 있는 거리: 0.08 + 초당 0.6(화면 가로 비율, 최대 1초분)
        public const double ColorFoundMin = 0.45;              // 놓쳤다 다시 찾은 사람을 주인으로 받을 때는 더 엄격하게(11-11: 어두운 옷끼리 0.40이 나와 뒷사람을 주인으로 되찾았다)
        public const double ColorShareMin = 0.35;              // 몸통 색 분포에서 주인 색과 겹치는 비율이 이보다 작으면 주인 색이 안 보임(11-11 녹화: 다른 사람 90%가 0.27 아래, 같은 사람 90%가 0.45 위)
        public const double ColorValidTorso = 0.6, ColorValidUpright = 0.5; // 몸통이 등록 때 길이의 60% 이상이고 서 있을 때만 색을 본다(깊이 숙이면 몸통이 납작)
        public const double ColorRate = 0.05;                  // 통과 장면마다 주인 색을 5%씩 새 색 쪽으로(조명 변화)
        public const double PlaceX = 0.08, PlaceScale = 0.25;  // 같은 자리: 어깨 가운데 ±0.08, 거리 척도 ±25%(보류 동안 중간값 · 주인 기준 — 숙이면 척도가 크게 흔들림)
        public const double SearchSpeed = 0.3, SearchMax = 0.25, SearchScale = 0.20; // 놓쳤다 다시 찾은 사람: 0.08 + 초당 0.3(최대 0.25), 척도 ±20%
        public const double HoldMs = 400;                      // 보류 길이(그동안 판정에 안 넣음)
        // 교대: 주인이 3초 넘게 안 보이면 '교대 대기'. 그동안 다른 사람의 관절은 판정에 넘기지 않고(O 요청이 열렸을 때만 넘김), 새 주인은
        //   ① O를 한 사람(즉시) ② 주인이 서 있던 자리(가로 ±0.12, 주인보다 멀지 않음 0.92배 이상)에 똑바로 1초 서 있고 그 자리에 열린 요청이 없을 때(AutoAdopt).
        //   바로 뒤 방해자는 주인보다 멀어(0.84~0.90배) ②에 걸리지 않는다. 원래 주인은 10초 기억해 돌아오면 되돌린다.
        public const double OpenAfterMs = 3000, AdoptStandMs = 1000, AdoptX = 0.12, AdoptScale = 0.92, PrevKeepMs = 10000;
        public const double RejectKeepMs = 3000, RejectNear = 0.02; // 거절한 사람 엉덩이 위치를 3초 기억(±0.02 — 바로 뒤 사람과 주인 엉덩이가 0.02~0.05 차이라 넓히면 주인도 막힘)
        // 박스 규칙: 주인이 서 있을 때의 얼굴 꼭대기와 엉덩이 높이를 박스로 기억한다. 얼굴이 박스 위 변보다 머리 높이의 0.75배 넘게 위에 있고 '동시에' 엉덩이도
        //   서 있던 엉덩이보다 0.03 넘게 위에 있으면 더 멀리 선 키 큰 사람이다(사람은 제 키보다 커질 수 없고, 멀어지면 엉덩이가 올라간다).
        //   11-12 녹화 1P: 숙이는 순간 뼈대가 바로 뒤 키 큰 사람으로 넘어갔는데(얼굴이 머리 1.5개 위 · 엉덩이 0.11 위) 위치 연속성은 통과했고 색 경보는 0.4초 뒤에야 울렸다.
        //   카메라 쪽으로 걸어온 주인은 얼굴이 올라가도 엉덩이가 내려오고, 쪼그려 앉았다 일어난 주인은 서 있던 기준 그대로라 걸리지 않는다.
        //   박스는 엉덩이~얼굴 꼭대기 높이가 기준의 ±10% 안인(같은 자세 — 거리는 달라도 됨) 서 있는 장면마다 20%씩 따라간다. 걸어가는 주인은 따라가고,
        //   쪼그려 앉기 · 반쯤 숙임은 비율이 달라 안 따라간다(그 자세가 기준이 되면 일어서는 주인이 박스 위로 보인다). O로 새 주인을 등록할 때까지 유지한다.
        //   박스 위로 나간 사람은 자동 교대도 안 된다(키 큰 교대 선수는 O로). 놓쳤다 찾을 때는 옷 색이 확실한(0.5 이상) 사람이 2초 동안 계속 보이면 박스 위라도 받고
        //   그 자리에 박스를 새로 잡는다(기준이 망가졌을 때의 탈출구 — 11-12 1P 197.6초: 뒷사람 뼈대의 몸통 자리에 숙인 주인의 후드가 비쳐 색 0.56이 나왔는데 1초 안에 사라졌다).
        public const double BoxMargin = 0.75, BoxHipUp = 0.03, BoxSameHeight = 0.1, BoxSureColor = 0.5, BoxHatchMs = 2000;
        public const double AdoptScaleMax = 1.25; // 자동 교대 거리 척도 상한(11-12 3P 192초: 화면 밖으로 흘러간 3.5배짜리 가짜 뼈대가 자리에 서 있다고 등록됐다)
        public const double StandUpright = 0.7;                // 기준(척도 · 몸통 길이 · 색)을 새로 고치는 똑바로 선 장면
        public const double TorsoHealRate = 0.02, TorsoJumpMax = 1.3; // 몸통 길이 기준: 머리 들고 똑바로 선데 몸통만 짧은 장면은 2%씩 내려 잡음(부풀어 굳지 않게) · 한 장면에 30% 넘게 긴 값은 30%까지만
        const double RegisterWindowMs = 600;
        const int ScaleWindow = 40, RecentMax = 24;

        sealed class Profile
        {
            public float[] Color;
            public double X, HipX, HipY, RefScale = double.NaN, RefTorso, Top = double.NaN, Head, BoxHip; // Top · Head · BoxHip: 서 있을 때 얼굴 꼭대기 y · 머리 높이 · 엉덩이 y(박스 규칙)
            public readonly List<double> Scales = new();
        }

        sealed class SeatData
        {
            public State State;
            public Profile Owner, Prev;
            public double PrevUntil = double.NegativeInfinity;
            public Obs Last;
            public double LastT = double.NaN;      // 주인으로 통과한 마지막 장면 시각
            public int AlarmRun;                   // 옷 색 경보가 연속으로 울린 장면 수(2장면이어야 거절 — 한 장면짜리 잘못 거절을 막는다)
            public double MissNoteT = double.NegativeInfinity;
            public double HoldStart;
            public readonly List<Obs> HoldObs = new();
            public double AdoptSince = double.NaN, AdoptAt;
            public double HatchSince = double.NaN;  // 박스 위인데 옷 색이 확실한 사람이 보이기 시작한 시각(2초 이어지면 받는다)
            public readonly List<(double t, Obs o)> Recent = new();
            public readonly List<(double until, double x, double y)> Rejected = new();
        }

        readonly SeatData[] m_Seats;
        public bool Enabled = true;
        public bool AutoAdopt = true;           // 교대 대기에서 주인 자리에 1초 서 있으면 새 주인으로(열린 요청이 없을 때만 — 추적 실패와 교대를 섞지 않게)
        public readonly bool[] HasRequest = new bool[4]; // 그 자리에 열린 요청이 있나(있는 동안은 자동 교대 안 함)
        // 그 자리가 피하기 중인가(PoseTracker4.Wide와 같음): 옆으로 기울어 어깨가 빨리 움직여도 보류(move)하지 않고, 주인 기준(위치 · 몸통 · 색)도 옮기지 않는다.
        //   옷 색 · 키(박스) 검사는 그대로(다른 사람으로 넘어간 것은 여전히 거른다). 2026-11-22 시험: 피하다 2P가 HOLD move → REJECT place로 빠졌다.
        public readonly bool[] Leaning = new bool[4];
        // 교대 대기에서 다른 사람의 관절을 판정에 넘겨도 되는 자리(그 자리에 O 요청이 열려 있을 때만 — 새 사람이 O로 등록할 수 있게). 아니면 판정에 안 넘긴다
        // (11-11 녹화: 교대 대기 5초 동안 뒷사람 관절이 그대로 판정에 들어갔다).
        public readonly bool[] AllowCandidate = new bool[4];
        public bool PositionBlacklist = false;  // 거절한 위치를 3초 동안 사람 찾기에서 건너뛰기(11-11 검토로 끔: 앞뒤 사람 위치가 겹쳐 주인 복귀 경로를 막음)

        public SeatOwner(int seats = 4)
        {
            m_Seats = new SeatData[seats];
            for (var i = 0; i < seats; i++) m_Seats[i] = new SeatData();
        }

        public State StateOf(int seat) => Enabled ? m_Seats[seat].State : State.None;

        // 주인이 정해져 있고 그 사람을 따라가거나 찾는 중(교대 대기 · 없음 제외): 사람 찾기 · 칸 겹침 · 뒷사람 다시 찾기를 주인 기준으로 한다.
        public bool Guarding(int seat)
        {
            var s = StateOf(seat);
            return s == State.Tracking || s == State.Holding || s == State.Searching;
        }

        // 주인을 마지막으로 본 엉덩이 위치(원본 영상 비율). 주인이 없으면 false.
        public bool TryOwnerHip(int seat, out double x, out double y)
        {
            var p = m_Seats[seat].Owner;
            x = p?.HipX ?? 0;
            y = p?.HipY ?? 0;
            return Enabled && p != null;
        }

        // 주인 몸통 색 분포(확인 · 관절 보기용), 없으면 null
        public float[] OwnerColor(int seat) => m_Seats[seat].Owner?.Color;

        // 이 사람의 몸통 색에 주인 옷 색이 보이나: true · false, 잴 수 없으면(색 없음 · 숙임 · 주인 색 없음) null
        public bool? ColorMatch(int seat, Obs o) => ColorMatchOf(m_Seats[seat].Owner, o);

        static bool? ColorMatchOf(Profile p, Obs o)
        {
            if (p?.Color == null || o.Color == null || !ColorValid(p, o)) return null;
            return ColorShare(p.Color, o.Color) >= ColorShareMin;
        }

        // 똑바로 서서 고개를 들고 몸통이 등록 때 길이의 80% 이상(숙이지 않음)
        public bool IsStable(int seat, Obs o)
        {
            var p = m_Seats[seat].Owner;
            return !o.HeadDown && o.Upright >= StandUpright && (p == null || p.RefTorso <= 0 || o.Torso >= 0.8 * p.RefTorso);
        }

        // 최근 3초 안에 거절한 사람 위치인가(사람 찾기에서 다시 고르지 않게)
        public bool IsRejected(int seat, double x, double y, double t)
        {
            if (!PositionBlacklist) return false;
            foreach (var r in m_Seats[seat].Rejected)
                if (r.until > t && Math.Abs(r.x - x) <= RejectNear && Math.Abs(r.y - y) <= RejectNear) return true;
            return false;
        }

        public void Clear()
        {
            for (var i = 0; i < m_Seats.Length; i++) Clear(i);
        }

        public void Clear(int seat)
        {
            var s = m_Seats[seat];
            s.State = State.None;
            s.Owner = s.Prev = null;
            s.PrevUntil = double.NegativeInfinity;
            s.LastT = s.AdoptSince = s.HatchSince = double.NaN;
            s.HoldObs.Clear();
            s.Rejected.Clear();
        }

        // 주인 등록(O 성공 등): 최근 0.6초에 잰 사람으로. 주인이 있던 자리면 원래 주인을 10초 기억한다. 로그 줄(없으면 null)
        public string Register(int seat, double t, string why)
        {
            var s = m_Seats[seat];
            if (!Enabled) return null;
            var recent = new List<Obs>();
            foreach (var (rt, o) in s.Recent)
                if (t - rt <= RegisterWindowMs) recent.Add(o);
            if (recent.Count == 0) return null;
            var last = recent[recent.Count - 1];
            var p = new Profile { X = last.X, HipX = last.HipX, HipY = last.HipY };
            var colors = new List<float[]>();
            var torso = new List<double>();
            var tops = new List<double>();
            var heads = new List<double>();
            var hips = new List<double>();
            foreach (var o in recent)
            {
                if (!double.IsNaN(o.Scale)) p.Scales.Add(o.Scale);
                if (o.Torso > 0) torso.Add(o.Torso);
                if (o.Color != null) colors.Add(o.Color);
                if (!double.IsNaN(o.Top) && o.Head > 0 && !o.HeadDown && o.Upright >= StandUpright) { tops.Add(o.Top); heads.Add(o.Head); hips.Add(o.HipY); } // 박스: 서서 고개 든 장면만
            }
            p.RefScale = Median(p.Scales);
            p.RefTorso = torso.Count > 0 ? Median(torso) : 0;
            if (tops.Count > 0) { p.Top = Median(tops); p.Head = Median(heads); p.BoxHip = Median(hips); }
            p.Color = Mean(colors);
            // 주인이 있는 자리(따라가는 중 · 찾는 중)에서 다른 사람의 O는 무시한다. 새 주인은 교대 대기(주인이 8초 넘게 없음)에서만.
            var kind = s.State == State.None ? "REG" : SameAsOwner(s, p) ? "REFRESH" : s.State == State.Open ? "ADOPT" : "IGNORE";
            if (kind == "IGNORE") return Note(kind, why, last, s.Owner);
            if (kind == "ADOPT") { s.Prev = s.Owner; s.PrevUntil = t + PrevKeepMs; }
            s.Owner = p;
            s.State = State.Tracking;
            s.Last = last;
            s.LastT = t;
            s.HoldObs.Clear();
            s.AdoptSince = double.NaN;
            return Note(kind, why, last, p);
        }

        // 사람이 안 잡힌 장면(사람 찾기 실패 · 사람 확률 낮음 등). 주인이 3초 넘게 안 보이면 교대 대기로. 로그 줄(없으면 null)
        public string Missing(int seat, double t)
        {
            var s = m_Seats[seat];
            if (!Enabled || s.State == State.None || s.State == State.Open) return null;
            s.State = State.Searching;
            s.HoldObs.Clear();
            return OpenIfLong(s, t);
        }

        // 사람이 잡힌 장면 하나를 검사한다. note = 로그 줄(상태가 바뀌었을 때만, 없으면 null).
        // apply = false면 상태를 바꾸지 않고 판단만 한다(같은 장면의 가림 · 무가림 결과를 후보로 견줄 때 — 고른 뒤 apply = true로 한 번만 갱신).
        public Decision Check(int seat, Obs o, double t, out string note, bool apply = true)
        {
            note = null;
            var s = m_Seats[seat];
            if (Enabled && s.State != State.None && OffPicture(o)) // 몸이 화면 밖으로 흘러간 뼈대(관절 찾기가 빈 곳을 따라감): 사람이 안 보인 것으로
            {
                if (apply) note = Missing(seat, t);
                return Decision.Reject;
            }
            if (apply)
            {
                s.Recent.Add((t, o));
                if (s.Recent.Count > RecentMax) s.Recent.RemoveAt(0);
                s.Rejected.RemoveAll(r => r.until <= t);
            }
            if (!Enabled || s.State == State.None) return Decision.Accept;

            switch (s.State)
            {
                case State.Tracking:
                {
                    if (AboveBox(s.Owner, o)) // 얼굴도 엉덩이도 주인이 서 있던 때보다 위: 더 멀리 선 키 큰 사람 — 색을 기다리지 않고 그 장면에 거절
                    {
                        if (apply) { s.State = State.Searching; s.AlarmRun = 0; s.Rejected.Add((t + RejectKeepMs, o.HipX, o.HipY)); note = Note("REJECT", "box", o, s.Owner); }
                        return Decision.Reject;
                    }
                    if (ColorAlarmed(s.Owner, o)) // 서서 고개를 든 사람인데 주인 옷 색이 안 보임: 2장면 연속이면 주인이 아니다(첫 장면은 판정에서만 뺀다)
                    {
                        if (s.AlarmRun + 1 >= 2)
                        {
                            if (apply) { s.State = State.Searching; s.AlarmRun = 0; s.Rejected.Add((t + RejectKeepMs, o.HipX, o.HipY)); note = Note("REJECT", "color", o, s.Owner); }
                            return Decision.Reject;
                        }
                        if (apply) s.AlarmRun++;
                        return Decision.Hold;
                    }
                    if (apply && ColorMatchOf(s.Owner, o) == true) s.AlarmRun = 0; // 색을 잰 장면에서 주인 색이 보였을 때만 경보 횟수를 지운다(색은 두 장면에 한 번 잰다)
                    if (Leaning[seat]) { if (apply) { s.Last = o; s.LastT = t; } return Decision.Accept; }
                    var move = Math.Abs(o.X - s.Last.X) > MoveBase + MoveSpeed * Math.Min(Math.Max(t - s.LastT, 0), 1000) / 1000;
                    if (move)
                    {
                        if (apply) { s.State = State.Holding; s.HoldStart = t; s.HoldObs.Clear(); s.HoldObs.Add(o); note = Note("HOLD", "move", o, s.Owner); }
                        return Decision.Hold;
                    }
                    if (apply) Take(s, o, t);
                    return Decision.Accept;
                }
                case State.Holding:
                {
                    var held = apply ? s.HoldObs : new List<Obs>(s.HoldObs);
                    held.Add(o);
                    if (t - s.HoldStart < HoldMs) return Decision.Hold;
                    var place = SamePlace(s, held, out var mid, out var scaleOk);
                    var color = HeldColorMatches(s.Owner, held, out _);
                    // 주인 색이 보이면 자리만, 색을 못 재면 자리 · 거리 척도, 주인 색이 안 보이면 다른 사람
                    var box = AboveBox(s.Owner, o);
                    var same = !box && (color == true ? place : color == null && place && scaleOk);
                    if (same)
                    {
                        if (apply) { s.State = State.Tracking; Take(s, o, t); note = Note("SAME", color == true ? "color" : "place", mid, s.Owner); }
                        return Decision.Accept;
                    }
                    if (apply) { s.State = State.Searching; s.HoldObs.Clear(); s.Rejected.Add((t + RejectKeepMs, mid.HipX, mid.HipY)); note = Note("REJECT", box ? "box" : place ? "color" : "place", mid, s.Owner); }
                    return Decision.Reject;
                }
                case State.Searching:
                {
                    if (Matches(s.Owner, o, t - s.LastT) && !BoxRejects(s, s.Owner, o, t, apply))
                    {
                        if (apply) { s.State = State.Tracking; Take(s, o, t); note = Note("FOUND", "-", o, s.Owner); }
                        return Decision.Accept;
                    }
                    if (PrevMatches(s, o, t, apply)) { if (apply) ApplyPrev(s, o, t, ref note); return Decision.Accept; }
                    if (apply) { s.Rejected.Add((t + RejectKeepMs, o.HipX, o.HipY)); note = OpenIfLong(s, t); } // 주인이 8초 넘게 안 보이면 다음 장면부터 교대 대기
                    return Decision.Reject;
                }
                default: // Open: 교대 대기 — 주인(또는 원래 주인)이 돌아오면 되돌린다. 다른 사람은 판정에 넘기되(O 등록을 볼 수 있게) 주인으로 삼지 않는다
                {
                    var sure = ColorMatchOf(s.Owner, o) == true && Math.Abs(o.X - s.Owner.X) <= SearchMax && ColorShare(s.Owner.Color, o.Color) >= 0.5; // 옷 색이 확실하면 거리 척도 기준이 오염됐어도 돌아온 주인
                    if ((Matches(s.Owner, o, Math.Min(t - s.LastT, 2000)) || sure) && !BoxRejects(s, s.Owner, o, t, apply))
                    {
                        if (apply) { s.State = State.Tracking; Take(s, o, t); note = Note("BACK", "owner", o, s.Owner); }
                        return Decision.Accept;
                    }
                    if (PrevMatches(s, o, t, apply)) { if (apply) ApplyPrev(s, o, t, ref note); return Decision.Accept; }
                    if (apply && t - s.MissNoteT >= 1000) { s.MissNoteT = t; note = Note("OPENMISS", MissWhy(s.Owner, o), o, s.Owner); } // 왜 주인으로 못 돌아오는지(1초에 한 번)
                    if (AutoAdopt && apply)
                    {
                        var near = Math.Abs(o.X - s.Owner.X) <= AdoptX && o.Upright >= StandUpright && !AboveBox(s.Owner, o) // 박스 위로 나간 사람은 O로만
                            && (double.IsNaN(o.Scale) || double.IsNaN(s.Owner.RefScale) || (o.Scale >= AdoptScale * s.Owner.RefScale && o.Scale <= AdoptScaleMax * s.Owner.RefScale));
                        if (!near || (!double.IsNaN(s.AdoptSince) && Math.Abs(o.X - s.AdoptAt) > PlaceX)) s.AdoptSince = double.NaN;
                        if (near && double.IsNaN(s.AdoptSince)) { s.AdoptSince = t; s.AdoptAt = o.X; }
                        if (near && !HasRequest[seat] && t - s.AdoptSince >= AdoptStandMs) { note = Register(seat, t, "stand"); return Decision.Accept; }
                    }
                    return AllowCandidate[seat] ? Decision.Accept : Decision.Reject; // 주인이 아닌 사람: O 요청이 열렸을 때만 판정에 넘긴다(관측은 쌓여 등록은 된다)
                }
            }
        }

        // ---- 판단 ----

        string OpenIfLong(SeatData s, double t)
        {
            if (s.State != State.Searching || double.IsNaN(s.LastT) || t - s.LastT < OpenAfterMs) return null;
            s.State = State.Open;
            s.AdoptSince = double.NaN;
            return Note("OPEN", ((t - s.LastT) / 1000).ToString("0.0", CultureInfo.InvariantCulture) + "s", s.Last, s.Owner);
        }

        // 교대 대기에서 이 사람이 주인으로 안 맞는 까닭: x(위치) · scale(거리 척도) · color(옷 색) · ok(다 맞음)
        static string MissWhy(Profile p, Obs o)
        {
            if (p == null) return "none";
            if (Math.Abs(o.X - p.X) > SearchMax) return "x";
            if (!double.IsNaN(o.Scale) && !double.IsNaN(p.RefScale) && Math.Abs(o.Scale / p.RefScale - 1) > SearchScale) return "scale";
            if (AboveBox(p, o)) return "box";
            var cm = ColorMatchOf(p, o);
            return cm == false ? "color" : cm == null ? "nocolor" : "ok";
        }

        static bool PrevMatches(SeatData s, Obs o, double t, bool apply) => s.Prev != null && t <= s.PrevUntil && Matches(s.Prev, o, 2000) && !BoxRejects(s, s.Prev, o, t, apply);

        void ApplyPrev(SeatData s, Obs o, double t, ref string note)
        {
            (s.Owner, s.Prev) = (s.Prev, s.Owner);
            s.PrevUntil = t + PrevKeepMs;
            s.State = State.Tracking;
            Take(s, o, t);
            note = Note("BACK", "prev", o, s.Owner);
        }

        // 통과: 직전 장면은 늘, 주인 기록(위치 · 척도 · 몸통 길이 · 색)은 똑바로 서서 고개를 든 장면만 새로 고친다(숙이는 동안은 기준을 건드리지 않는다)
        static void Take(SeatData s, Obs o, double t)
        {
            s.Last = o;
            s.LastT = t;
            var p = s.Owner;
            if (o.HeadDown || o.Upright < StandUpright) return;
            UpdateBox(p, o);
            if (p.RefTorso > 0 && o.Torso < 0.8 * p.RefTorso)
            {
                if (o.Torso > 0) p.RefTorso = (1 - TorsoHealRate) * p.RefTorso + TorsoHealRate * o.Torso; // 머리 들고 똑바로 선데 몸통만 짧음: 기준이 부풀었을 수 있으니 천천히 내려 잡는다
                return;
            }
            p.X = o.X;
            p.HipX = o.HipX;
            p.HipY = o.HipY;
            if (!double.IsNaN(o.Scale) && ColorMatchOf(p, o) != false) // 거리 척도 기준은 옷 색이 어긋나지 않는 장면으로만(다른 사람 값이 섞이지 않게)
            {
                p.Scales.Add(o.Scale);
                if (p.Scales.Count > ScaleWindow) p.Scales.RemoveAt(0);
                p.RefScale = Median(p.Scales);
            }
            if (o.Torso > 0) p.RefTorso = p.RefTorso > 0 ? 0.9 * p.RefTorso + 0.1 * Math.Min(o.Torso, TorsoJumpMax * p.RefTorso) : o.Torso;
            if (o.Color != null && ColorValid(p, o) && (p.Color == null || ColorShare(p.Color, o.Color) >= ColorShareMin)) // 주인 색과 다른 색은 섞지 않는다
            {
                if (p.Color == null) p.Color = (float[])o.Color.Clone();
                else for (var k = 0; k < p.Color.Length; k++) p.Color[k] = (float)((1 - ColorRate) * p.Color[k] + ColorRate * o.Color[k]);
            }
        }

        static bool Changed(double a, double b, double limit)
        {
            if (double.IsNaN(a) || double.IsNaN(b) || a <= 0 || b <= 0) return false;
            return Math.Abs(Math.Log(b / a)) > Math.Log(1 + limit);
        }

        // 색은 서 있고, 몸통이 납작하지 않고, 머리가 가슴을 가리지 않을 때만 본다(11-06 녹화: 카메라 쪽으로 숙이면 머리카락이 가슴을 가려 주인 색이 안 보였다)
        static bool ColorValid(Profile p, Obs o) => !o.HeadDown && o.Upright >= ColorValidUpright && (p.RefTorso <= 0 || o.Torso >= ColorValidTorso * p.RefTorso);

        static bool ColorAlarmed(Profile p, Obs o) =>
            p.Color != null && o.Color != null && ColorValid(p, o) && ColorShare(p.Color, o.Color) < ColorShareMin;

        // 박스 규칙: 얼굴 꼭대기가 주인이 서 있을 때보다 머리 높이의 BoxMargin배 넘게 위에 있고(화면 위가 0이라 값이 작을수록 위), 엉덩이도 BoxHipUp 넘게 위에 있다
        static bool AboveBox(Profile p, Obs o) =>
            p != null && !double.IsNaN(p.Top) && p.Head > 0 && !double.IsNaN(o.Top)
            && o.Top < p.Top - BoxMargin * p.Head && o.HipY < p.BoxHip - BoxHipUp;

        // 놓쳤다 찾을 때: 박스 위인 사람은 옷 색이 확실하고 2초 동안 계속 보일 때만 받는다(기준이 망가졌을 때의 탈출구 — 받으면 UpdateBox가 박스를 그 자리에 새로 잡는다).
        // 숙인 주인 앞에 선 뒷사람의 몸통 자리에 주인 옷이 비쳐 색이 맞아 보이는 섞인 뼈대는 1초 안에 사라진다
        static bool BoxRejects(SeatData s, Profile p, Obs o, double t, bool apply)
        {
            if (!AboveBox(p, o)) { if (apply) s.HatchSince = double.NaN; return false; }
            if (!SureColor(p, o)) { if (apply) s.HatchSince = double.NaN; return true; }
            if (double.IsNaN(s.HatchSince)) { if (apply) s.HatchSince = t; return true; }
            return t - s.HatchSince < BoxHatchMs;
        }

        static bool SureColor(Profile p, Obs o) => p.Color != null && o.Color != null && ColorValid(p, o) && ColorShare(p.Color, o.Color) >= BoxSureColor;

        // 박스 기준 갱신(서서 고개 든 통과 장면): 처음이면 그대로, 박스 위인데 통과했으면(탈출구) 그 자리에 새로, 엉덩이~얼굴 꼭대기 높이가 기준의 ±BoxSameHeight 안이면
        // (같은 자세 — 멀어지거나 가까워져도 비율은 거의 그대로) 20%씩 따라간다. 비율이 다른 장면(쪼그려 앉음 · 반쯤 숙임)은 안 건드린다
        static void UpdateBox(Profile p, Obs o)
        {
            if (double.IsNaN(o.Top) || o.Head <= 0) return;
            if (double.IsNaN(p.Top) || AboveBox(p, o)) { p.Top = o.Top; p.Head = o.Head; p.BoxHip = o.HipY; return; }
            double h = p.BoxHip - p.Top, ho = o.HipY - o.Top;
            if (h <= 0 || ho <= 0 || Math.Abs(ho / h - 1) > BoxSameHeight) return;
            p.Top = 0.8 * p.Top + 0.2 * o.Top;
            p.Head = 0.8 * p.Head + 0.2 * o.Head;
            p.BoxHip = 0.8 * p.BoxHip + 0.2 * o.HipY;
        }

        // 몸이 화면 밖: 엉덩이가 아래 밖이거나 어깨 가운데가 좌우 밖(11-12 1P 241~245초: 화면 밖 뼈대를 4초 동안 주인으로 받아 기준 위치가 망가졌다)
        static bool OffPicture(Obs o) => o.HipY > 1.05 || o.X < -0.05 || o.X > 1.05;

        // 보류 동안의 자리(어깨 가운데 중간값)가 주인을 마지막으로 확실히 본 자리와 같은가, 거리 척도 중간값이 주인 기준 ±25% 안인가
        static bool SamePlace(SeatData s, List<Obs> holdObs, out Obs held, out bool scaleOk)
        {
            var xs = new List<double>();
            var hx = new List<double>();
            var hy = new List<double>();
            var scales = new List<double>();
            foreach (var o in holdObs)
            {
                xs.Add(o.X);
                hx.Add(o.HipX);
                hy.Add(o.HipY);
                if (!double.IsNaN(o.Scale)) scales.Add(o.Scale);
            }
            held = holdObs[holdObs.Count - 1];
            held.X = Median(xs);
            held.HipX = Median(hx);
            held.HipY = Median(hy);
            held.Scale = scales.Count > 0 ? Median(scales) : double.NaN;
            var r = s.Owner.RefScale;
            scaleOk = double.IsNaN(held.Scale) || double.IsNaN(r) || Math.Abs(held.Scale / r - 1) <= PlaceScale;
            return Math.Abs(held.X - s.Last.X) <= PlaceX;
        }

        // 보류 동안 색을 잰 장면들의 평균 색에 주인 색이 보이나(true · false, 잴 수 없으면 null)
        static bool? HeldColorMatches(Profile p, List<Obs> held, out float[] mean)
        {
            var colors = new List<float[]>();
            foreach (var o in held)
                if (o.Color != null && ColorValid(p, o)) colors.Add(o.Color);
            mean = Mean(colors);
            if (mean == null || p.Color == null) return null;
            return ColorShare(p.Color, mean) >= ColorShareMin;
        }

        // 놓쳤다 다시 찾은 사람이 이 주인인가: 자리(어깨 가운데 · 거리 척도)가 맞고, 색을 잴 수 있으면 주인 색도 보여야 한다
        static bool Matches(Profile p, Obs o, double sinceMs)
        {
            if (p == null) return false;
            var dt = double.IsNaN(sinceMs) ? 2 : Math.Max(0, sinceMs) / 1000;
            if (Math.Abs(o.X - p.X) > Math.Min(SearchMax, PlaceX + SearchSpeed * dt)) return false;
            if (!double.IsNaN(o.Scale) && !double.IsNaN(p.RefScale) && Math.Abs(o.Scale / p.RefScale - 1) > SearchScale) return false;
            return p.Color == null || o.Color == null || !ColorValid(p, o) || ColorShare(p.Color, o.Color) >= ColorFoundMin;
        }

        static bool SameAsOwner(SeatData s, Profile p) =>
            s.Owner != null && (s.State == State.Tracking || s.State == State.Holding)
            && Math.Abs(p.X - s.Owner.X) <= PlaceX
            && (p.Color == null || s.Owner.Color == null || ColorShare(p.Color, s.Owner.Color) >= ColorShareMin);

        static string Note(string kind, string why, Obs o, Profile p)
        {
            var inv = CultureInfo.InvariantCulture;
            var ratio = p == null || double.IsNaN(o.Scale) || double.IsNaN(p.RefScale) || p.RefScale <= 0 ? "" : (o.Scale / p.RefScale).ToString("0.00", inv);
            var share = p?.Color == null || o.Color == null ? "" : ColorShare(p.Color, o.Color).ToString("0.00", inv);
            return kind + "," + why + "," + o.X.ToString("0.000", inv) + "," + o.HipY.ToString("0.000", inv) + "," + ratio + "," + share;
        }

        // ---- 몸통 색 분포 ----
        // 색상 12칸 × 밝기 2칸(어두움 · 밝음) + 무채색 4칸(밝기). 색 차이(가장 큰 값 - 가장 작은 값)가 조금만 있어도 색상으로 본다 — 어두운 옷도
        // 남색 · 올리브 · 검정이 갈리게(11-11 녹화: 예전 15칸은 1P 올리브 재킷과 남색 줄무늬 셔츠를 둘 다 '어두움' 한 칸에 넣어 겹침 0.29로 구분 못 함,
        // 이 분류는 0.18, 같은 사람끼리는 0.45 이상).
        public const int ColorBins = 28;

        // rgba = RGBA 바이트(픽셀 count개). 픽셀이 없으면 null
        public static float[] Histogram(byte[] rgba, int count)
        {
            if (rgba == null || count <= 0) return null;
            var h = new float[ColorBins];
            var n = Math.Min(count, rgba.Length / 4);
            for (var k = 0; k < n; k++)
            {
                double r = rgba[4 * k] / 255.0, g = rgba[4 * k + 1] / 255.0, b = rgba[4 * k + 2] / 255.0;
                double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), chroma = max - min;
                int bin;
                if (chroma < 0.08 || max < 0.06) bin = 24 + Math.Min(3, (int)(max * 4));
                else
                {
                    double hue = max == r ? (g - b) / chroma : max == g ? 2 + (b - r) / chroma : 4 + (r - g) / chroma;
                    hue = (hue / 6 + 1) % 1;
                    bin = Math.Min(11, (int)(hue * 12)) * 2 + (max < 0.4 ? 0 : 1);
                }
                h[bin]++;
            }
            if (n == 0) return null;
            for (var k = 0; k < ColorBins; k++) h[k] /= n;
            return h;
        }

        // 두 색 분포가 겹치는 비율(0 = 겹치는 색 없음 ~ 1 = 같음). 손이 몸통 절반을 가려도 나머지에 주인 색이 보이면 0.5쯤 나온다.
        public static double ColorShare(float[] a, float[] b)
        {
            if (a == null || b == null) return double.NaN;
            double s = 0;
            for (var k = 0; k < Math.Min(a.Length, b.Length); k++) s += Math.Min(Math.Max(0, a[k]), Math.Max(0, b[k]));
            return s;
        }

        static float[] Mean(List<float[]> colors)
        {
            if (colors.Count == 0) return null;
            var m = new float[colors[0].Length];
            foreach (var c in colors)
                for (var k = 0; k < m.Length; k++) m[k] += c[k] / colors.Count;
            return m;
        }

        static double Median(List<double> v)
        {
            if (v.Count == 0) return double.NaN;
            var a = v.ToArray();
            Array.Sort(a);
            return a.Length % 2 == 1 ? a[a.Length / 2] : 0.5 * (a[a.Length / 2 - 1] + a[a.Length / 2]);
        }
    }
}
