// 카메라 판정 → 게임 신호(IMotionSource, 모션 규격 v0.1)(UnityEngine 없이 — 녹화 장면을 넣어 Unity 밖에서도 시험한다).
// 장면 하나마다 Process를 부르면 그 장면에서 생긴 이벤트를 바로(같은 스레드에서) 낸다. 요청 · 판 · 자리 규칙은 팀 ManualMotionSource와 같게 맞췄다:
//   · 자리 상태: 사람이 잡히면 Tracked, 아니면 Lost(바뀔 때만 TrackingChanged). 놓치면 그 자리 젓기를 None으로 내리고 젓기 판정도 처음부터.
//     잡혀 있던 자리는 k_LostAfterMs(0.5초) 넘게 안 잡혀야 Lost로 알린다 — 자리 주인 검사가 숙이는 순간 1~2장면을 보류 · 거절하면 Lost가 0.1초씩 깜빡였고,
//     게임은 팀원 한 명이라도 Lost면 두 사람 숙이기 요청을 바로 취소해 실패 164개 중 약 100개가 이렇게 취소됐다(11-13 실제 게임 로그). 그 사이 판정기에는 장면이 안 들어간다.
//     뒷사람(카메라에서 4.7m쯤 밖이거나 다른 플레이어의 절반도 안 되게 작음) · 서 있지 않은 사람(카메라 앞에 앉은 사람)은 Lost, 엉덩이가 화면 밖인 채로 5초 넘으면 OutOfArea로 보고 판정하지 않는다(SeatGate).
//   · 노 젓기: RowStateChanged(Forward · Backward · None)만 낸다(스트로크 한 번씩 세기는 아직 — 게임 HeldRowRepeater가 상태를 스트로크로 바꾼다).
//     판이 Start이고, 잡혀 있고, 그 자리를 대상으로 한 요청이 없을 때만 젓기를 알린다.
//   · 요청: 대상(한 사람 또는 팀)의 허용 모션 중 판정기가 켠 것이 있으면 GestureDetected를 한 번 내고 요청을 끝낸다. windowMs + 0.5초가 지나면 조용히 지운다
//     (성공 · 실패는 게임이 정함). 팀 요청은 두 사람 다 잡혀 있어야 하고, 한 사람 모션을 팀에 요청하면 두 사람이 각자 한 번씩 해야 한다.
//   · 탈출 X(요청 없음, S15P31A206-220): 같은 팀 두 사람이 4초(S15P31A206-254, 예전 2초) 안에 각자 X를 하면 TeamEscapeDetected를 한 번 낸다. 노 젓기는 막지 않는다.
//     X를 답으로 받는 요청(스핑크스 퀴즈)이 걸린 사람의 X는 그 요청 답으로만 쓴다. 한 번 낸 뒤에는 X를 풀었다가 다시 해야 다음 X로 센다.
//   · 독수리(요청 없음, S15P31A206-250): 같은 팀 두 사람이 2초 안에 독수리를 하면 TeamMotionDetected(팀, Eagle)를 한 번 낸다. 노 젓기는 막지 않는다.
//     한 번 낸 뒤에는 둘 중 한 사람이 0.8초 넘게 독수리를 풀었다가 다시 해야 다음 독수리로 센다(계속 들고 있는 자세는 한 번만).
//     요청이 걸린 사람의 독수리는 요청 동안과 끝난 뒤 1초까지 세지 않는다(번개 방어 자세가 독수리로도 잡힌다 — 11-09 운영 기록).
using System;
using System.Collections.Generic;

namespace Noddsay.Motion
{
    public sealed class CameraMotionCore : IMotionSource, ITeamEscapeSource, ITeamMotionSource
    {
        const double k_GraceMs = 500; // 규격 6항: windowMs에 여유 0.5초
        const double k_LostAfterMs = 500; // 잡혀 있던 자리를 Lost로 알리기까지 안 잡힌 시간(순간 끊김 유예)

        sealed class Pending
        {
            public MotionRequest req;
            public double until;
            public int soloMask; // 한 사람 모션을 팀에 요청했을 때 두 사람 중 누가 했나(비트)
            public long[] crocAfter; // only cycles started after this request can answer it
            public readonly SeatNear[] near = new SeatNear[MotionBrain.Seats]; // 자리별 요청 동안 가장 가까웠던 때(근접 점수)
            public readonly PairNear[] pair = new PairNear[PairKindCount]; // 두 사람 동작마다(근접 점수)
        }

        // 두 사람 동작 요청 하나 동안의 근접 점수: 팀 비율 최댓값(기준 30%, 울라울라는 80%)과 사람마다 잡힌 장면 중 자기 몫이 맞은 장면 수.
        // A · B = 두 사람 판정의 A · B 사람(MotionBrain.PairSlot). 누가 자기 몫을 못 했는지(아니면 둘 다 했는데 같이 맞지 않았는지) 본다.
        public struct PairNear
        {
            public bool Seen;
            public MotionCode Code;
            public double Share;
            public int SlotA, SlotB, TrackedA, TrackedB, PartA, PartB;
        }

        static readonly int PairKindCount = Enum.GetValues(typeof(PairKind)).Length;

        // 요청 하나 동안 한 자리가 요청 동작에 가장 가까웠던 정도(S15P31A206-258): 동작 장면 비율의 최댓값(기준 30%)과 가장 덜 모자란 장면.
        public struct SeatNear
        {
            public bool Seen;
            public double Share;
            public MotionCode Code;
            public NearMiss Best;
        }

        readonly MotionBrain m_Brain;
        readonly SeatGate m_Gate = new();
        readonly SeatPose[] m_Gated = new SeatPose[MotionBrain.Seats];
        readonly SeatPose m_Empty = new();
        readonly Func<double> m_Clock; // 요청 받은 시각(ms, 장면 시각과 같은 시계: Time.realtimeSinceStartupAsDouble * 1000)
        readonly TrackingState[] m_Tracking = { TrackingState.Lost, TrackingState.Lost, TrackingState.Lost, TrackingState.Lost };
        readonly double[] m_SeenAt = { double.MinValue, double.MinValue, double.MinValue, double.MinValue }; // 자리별 마지막으로 사람이 잡힌 장면 시각
        readonly RowState[] m_Rows = new RowState[4];
        readonly Dictionary<int, Pending> m_Requests = new();
        readonly Queue<double> m_Recent = new();
        readonly double[] m_XSeen = { double.MinValue, double.MinValue, double.MinValue, double.MinValue }; // 자리별 아직 안 쓴 X를 마지막으로 본 시각
        readonly bool[] m_XUsed = new bool[4]; // 팀 X로 쓴 뒤 아직 X를 안 푼 자리
        // 상시 독수리(자리별): 지금 켜졌나, 마지막으로 꺼진 시각, 아직 안 쓴 새 자세인가, 마지막으로 센 시각, 요청 때문에 안 세는 끝 시각
        readonly bool[] m_EagleOn = new bool[4];
        readonly double[] m_EagleOffAt = { double.MinValue, double.MinValue, double.MinValue, double.MinValue };
        readonly bool[] m_EagleFresh = new bool[4];
        readonly double[] m_EagleSeen = { double.MinValue, double.MinValue, double.MinValue, double.MinValue };
        readonly double[] m_EagleBlockedUntil = { double.MinValue, double.MinValue, double.MinValue, double.MinValue };
        long m_Sequence;
        double m_LastFrameMs;
        float m_MsPerFrame;

        public RoundState Round { get; private set; } = RoundState.Ready;
        public MotionBrain Brain => m_Brain;
        public SeatGate Gate => m_Gate;
#pragma warning disable CS0067 // 스트로크 한 번씩 세기는 아직 없어 내지 않는다(규격 5항: 그동안 RowStateChanged로 대신)
        public event Action<StrokeEvent> StrokeDetected;
#pragma warning restore CS0067
        public event Action<RowStateEvent> RowStateChanged;
        public event Action<GestureEvent> GestureDetected;
        public event Action<TrackingEvent> TrackingChanged;
        public event Action<Team> TeamEscapeDetected;
        public event Action<Team, MotionCode> TeamMotionDetected;
        // 요청이 끝날 때(감지 · 게임이 거둠 · 시간 지남 · 판 바뀜) 대상 자리마다 한 번: 요청 번호, 자리, 그 자리가 요청 동작에 가장 가까웠던 정도.
        // 혼자 하는 동작만(두 사람 동작은 장면별 조건이 없어 안 낸다). 진단 로그 NEAR 줄 · 재생 벤치용이고 게임은 쓰지 않는다.
        public event Action<int, int, SeatNear> RequestNear;
        // 같은 때 두 사람 동작(울라울라 · 패트와매트 · 퓨전 · 짜란)마다 한 번: 요청 번호, 근접 점수. 진단 로그 PNEAR 줄용(게임은 쓰지 않음).
        public event Action<int, PairNear> RequestPairNear;

        // thresholds: 한 사람 동작 기준값(null = 게임 기본값). 재생 벤치 · 그림자 판정만 다른 묶음을 준다(S15P31A206-258)
        public CameraMotionCore(RowingModel model, Func<double> clock, MoveThresholds thresholds = null)
        {
            m_Brain = new MotionBrain(model ?? throw new ArgumentNullException(nameof(model)), thresholds);
            m_Clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public MotionStatus Status
        {
            get
            {
                var n = 0;
                foreach (var t in m_Tracking) if (t == TrackingState.Tracked) n++;
                return new MotionStatus(m_Recent.Count, n, m_MsPerFrame);
            }
        }

        public TrackingState GetTracking(int slot) => slot >= 1 && slot <= 4 ? m_Tracking[slot - 1] : TrackingState.Lost;
        public RowState GetRow(int slot) => slot >= 1 && slot <= 4 ? m_Rows[slot - 1] : RowState.None;
        public int PendingRequests => m_Requests.Count;

        public void Request(MotionRequest request)
        {
            if (request == null || request.motionCodes == null || request.motionCodes.Length == 0) return;
            if (request.playerSlot < 0 || request.playerSlot > 4) return;
            var pending = new Pending { req = request, until = m_Clock() + request.windowMs + k_GraceMs };
            if (Array.IndexOf(request.motionCodes, MotionCode.CrocClap) >= 0)
            {
                pending.crocAfter = new long[MotionBrain.Seats];
                for (int slot = 1; slot <= MotionBrain.Seats; slot++)
                    if (Targets(request, slot)) pending.crocAfter[slot - 1] = m_Brain.Solo(slot).CrocSequence;
            }
            m_Requests[request.requestId] = pending;
            // 요청이 걸린 사람의 노 젓기는 요청 동안 판정하지 않는다(규격 6항)
            for (var slot = 1; slot <= 4; slot++)
                if (Targets(request, slot)) Row(slot, RowState.None, m_LastFrameMs);
        }

        public void Cancel(int requestId)
        {
            if (!m_Requests.TryGetValue(requestId, out var p)) return;
            m_Requests.Remove(requestId);
            EmitNear(p);
        }

        public void SetRound(RoundState state)
        {
            Round = state;
            if (state == RoundState.Start) return;
            foreach (var p in new List<Pending>(m_Requests.Values)) EmitNear(p);
            m_Requests.Clear();
            for (var i = 0; i < m_XSeen.Length; i++) m_XSeen[i] = double.MinValue;
            ForgetEagles();
            for (var slot = 1; slot <= 4; slot++) Row(slot, RowState.None, m_LastFrameMs);
        }

        static bool Targets(MotionRequest r, int slot) => r.playerSlot > 0 ? r.playerSlot == slot : MotionBrain.TeamOfSlot(slot) == (int)r.team;

        // 카메라 장면 하나. capturedAtMs = 그 장면을 받은 시각, seats = PoseTracker4.Seats(원본 영상 왼쪽부터), ar = 영상 세로 ÷ 가로, msPerFrame = 인식에 든 시간.
        public void Process(double capturedAtMs, SeatPose[] seats, double ar, float msPerFrame)
        {
            m_LastFrameMs = capturedAtMs;
            m_MsPerFrame = msPerFrame;
            m_Recent.Enqueue(capturedAtMs);
            while (m_Recent.Count > 0 && m_Recent.Peek() <= capturedAtMs - 1000) m_Recent.Dequeue();

            // 뒷사람 · 너무 가까운 사람은 판정기에 사람 없음으로 넘긴다(SeatGate)
            m_Gate.Apply(capturedAtMs, seats, ar, m_Gated, m_Empty);
            m_Brain.Step(capturedAtMs, m_Gated, ar);

            // 자리 상태
            for (var slot = 1; slot <= 4; slot++)
            {
                var present = m_Brain.Present(slot);
                if (present) m_SeenAt[slot - 1] = capturedAtMs;
                var state = present ? TrackingState.Tracked
                    : m_Gate.Verdict[MotionBrain.TileOfSlot(slot)] == SeatVerdict.TooClose ? TrackingState.OutOfArea : TrackingState.Lost;
                // 순간 끊김 유예: 잡혀 있던 자리가 0.5초 안에 다시 잡힐 수 있으면 Tracked 그대로(게임이 요청을 취소하거나 젓기를 내리지 않게)
                if (!present && m_Tracking[slot - 1] == TrackingState.Tracked && capturedAtMs - m_SeenAt[slot - 1] < k_LostAfterMs) continue;
                if (m_Tracking[slot - 1] == state) continue;
                m_Tracking[slot - 1] = state;
                if (state != TrackingState.Tracked)
                {
                    Row(slot, RowState.None, capturedAtMs);
                    m_Brain.ResetRowing(slot);
                    m_XSeen[slot - 1] = double.MinValue;
                    m_EagleSeen[slot - 1] = double.MinValue;
                    m_EagleFresh[slot - 1] = false;
                    foreach (var p in m_Requests.Values)
                        if (Targets(p.req, slot))
                        {
                            if (p.req.playerSlot == 0) p.soloMask = 0;
                            if (p.crocAfter != null) p.crocAfter[slot - 1] = m_Brain.Solo(slot).CrocSequence;
                        }
                }
                TrackingChanged?.Invoke(new TrackingEvent { playerSlot = slot, state = state, confidence01 = state == TrackingState.Tracked ? Confidence(slot) : 0, capturedAtMs = (long)capturedAtMs });
            }

            // 요청: 만료 정리 → 감지
            if (m_Requests.Count > 0)
            {
                var now = m_Clock();
                var done = new List<Pending>();
                foreach (var kv in m_Requests) if (now > kv.Value.until) done.Add(kv.Value);
                foreach (var p in done)
                {
                    m_Requests.Remove(p.req.requestId);
                    EmitNear(p);
                }
                if (Round == RoundState.Start)
                    foreach (var p in m_Requests.Values) TrackNear(p);
                // 이벤트를 받은 게임이 요청을 바꿀 수 있으니 복사본을 돌고 매번 다시 확인한다
                foreach (var p in new List<Pending>(m_Requests.Values))
                {
                    if (Round != RoundState.Start || !m_Requests.ContainsKey(p.req.requestId)) continue;
                    var code = Detect(p);
                    if (code == null) continue;
                    m_Requests.Remove(p.req.requestId);
                    EmitNear(p);
                    if (code == MotionCode.EscapeX) // 요청 답(퀴즈)으로 쓴 X는 풀었다가 다시 해야 탈출 X로 센다
                        for (var slot = 1; slot <= 4; slot++)
                            if (Targets(p.req, slot)) { m_XUsed[slot - 1] = true; m_XSeen[slot - 1] = double.MinValue; }
                    GestureDetected?.Invoke(new GestureEvent
                    {
                        requestId = p.req.requestId, motionCode = code.Value, playerSlot = p.req.playerSlot,
                        team = p.req.playerSlot > 0 ? (Team)MotionBrain.TeamOfSlot(p.req.playerSlot) : p.req.team,
                        confidence01 = 1, capturedAtMs = (long)capturedAtMs, sequence = ++m_Sequence,
                    });
                }
            }

            // 탈출 X · 독수리: 요청 답을 먼저 정한 뒤에 센다
            DetectTeamEscape(capturedAtMs);
            DetectTeamEagle(capturedAtMs);

            // 노 젓기 상태
            for (var slot = 1; slot <= 4; slot++)
            {
                var row = RowState.None;
                if (CanRow(slot))
                {
                    var d = m_Brain.Row(slot);
                    row = d == RowDir.Forward ? RowState.Forward : d == RowDir.Backward ? RowState.Backward : RowState.None;
                }
                Row(slot, row, capturedAtMs);
            }
        }

        // 카메라를 끄거나 놓쳤을 때: 네 자리 모두 사람 없음으로 한 장면 넣는다(자리 Lost · 젓기 None 이벤트가 나간다)
        public void LoseAll(double capturedAtMs)
        {
            var empty = new SeatPose[MotionBrain.Seats];
            for (var i = 0; i < empty.Length; i++) empty[i] = new SeatPose();
            Process(capturedAtMs, empty, 9.0 / 16, 0);
        }

        bool CanRow(int slot)
        {
            if (Round != RoundState.Start || m_Tracking[slot - 1] != TrackingState.Tracked) return false;
            foreach (var p in m_Requests.Values) if (Targets(p.req, slot)) return false;
            return true;
        }

        // 같은 팀 두 사람의 X가 4초(TeamEscape.WindowMs) 안에 모이면 팀 X를 한 번 낸다. 탈출할 수 있는지(쿨타임 · 악어 · 퀴즈)는 게임이 정한다.
        void DetectTeamEscape(double t)
        {
            if (Round != RoundState.Start) return;
            for (var slot = 1; slot <= 4; slot++)
            {
                var x = m_Brain.Solo(slot).Escape;
                if (!x) { m_XUsed[slot - 1] = false; continue; }
                if (m_XUsed[slot - 1] || m_Tracking[slot - 1] != TrackingState.Tracked || AsksFor(slot, MotionCode.EscapeX)) continue;
                m_XSeen[slot - 1] = t;
            }
            for (var team = 0; team < 2; team++)
            {
                int first = team * 2 + 1, second = first + 1;
                if (t - m_XSeen[first - 1] > TeamEscape.WindowMs || t - m_XSeen[second - 1] > TeamEscape.WindowMs) continue;
                m_XSeen[first - 1] = m_XSeen[second - 1] = double.MinValue;
                m_XUsed[first - 1] = m_XUsed[second - 1] = true;
                TeamEscapeDetected?.Invoke((Team)team);
            }
        }

        // 같은 팀 두 사람의 독수리가 2초(TeamMotion.WindowMs) 안에 모이고 그중 하나라도 새 자세면 팀 독수리를 한 번 낸다.
        // 아이템을 쓸 수 있는지(가진 아이템 · 기절 · 다른 동작 중)는 게임이 정한다.
        void DetectTeamEagle(double t)
        {
            if (Round != RoundState.Start) return;
            for (var slot = 1; slot <= 4; slot++)
            {
                var i = slot - 1;
                var on = m_Tracking[i] == TrackingState.Tracked && m_Brain.Solo(slot).On[(int)MoveKind.Eagle];
                var fresh = on && !m_EagleOn[i] && t - m_EagleOffAt[i] >= TeamMotion.RearmMs;
                if (!on && m_EagleOn[i]) m_EagleOffAt[i] = t;
                m_EagleOn[i] = on;
                foreach (var p in m_Requests.Values)
                    if (Targets(p.req, slot)) { m_EagleBlockedUntil[i] = t + TeamMotion.AfterRequestMs; break; }
                if (t < m_EagleBlockedUntil[i]) { m_EagleFresh[i] = false; m_EagleSeen[i] = double.MinValue; continue; }
                if (fresh) m_EagleFresh[i] = true;
                if (on) m_EagleSeen[i] = t;
            }
            for (var team = 0; team < 2; team++)
            {
                int a = team * 2, b = a + 1;
                if (t - m_EagleSeen[a] > TeamMotion.WindowMs || t - m_EagleSeen[b] > TeamMotion.WindowMs) continue;
                if (!m_EagleFresh[a] && !m_EagleFresh[b]) continue;
                m_EagleFresh[a] = m_EagleFresh[b] = false;
                m_EagleSeen[a] = m_EagleSeen[b] = double.MinValue;
                TeamMotionDetected?.Invoke((Team)team, MotionCode.Eagle);
            }
        }

        void ForgetEagles()
        {
            for (var i = 0; i < 4; i++)
            {
                m_EagleSeen[i] = double.MinValue;
                m_EagleFresh[i] = false;
            }
        }

        bool AsksFor(int slot, MotionCode code)
        {
            foreach (var p in m_Requests.Values)
                if (Targets(p.req, slot) && Array.IndexOf(p.req.motionCodes, code) >= 0) return true;
            return false;
        }

        void Row(int slot, RowState state, double capturedAtMs)
        {
            if (m_Rows[slot - 1] == state) return;
            m_Rows[slot - 1] = state;
            RowStateChanged?.Invoke(new RowStateEvent { playerSlot = slot, state = state, capturedAtMs = (long)capturedAtMs, sequence = ++m_Sequence });
        }

        // 요청한 모션 중 지금 켜진 것(요청 목록 순서대로 처음 것). 없으면 null.
        MotionCode? Detect(Pending p)
        {
            var r = p.req;
            if (r.playerSlot > 0)
            {
                if (m_Tracking[r.playerSlot - 1] != TrackingState.Tracked) return null;
                foreach (var c in r.motionCodes)
                    if (IsPairCode(c) ? PairOn(MotionBrain.TeamOfSlot(r.playerSlot), c) : SoloOn(p, r.playerSlot, c)) return c;
                return null;
            }
            int first = (int)r.team * 2 + 1, second = first + 1;
            if (m_Tracking[first - 1] != TrackingState.Tracked || m_Tracking[second - 1] != TrackingState.Tracked) return null;
            foreach (var c in r.motionCodes)
            {
                if (IsPairCode(c))
                {
                    if (PairOn((int)r.team, c)) return c;
                    continue;
                }
                // 혼자 하는 모션(상상도 못한 정체 포함): 요청 시간 안에 두 사람이 각자 한 번씩 하면 성공(같은 때가 아니어도 됨).
                // 상상도 못한 정체는 예전에 둘이 1초 안에 같이 해야 했는데, 2026-11-05 시험에서 두 사람이 1.7초 엇갈려 실패해 바꿨다.
                if (SoloOn(p, first, c)) p.soloMask |= 1;
                if (SoloOn(p, second, c)) p.soloMask |= 2;
                if (p.soloMask == 3) return c;
            }
            return null;
        }

        static bool IsPairCode(MotionCode c) => c == MotionCode.Hula || c == MotionCode.Patmat || c == MotionCode.Fusion || c == MotionCode.Tada;

        bool PairOn(int team, MotionCode c)
        {
            var on = m_Brain.Pair(team).On;
            return c switch
            {
                MotionCode.Hula => on[(int)PairKind.Hula],
                MotionCode.Surprise => on[(int)PairKind.Surprise],
                MotionCode.Patmat => on[(int)PairKind.Patmat],
                MotionCode.Fusion => on[(int)PairKind.Fusion],
                MotionCode.Tada => on[(int)PairKind.Tada],
                _ => false,
            };
        }

        bool SoloOn(Pending pending, int slot, MotionCode c)
        {
            var j = m_Brain.Solo(slot);
            return c switch
            {
                MotionCode.EscapeX => j.Escape,
                MotionCode.CrocClap => j.On[(int)MoveKind.Croc] && pending.crocAfter != null
                    && j.CrocSequence > pending.crocAfter[slot - 1],
                // 피하기 요청은 윗몸을 옆으로 빼거나 고개만 꺾는 것도 인정한다(MoveRules.UpperLean · HeadTilt, 요청 밖 판정에는 안 씀)
                MotionCode.DodgeLeft => j.On[(int)MoveKind.DodgeLeft] || j.DodgeLeftWide,
                MotionCode.DodgeRight => j.On[(int)MoveKind.DodgeRight] || j.DodgeRightWide,
                MotionCode.Bow => j.On[(int)MoveKind.Bow],
                MotionCode.CircleO => j.On[(int)MoveKind.O],
                MotionCode.Eagle => j.On[(int)MoveKind.Eagle],
                MotionCode.Peek => j.On[(int)MoveKind.Peek],
                MotionCode.Surprise => j.On[(int)MoveKind.Surprise],
                _ => false,
            };
        }

        // 근접 점수: 잡혀 있는 대상 자리마다 요청 동작(혼자 하는 것) 중 가장 가까운 것을 남긴다. 비율은 최댓값, 조건은 가장 덜 모자란 장면.
        void TrackNear(Pending p)
        {
            for (var slot = 1; slot <= 4; slot++)
            {
                if (!Targets(p.req, slot) || m_Tracking[slot - 1] != TrackingState.Tracked) continue;
                var j = m_Brain.Solo(slot);
                ref var s = ref p.near[slot - 1];
                foreach (var c in p.req.motionCodes)
                {
                    if (!SoloKind(c, out var kind)) continue;
                    var share = c == MotionCode.EscapeX ? j.EscapeShare : j.Share[(int)kind];
                    var near = c == MotionCode.EscapeX ? j.NearEscape() : j.Near(kind);
                    if (!s.Seen || share > s.Share) s.Share = share;
                    if (!s.Seen || (near.Known && (!s.Best.Known || near.Slack > s.Best.Slack)))
                    {
                        s.Best = near;
                        s.Code = c;
                    }
                    s.Seen = true;
                }
            }
            // 두 사람 동작: 팀 비율 최댓값과 사람마다 자기 몫(잡힌 장면만 센다)
            var team = p.req.playerSlot > 0 ? MotionBrain.TeamOfSlot(p.req.playerSlot) : (int)p.req.team;
            if (team < 0 || team > 1) return;
            var judge = m_Brain.Pair(team);
            foreach (var c in p.req.motionCodes)
            {
                if (!PairKindOf(c, out var kind)) continue;
                ref var n = ref p.pair[(int)kind];
                if (!n.Seen)
                {
                    n.Seen = true;
                    n.Code = c;
                    n.SlotA = MotionBrain.PairSlot(team, 0);
                    n.SlotB = MotionBrain.PairSlot(team, 1);
                }
                n.Share = Math.Max(n.Share, judge.Share[(int)kind]);
                if (m_Tracking[n.SlotA - 1] == TrackingState.Tracked) { n.TrackedA++; if (judge.PartA[(int)kind]) n.PartA++; }
                if (m_Tracking[n.SlotB - 1] == TrackingState.Tracked) { n.TrackedB++; if (judge.PartB[(int)kind]) n.PartB++; }
            }
        }

        void EmitNear(Pending p)
        {
            if (RequestNear != null)
                for (var slot = 1; slot <= 4; slot++)
                    if (Targets(p.req, slot) && p.near[slot - 1].Seen) RequestNear(p.req.requestId, slot, p.near[slot - 1]);
            if (RequestPairNear != null)
                foreach (var n in p.pair)
                    if (n.Seen) RequestPairNear(p.req.requestId, n);
        }

        // 요청 동작 → 두 사람 동작 판정 칸(요청 답을 팀 두 사람으로 보는 것만 — 상상도 못한 정체는 혼자 판정이라 뺀다)
        static bool PairKindOf(MotionCode c, out PairKind kind)
        {
            kind = default;
            switch (c)
            {
                case MotionCode.Hula: kind = PairKind.Hula; return true;
                case MotionCode.Patmat: kind = PairKind.Patmat; return true;
                case MotionCode.Fusion: kind = PairKind.Fusion; return true;
                case MotionCode.Tada: kind = PairKind.Tada; return true;
                default: return false;
            }
        }

        // 요청 동작 → 혼자 하는 동작 판정 칸(탈출 X는 따로 — kind는 쓰지 않음). 두 사람 동작은 false.
        static bool SoloKind(MotionCode c, out MoveKind kind)
        {
            kind = default;
            switch (c)
            {
                case MotionCode.EscapeX: return true;
                case MotionCode.CrocClap: kind = MoveKind.Croc; return true;
                case MotionCode.DodgeLeft: kind = MoveKind.DodgeLeft; return true;
                case MotionCode.DodgeRight: kind = MoveKind.DodgeRight; return true;
                case MotionCode.Bow: kind = MoveKind.Bow; return true;
                case MotionCode.CircleO: kind = MoveKind.O; return true;
                case MotionCode.Eagle: kind = MoveKind.Eagle; return true;
                case MotionCode.Peek: kind = MoveKind.Peek; return true;
                case MotionCode.Surprise: kind = MoveKind.Surprise; return true;
                default: return false;
            }
        }

        // 자리 상태 확신도: 어깨 · 엉덩이 보임 평균
        float Confidence(int slot)
        {
            var lm = m_Brain.Landmarks(slot);
            if (lm == null) return 0;
            return (float)((lm[11].visibility + lm[12].visibility + lm[23].visibility + lm[24].visibility) / 4);
        }
    }
}
