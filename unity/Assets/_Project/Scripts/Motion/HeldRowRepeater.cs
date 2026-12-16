using System;

namespace Noddsay.Motion
{
    /// <summary>
    /// RowStateChanged 유지 상태(FORWARD/BACKWARD) → 일정 간격 스트로크 반복. 3D 보트 드라이버와 UI Flow 입력이 같은 규칙을 써요.
    /// 실제로 저을지는 호출자가 준 tryStroke가 정하고(보트의 쿨다운·기절 등), 받아들여졌을 때만 '적용됨'으로 보고해요.
    /// UnityEngine 비의존이라 tests/MotionSignal 에서 시간을 진행시키며 검사할 수 있어요.
    /// </summary>
    public sealed class HeldRowRepeater
    {
        private readonly float[] nextStrokeAt = new float[VisionPlayerState.PlayerCount];

        /// <summary>유지 상태 동안 스트로크를 반복하는 간격(초).</summary>
        public float Interval;

        public HeldRowRepeater(float interval)
        {
            Interval = interval;
        }

        /// <summary>새 유지 상태가 시작됐어요: 다음 Tick에서 바로 한 번 저어요.</summary>
        public void Arm(int player)
        {
            if (player >= 0 && player < nextStrokeAt.Length) nextStrokeAt[player] = float.NegativeInfinity;
        }

        /// <summary>
        /// 매 프레임 호출. 유지 상태인 사람마다 간격이 지났으면 tryStroke를 부르고 결과를 report(사람, 적용 입력, held=true)로 알려요.
        /// isLive는 그 사람의 신호가 살아 있는지(라우터 판정)예요.
        /// </summary>
        public void Tick(VisionPlayerState[] players, Func<VisionPlayerState, bool> isLive, float now,
            Func<VisionPlayerState, StrokeDirection, bool> tryStroke, Action<VisionPlayerState, AppliedInput, bool> report, bool applyBackward)
        {
            foreach (var p in players)
            {
                if (p.HeldRow == RowState.None) continue;
                if (p.HeldRow == RowState.Backward && !applyBackward) continue;
                // GetTracking으로 현재 인식 상태를 확인하므로 프레임 실행 순서와 무관하게 소실된 자리는 젓지 않아요.
                if (!isLive(p)) continue;
                if (now < nextStrokeAt[p.Player]) continue;
                nextStrokeAt[p.Player] = now + Interval;
                var direction = p.HeldRow == RowState.Backward ? StrokeDirection.Backward : StrokeDirection.Forward;
                bool applied = tryStroke(p, direction);
                // 보트가 거부(기절·공중·완주)하면 그 사실을 그대로 보여줘요: 실제로 적용된 값만 표시한다는 원칙.
                report(p, applied ? VisionPlayerState.ToApplied(direction) : AppliedInput.None, true);
            }
        }
    }
}
