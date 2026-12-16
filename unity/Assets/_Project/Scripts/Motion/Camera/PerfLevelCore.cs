// 자동 성능 조절의 단계 정하기(UnityEngine 없이 — 적용은 PerformanceGovernor). 인식이 먼저, 화면은 그다음.
// 2026-11-23 노트북이 배터리로 돌며 관절 추론이 44 → 130ms, 카메라 처리가 초당 18 → 7장으로 떨어져 노 젓기 · 동작이 안 됐다.
// PC 판은 화면 fps 상한이 없어 그래픽카드가 화면을 초당 50~70번 그리느라 인식과 다퉜다(같은 때 무거운 강 맵 77ms · 크리스마스 54ms).
// 그래서 1초마다 '카메라는 장면을 주는데 인식이 못 따라가는지'를 보고, 느리면 한 단계씩 화면 쪽 일을 줄이고 다시 빨라지면 되돌린다.
//   0단계: 화면 60 fps 상한 · 웃음 점수 그대로 · 후처리 그대로
//   1단계: 45 fps · 웃음 점수 2배 드물게
//   2단계: 30 fps · 웃음 점수 3배 드물게 · 후처리 끔
// 그림자는 끄지 않는다: 끄면 모든 물체가 '그림자 없는' 셰이더 변형으로 바뀌어, 에디터는 그걸 컴파일하는 동안 화면을 하늘색 임시 색으로
// 그렸다(2026-11-23 시험, 셰이더 컴파일러 12개가 그 순간 켜짐). 빌드도 처음 바꿀 때 멈칫할 수 있다. 후처리 끄기는 패스만 빠져 셰이더가 안 바뀐다.
// 노 젓기 · 동작 판정과 사람 찾기는 어느 단계에서도 줄이지 않는다.
// 웹캠 자체가 느린 경우(어두운 방에서 C920이 초당 10장만 주는 등)는 인식이 장면을 다 받고 있어(건너뜀 없음) 낮추지 않는다.
// 지연만으로는 낮추지 않는다: 1280×720 초당 10장 웹캠에서 건너뜀 0 · 지연 90ms로 낮춘 적이 있다(같은 시험).
using System;

namespace Noddsay.Motion
{
    public sealed class PerfLevelCore
    {
        public const int MaxLevel = 2;
        public const double SlowFps = 12, SlowSkip = 0.25;                     // 느림: 처리 < 12장/초이고 받은 장면을 25% 넘게 건너뜀(인식이 못 따라감)
        public const double FastFps = 16, FastSkip = 0.05, FastLatencyMs = 50;  // 넉넉함: 처리 ≥ 16장/초 또는 (건너뜀 ≤ 5% 이고 지연 < 50ms)
        public const int SlowNeed = 3, FastNeed = 15;                         // 느림 3번(3초) 이어지면 낮추고, 넉넉함 15번(15초) 이어지면 올린다
        public const double DownGapS = 5;                                      // 낮춘 뒤 다음 낮추기까지 최소(그 단계 효과를 보고)
        public const double RecoverHoldS = 15, MaxRecoverHoldS = 300;           // 바꾼 뒤 올리기까지 최소. 올리자마자 다시 느려지면 두 배씩(최대 5분)
        public const double BounceS = 30, StableS = 120;                       // 올린 뒤 30초 안에 다시 낮추면 '되튐', 2분 동안 안 바뀌면 기다림을 처음으로

        public int Level { get; private set; }
        public string Reason { get; private set; } = "";
        public double RecoverHold => m_Hold;

        int m_Slow, m_Fast;
        double m_LastChange = double.NegativeInfinity, m_LastUp = double.NegativeInfinity, m_Hold = RecoverHoldS;

        // 1초쯤마다 부른다. delivered = 그동안 웹캠이 준 장면, done = 관절까지 끝난 장면, skipped = 앞 장면을 기다리느라 건너뛴 장면,
        // latencyMs = 끝난 장면의 평균 지연(장면을 받고 관절이 나올 때까지, 없으면 NaN), windowS = 잰 시간. 단계가 바뀌면 true.
        public bool Report(double nowS, int delivered, int done, int skipped, double latencyMs, double windowS)
        {
            if (delivered <= 0 && done <= 0) { m_Slow = m_Fast = 0; return false; } // 웹캠 장면이 없음(일시정지 · 다시 여는 중): 판단하지 않는다
            var fps = done / Math.Max(windowS, 1e-3);
            var skip = delivered > 0 ? (double)skipped / delivered : 0;
            var lat = double.IsNaN(latencyMs) ? double.PositiveInfinity : latencyMs;
            var slow = fps < SlowFps && skip >= SlowSkip;
            var fast = !slow && (fps >= FastFps || (skip <= FastSkip && lat < FastLatencyMs));
            m_Slow = slow ? m_Slow + 1 : 0;
            m_Fast = fast ? m_Fast + 1 : 0;
            if (nowS - m_LastChange > StableS) m_Hold = RecoverHoldS;
            var note = $"인식 {fps:0.0}장/초 · 건너뜀 {skipped}/{delivered} · 지연 {(double.IsNaN(latencyMs) ? "-" : latencyMs.ToString("0"))}ms";
            if (m_Slow >= SlowNeed && Level < MaxLevel && nowS - m_LastChange >= DownGapS)
            {
                if (nowS - m_LastUp < BounceS) m_Hold = Math.Min(MaxRecoverHoldS, m_Hold * 2);
                Level++;
                Reason = "느림 · " + note;
                m_LastChange = nowS; m_Slow = m_Fast = 0;
                return true;
            }
            if (m_Fast >= FastNeed && Level > 0 && nowS - m_LastChange >= m_Hold)
            {
                Level--;
                Reason = "회복 · " + note;
                m_LastChange = m_LastUp = nowS; m_Slow = m_Fast = 0;
                return true;
            }
            return false;
        }
    }
}
