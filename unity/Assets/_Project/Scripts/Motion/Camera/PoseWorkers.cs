// 관절 인식 실행기 묶음(사람 찾기 · 칸마다 관절) — PoseTracker4가 쓰고, 판이 끝나면 떼어 다음 판에 넘긴다(CameraWarm).
// 판마다 모델을 다시 읽고(ModelLoader.Load) 실행기 6개를 다시 만들고 첫 실행 때 GPU 계산을 다시 준비하던 것이
// 카메라 켤 때 게임이 멈칫하는 까닭이라(2026-11-23), 한 번 만든 것을 실행 내내 이어 쓴다.
using System;
using System.Collections.Generic;
using Unity.InferenceEngine;

namespace Noddsay.Motion
{
    public sealed class PoseWorkers : IDisposable
    {
        readonly ModelAsset m_DetectorAsset, m_LandmarkerAsset;
        readonly BackendType m_Backend;
        readonly Model m_DetectorModel;
        public readonly List<Worker> Detectors = new();
        public readonly List<Tensor<float>> DetectorInputs = new();
        public readonly Worker[] Landmarkers = new Worker[4];
        public readonly Tensor<float>[] LandmarkerInputs = new Tensor<float>[4];
        bool m_Disposed;

        public PoseWorkers(ModelAsset detector, ModelAsset landmarker)
        {
            m_DetectorAsset = detector;
            m_LandmarkerAsset = landmarker;
            m_Backend = MotionBackend.Current;
            // 사람 찾기 모델은 그대로 돌리고(뒤에 연산을 붙이지 않음) 모든 후보(상자 (1, 2254, 12) · 점수 (1, 2254, 1))를 받아 CPU에서 고른다(DetectionPicker).
            // 예제는 모델 뒤에 '가장 확실한 한 명' 고르기를 붙였지만, 뒷사람을 잡지 않게 후보 중 가장 가까운 사람을 고르려고 바꿨다.
            // (모델 뒤에 Clamp · Sigmoid를 붙인 그래프는 에디터에서 GPU 연산 중 Unity가 꺼졌다 — 2026-11-10, 그래서 그래프는 건드리지 않는다)
            m_DetectorModel = ModelLoader.Load(detector);
            var landmarkerModel = ModelLoader.Load(landmarker);
            for (var i = 0; i < 4; i++)
            {
                Landmarkers[i] = new Worker(landmarkerModel, m_Backend);
                LandmarkerInputs[i] = new Tensor<float>(new TensorShape(1, PoseTracker4.k_LandmarkerSize, PoseTracker4.k_LandmarkerSize, 3));
            }
        }

        // 같은 모델 · 같은 실행 방식(GPU/CPU)이면 이어 쓸 수 있다. 게임을 켤 때 Resources(MotionModelSet)로 읽은 것과 맵 장면이 참조한 것은
        // 같은 파일이라 보통 같은 객체지만, 혹시 따로 읽혀도 이름이 같으면 같은 모델로 본다.
        public bool Matches(ModelAsset detector, ModelAsset landmarker) =>
            !m_Disposed && Same(m_DetectorAsset, detector) && Same(m_LandmarkerAsset, landmarker) && m_Backend == MotionBackend.Current;

        static bool Same(ModelAsset a, ModelAsset b) => a == b || (a != null && b != null && a.name == b.name);

        // 게임을 켤 때 한 번(CameraWarm.Prewarm): 실행기마다 빈 입력으로 한 번 돌려 GPU 계산(첫 실행 약 1.7초, 2026-11-23 에디터)을 준비해 둔다
        public void Warm(int detectors)
        {
            while (Detectors.Count < detectors) AddDetector();
            for (var k = 0; k < Detectors.Count; k++) Run(Detectors[k], DetectorInputs[k]);
            for (var i = 0; i < 4; i++) Run(Landmarkers[i], LandmarkerInputs[i]);
        }

        static void Run(Worker worker, Tensor<float> input)
        {
            worker.Schedule(input);
            using var output = (worker.PeekOutput() as Tensor<float>).ReadbackAndClone();
        }

        public void AddDetector()
        {
            Detectors.Add(new Worker(m_DetectorModel, m_Backend));
            DetectorInputs.Add(new Tensor<float>(new TensorShape(1, PoseTracker4.k_DetectorSize, PoseTracker4.k_DetectorSize, 3)));
        }

        public void Dispose()
        {
            if (m_Disposed) return;
            m_Disposed = true;
            foreach (var w in Detectors) w.Dispose();
            foreach (var t in DetectorInputs) t.Dispose();
            Detectors.Clear();
            DetectorInputs.Clear();
            for (var i = 0; i < 4; i++)
            {
                Landmarkers[i]?.Dispose(); Landmarkers[i] = null;
                LandmarkerInputs[i]?.Dispose(); LandmarkerInputs[i] = null;
            }
        }
    }
}
