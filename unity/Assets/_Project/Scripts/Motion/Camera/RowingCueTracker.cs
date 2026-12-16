// 튜토리얼 노 젓기 지시 하나("앞으로 3번 저어 보세요")를 자리마다 세고 RREQ · RREQEND 줄을 낸다(UnityEngine 없이, S15P31A206-284).
//   · 지시 시작: 자리 1~4마다 RREQ,자리,방향,창ms.
//   · 횟수는 경기와 같은 방식으로 센다(VisionTeamBoatDriver · HeldRowRepeater): 판정기 노 젓기 상태가 지시 방향으로 바뀌면 한 번,
//     그 방향이 이어지는 동안 HeldStrokeMs마다 한 번 더. 자리마다 횟수를 채우면 그 자리만 먼저 RREQEND …,done.
//   · 창이 다 지나면 남은 자리는 timeout. 화면이 먼저 넘어가면 남은 자리는 그 까닭(skip · cancel)으로 닫는다.
//   모든 RREQ에 RREQEND 짝이 하나씩 맞는다(재생 벤치가 짝 없는 RREQ를 replaced로 빼므로).
// 정답은 '지시한 방향'이고 done은 지시를 언제 끝낼지만 정한다(라벨 정리는 PC 파이프라인이 함). 게임은 지시한 그대로만 적는다.
using System;

namespace Noddsay.Motion
{
    public sealed class RowingCueTracker
    {
        public const int DefaultWindowMs = 8000, DefaultStrokes = 3;
        public const double HeldStrokeMs = 800; // VisionTeamBoatDriver.heldRowStrokeInterval(0.8초)과 같음

        sealed class Seat
        {
            public bool Open, Done;
            public RowState State;
            public double HeldSince;
            public int Count;
        }

        readonly Action<string, string> m_Write; // (줄 종류, 나머지 칸)
        readonly Seat[] m_Seats = { new(), new(), new(), new() };
        double m_Start;

        public RowingCueTracker(Action<string, string> write) => m_Write = write ?? throw new ArgumentNullException(nameof(write));

        public bool Active { get; private set; }
        public RowState Direction { get; private set; }
        public int WindowMs { get; private set; }
        public int Strokes { get; private set; }
        public double ElapsedMs(double nowMs) => Active ? Math.Max(0, nowMs - m_Start) : 0;
        public int Count(int slot) => slot >= 1 && slot <= 4 ? m_Seats[slot - 1].Count : 0;
        public bool IsDone(int slot) => slot >= 1 && slot <= 4 && m_Seats[slot - 1].Done;
        public bool IsOpen(int slot) => slot >= 1 && slot <= 4 && m_Seats[slot - 1].Open;

        // 지시 시작. current: 지금 자리별 노 젓기 상태(이미 그 방향으로 젓고 있으면 바로 한 번 센다 — 경기와 같음)
        public void Begin(RowState direction, double nowMs, Func<int, RowState> current, int windowMs = DefaultWindowMs, int strokes = DefaultStrokes)
        {
            if (direction != RowState.Forward && direction != RowState.Backward) throw new ArgumentOutOfRangeException(nameof(direction));
            if (Active) End(CameraLogFormat.CueCancel);
            Direction = direction;
            WindowMs = Math.Max(1, windowMs);
            Strokes = Math.Max(1, strokes);
            m_Start = nowMs;
            Active = true;
            for (var slot = 1; slot <= 4; slot++)
            {
                var s = m_Seats[slot - 1];
                s.Open = true;
                s.Done = false;
                s.Count = 0;
                s.State = RowState.None;
                m_Write(CameraLogFormat.RowCueKind, CameraLogFormat.RowCue(slot, direction, WindowMs));
            }
            for (var slot = 1; slot <= 4; slot++) Row(slot, current?.Invoke(slot) ?? RowState.None, nowMs);
        }

        // 판정기 노 젓기 상태가 바뀜(CameraMotionCore.RowStateChanged)
        public void Row(int slot, RowState state, double nowMs)
        {
            if (!Active || slot < 1 || slot > 4) return;
            var s = m_Seats[slot - 1];
            var entered = state == Direction && s.State != Direction;
            s.State = state;
            if (!s.Open || !entered) return;
            s.HeldSince = nowMs;
            Stroke(slot, s);
        }

        // 장면마다: 이어 젓는 횟수와 창 끝을 본다
        public void Tick(double nowMs)
        {
            if (!Active) return;
            for (var slot = 1; slot <= 4; slot++)
            {
                var s = m_Seats[slot - 1];
                while (s.Open && s.State == Direction && nowMs - s.HeldSince >= HeldStrokeMs)
                {
                    s.HeldSince += HeldStrokeMs;
                    Stroke(slot, s);
                }
            }
            if (nowMs - m_Start >= WindowMs) End(CameraLogFormat.CueTimeout);
        }

        // 남은 자리를 그 까닭으로 닫고 지시를 끝낸다(done · timeout · skip · cancel). 이미 끝났으면 아무것도 안 함.
        public void End(string reason)
        {
            if (!Active) return;
            for (var slot = 1; slot <= 4; slot++) Close(slot, m_Seats[slot - 1], reason);
            Active = false;
        }

        // 한 자리라도 횟수를 채웠고, 지금 보이는 자리(tracked)가 모두 채웠다 — 화면을 먼저 넘겨도 된다
        public bool Settled(Func<int, bool> tracked)
        {
            if (!Active) return false;
            var any = false;
            for (var slot = 1; slot <= 4; slot++)
            {
                var s = m_Seats[slot - 1];
                if (s.Done) { any = true; continue; }
                if (tracked == null || tracked(slot)) return false;
            }
            return any;
        }

        void Stroke(int slot, Seat s)
        {
            if (++s.Count < Strokes) return;
            s.Done = true;
            Close(slot, s, CameraLogFormat.CueDone);
        }

        void Close(int slot, Seat s, string reason)
        {
            if (!s.Open) return;
            s.Open = false;
            m_Write(CameraLogFormat.RowCueEndKind, CameraLogFormat.RowCueEnd(slot, Direction, reason));
        }
    }
}
