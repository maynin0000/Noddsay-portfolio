// 웃음 점수(웃음 하이라이트용): 자리마다 몸 관절의 얼굴 점(눈 · 입 · 귀)으로 얼굴을 잘라 FER+ 표정 모델에 넣고 '행복' 확률(0~1)을 낸다.
//   모델: Resources/Models/SmileFerPlus.sentis — FER+(emotion-ferplus-8.onnx, ONNX Model Zoo, MIT) 앞에 흑백 변환, 뒤에 softmax를 붙여 fp16으로 줄인 것
//   (만드는 법: Assets/_Project/Editor/SmileModelBuilder.cs). 얼굴 찾기 모델은 따로 안 쓴다(몸 관절이 이미 얼굴 위치를 앎).
//   2026-11-05 녹화(1팀 두 사람, 얼굴 폭 약 50px)를 에디터에서 다시 돌려 파이썬(MediaPipe 얼굴 모델로 찾은 얼굴 + FER+)과 같은 사람끼리 비교:
//   활짝 웃음(MediaPipe 웃음 0.6 이상) 47장면 중 94%에서 행복 0.5 이상(파이썬 98%), 무표정 857장면에서 0.5 이상 2.7%(파이썬 2.1%), 점수 상관 0.89.
//   같은 얼굴 그림을 넣으면 파이썬 FER+(fp32)와 0.02 안으로 같다(fp16 · 그래프 안 흑백 변환 확인).
// 얼굴 하나에 모델 한 번(FER+는 한 번에 한 장만 받음) · GPU → CPU 결과 받기(약 2ms). 게임에서는 ScoreNext로 장면마다 한 명씩 돌아가며 매긴다.
using System;
using System.Diagnostics;
using Unity.InferenceEngine;
using Unity.Mathematics;
using UnityEngine;

namespace Noddsay.Motion
{
    public sealed class SmileScorer : IDisposable
    {
        public const string ModelResource = "Models/SmileFerPlus";
        const int k_Size = 64, k_Happy = 1;
        const int NOSE = 0, L_EYE = 2, R_EYE = 5, L_EAR = 7, R_EAR = 8, L_MOUTH = 9, R_MOUTH = 10;
        const float k_MinVisible = 0.5f;  // 눈 · 입이 이보다 안 보이면(돌아섬 · 가림) 점수를 안 낸다
        // 자르는 정사각형 = 얼굴 폭 × 1.2. 녹화 다시 돌리기에서 1.4 · 1.5 · 1.6 · 1.8(가운데를 아래로 0.05~0.2 옮김 포함)보다 활짝 웃음을 더 잘 맞혔다.
        const float k_Crop = 1.2f;
        const float k_EyeToFace = 2.2f;   // 귀가 안 보이면 얼굴 폭 = 두 눈 사이 × 2.2

        readonly Worker m_Worker;
        readonly Tensor<float> m_Input = new(new TensorShape(1, k_Size, k_Size, 3));

        // 칸 순서(원본 영상 왼쪽부터, PoseTracker4.Seats와 같음). -1 = 이번에 얼굴을 못 봄.
        public readonly float[] Happy = { -1, -1, -1, -1 };
        public float LastMs { get; private set; } // 마지막 Score(4명) · ScoreNext(1명)에 걸린 시간
        int m_Next;

        public SmileScorer(ModelAsset model) => m_Worker = new Worker(ModelLoader.Load(model), MotionBackend.Current);

        // 게임을 켤 때 한 번 돌려 GPU 계산을 준비해 둔다(CameraWarm.Prewarm)
        public void Warm()
        {
            m_Worker.Schedule(m_Input);
            using var p = (m_Worker.PeekOutput() as Tensor<float>).ReadbackAndClone();
        }

        // 앞 판 것을 이어 쓸 때(CameraWarm): 점수만 비운다
        public void Reset()
        {
            for (var i = 0; i < Happy.Length; i++) Happy[i] = -1;
            m_Next = 0;
            LastMs = 0;
        }

        // Resources에서 모델을 찾아 만든다. 모델이 없으면 null(웃음 점수 없이 나머지는 그대로).
        public static SmileScorer TryCreate()
        {
            var asset = Resources.Load<ModelAsset>(ModelResource);
            return asset != null ? new SmileScorer(asset) : null;
        }

        // frame = 카메라 원본(거울 아님, PoseTracker4에 넣은 것), flipY = 웹캠 그림이 위아래로 뒤집혀 오면 true.
        // verdict = 자리 거르기 결과(SeatGate.Verdict): 주면 플레이어 자리만 매긴다(카메라 앞에 앉은 사람 · 뒷사람 얼굴을 플레이어 웃음으로 잡지 않게).
        public void Score(Texture frame, SeatPose[] seats, bool flipY, SeatVerdict[] verdict = null)
        {
            var sw = Stopwatch.StartNew();
            for (var tile = 0; tile < Happy.Length; tile++) ScoreTile(tile, frame, seats, flipY, verdict);
            LastMs = (float)sw.Elapsed.TotalMilliseconds;
        }

        // 다음 플레이어 한 명만 매긴다(장면마다 부르면 4명이 돌아가며 새로 매겨져 한 장면 부담이 작다). 플레이어가 아닌 자리는 바로 -1.
        public void ScoreNext(Texture frame, SeatPose[] seats, bool flipY, SeatVerdict[] verdict = null)
        {
            var sw = Stopwatch.StartNew();
            for (var k = 0; k < Happy.Length; k++)
            {
                var tile = m_Next;
                m_Next = (m_Next + 1) % Happy.Length;
                if (ScoreTile(tile, frame, seats, flipY, verdict)) break;
            }
            LastMs = (float)sw.Elapsed.TotalMilliseconds;
        }

        // 한 자리를 매긴다. 모델을 돌렸으면 true, 얼굴을 못 봐 -1로 두었으면 false.
        bool ScoreTile(int tile, Texture frame, SeatPose[] seats, bool flipY, SeatVerdict[] verdict)
        {
            var s = tile < seats.Length ? seats[tile] : null;
            if (s == null || !s.present || (verdict != null && verdict[tile] != SeatVerdict.Player)
                || !FaceTransform(s.landmarks, frame.width, frame.height, flipY, out var m))
            {
                Happy[tile] = -1;
                return false;
            }
            BlazeUtils.SampleImageAffine(frame, m_Input, m);
            m_Worker.Schedule(m_Input);
            using var p = (m_Worker.PeekOutput() as Tensor<float>).ReadbackAndClone();
            Happy[tile] = p[k_Happy];
            return true;
        }

        // 64×64 얼굴 그림의 픽셀(위가 0) → 원본 텍스처 픽셀(아래가 0) 변환. 얼굴을 못 잡으면 false.
        //   가운데 = 두 눈 가운데와 입 가운데의 중간, 크기 = 얼굴 폭(두 귀 사이, 귀가 안 보이면 두 눈 사이 × 2.2) × 1.2, 두 눈이 수평이 되게 돌림.
        public static bool FaceTransform(PoseLandmark[] lm, int width, int height, bool flipY, out float2x3 m)
        {
            m = default;
            if (lm == null || lm[L_EYE].visibility < k_MinVisible || lm[R_EYE].visibility < k_MinVisible
                || lm[L_MOUTH].visibility < k_MinVisible || lm[R_MOUTH].visibility < k_MinVisible || lm[NOSE].visibility < k_MinVisible)
                return false;
            // 똑바로 선 그림의 픽셀(위가 H, 관절 좌표는 위가 0이라 뒤집음)
            float2 P(int k) => new((float)lm[k].x * width, (float)(1 - lm[k].y) * height);
            float2 le = P(L_EYE), re = P(R_EYE), eyes = 0.5f * (le + re), mouth = 0.5f * (P(L_MOUTH) + P(R_MOUTH));
            var face = k_EyeToFace * math.distance(le, re);
            if (lm[L_EAR].visibility >= k_MinVisible && lm[R_EAR].visibility >= k_MinVisible)
                face = math.max(face, math.distance(P(L_EAR), P(R_EAR)));
            if (face < 8) return false; // 얼굴이 8px도 안 됨(잘못 잡힘)
            var eyeLine = le - re; // 찍힌 사람 왼눈은 원본 영상 오른쪽 → 오른눈에서 왼눈 쪽이 화면 +x
            var theta = math.atan2(eyeLine.y, eyeLine.x);
            var center = 0.5f * (eyes + mouth);
            var k = k_Crop * face / k_Size;
            m = BlazeUtils.mul(BlazeUtils.mul(BlazeUtils.mul(BlazeUtils.TranslationMatrix(center), BlazeUtils.RotationMatrix(theta)),
                BlazeUtils.ScaleMatrix(new float2(k, -k))), BlazeUtils.TranslationMatrix(new float2(-0.5f * k_Size, -0.5f * k_Size)));
            if (flipY) m = BlazeUtils.mul(BlazeUtils.mul(BlazeUtils.TranslationMatrix(new float2(0, height)), BlazeUtils.ScaleMatrix(new float2(1, -1))), m);
            return true;
        }

        public void Dispose()
        {
            m_Worker?.Dispose();
            m_Input?.Dispose();
        }
    }
}
