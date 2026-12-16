// 관절 떨림 줄이기 필터. MediaPipe(mediapipe/util/filtering/one_euro_filter.cc · low_pass_filter.cc)와 같은 계산을 값 배열 단위로 한다.
// 설정값은 mediapipe/modules/pose_landmark/pose_landmark_filtering.pbtxt와 같게 PoseTracker4에서 넣는다.
using System;

namespace Noddsay.Motion
{
    // 저역 필터: 처음 값은 그대로, 다음부터 a × 새 값 + (1 − a) × 이전 결과. 마지막 '입력' 값도 기억한다(One Euro가 속도를 잴 때 씀).
    sealed class LowPassArray
    {
        float[] m_Smoothed, m_Raw;

        public bool HasValue => m_Smoothed != null;
        public float[] Raw => m_Raw;

        // 짝수 칸(x)에 dx를 더한다 — 칸 그림이 넓어지거나 좁아져 좌표 원점이 옮겨질 때(변화량 · 매끄럽게 한 정도는 그대로)
        public void ShiftEven(float dx)
        {
            if (m_Smoothed != null) for (var i = 0; i < m_Smoothed.Length; i += 2) m_Smoothed[i] += dx;
            if (m_Raw != null) for (var i = 0; i < m_Raw.Length; i += 2) m_Raw[i] += dx;
        }

        public float[] Apply(float[] value, float alpha)
        {
            if (m_Smoothed == null)
                m_Smoothed = (float[])value.Clone();
            else
                for (var i = 0; i < value.Length; i++) m_Smoothed[i] = alpha * value[i] + (1 - alpha) * m_Smoothed[i];
            m_Raw = (float[])value.Clone();
            return (float[])m_Smoothed.Clone();
        }

        public float[] Apply(float[] value, float[] alpha)
        {
            if (m_Smoothed == null)
                m_Smoothed = (float[])value.Clone();
            else
                for (var i = 0; i < value.Length; i++) m_Smoothed[i] = alpha[i] * value[i] + (1 - alpha[i]) * m_Smoothed[i];
            m_Raw = (float[])value.Clone();
            return (float[])m_Smoothed.Clone();
        }
    }

    // One Euro 필터: 천천히 움직일 땐 많이 거르고(떨림 제거), 빨리 움직일 땐 덜 거른다(늦지 않게). 값마다 따로 거른다.
    // scale = 값 크기를 맞추는 배수(MediaPipe는 1 ÷ 관절 상자 크기, 3D 관절은 1).
    sealed class OneEuroArray
    {
        readonly double m_MinCutoff, m_Beta, m_DerivateCutoff;
        double m_Frequency = 30, m_LastTime = -1;
        readonly LowPassArray m_X = new(), m_Dx = new();

        public OneEuroArray(double minCutoff, double beta, double derivateCutoff)
        {
            m_MinCutoff = minCutoff;
            m_Beta = beta;
            m_DerivateCutoff = derivateCutoff;
        }

        float Alpha(double cutoff) => (float)(1.0 / (1.0 + (1.0 / (2 * Math.PI * cutoff)) / (1.0 / m_Frequency)));

        /// <summary>x(짝수 칸) 값을 dx만큼 옮긴다. 변화량(속도) 필터는 그대로라 다음 장면이 튀지 않는다.</summary>
        public void ShiftEven(float dx) => m_X.ShiftEven(dx);

        public float[] Apply(double timeSec, float[] value, float scale = 1f)
        {
            if (m_LastTime >= 0)
            {
                if (timeSec <= m_LastTime) return value;
                m_Frequency = 1.0 / (timeSec - m_LastTime);
            }
            m_LastTime = timeSec;

            var dvalue = new float[value.Length];
            if (m_X.HasValue)
                for (var i = 0; i < value.Length; i++) dvalue[i] = (value[i] - m_X.Raw[i]) * scale * (float)m_Frequency;
            var edvalue = m_Dx.Apply(dvalue, Alpha(m_DerivateCutoff));
            var alpha = new float[value.Length];
            for (var i = 0; i < value.Length; i++) alpha[i] = Alpha(m_MinCutoff + m_Beta * Math.Abs(edvalue[i]));
            return m_X.Apply(value, alpha);
        }
    }
}
