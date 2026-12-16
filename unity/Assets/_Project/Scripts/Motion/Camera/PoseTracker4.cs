// 카메라 한 장면에서 4명(화면 4자리, 자리마다 한 명)의 몸 관절을 찾는다 — B 방식(Unity 안 MediaPipe)의 핵심.
// 모델 · 계산은 Unity 공식 예제(inference-engine-samples/BlazeDetectionSample/Pose)와 같고, 예제에 없는 것을 MediaPipe처럼 더했다:
//   ① 4자리 칸마다 그림을 잘라 따로 찾기(옆 사람이 안 섞임, people.mjs TILES.seats4와 같은 칸 · 몫)
//   ② 따라가기: 직전 장면 관절의 보조점(33 · 34)으로 다음 장면 관절 상자를 잡고, 사람이 없거나 칸 몫 밖이면 다음 장면에 사람 찾기를 다시
//   ③ 떨림 줄이기: MediaPipe pose_landmark_filtering.pbtxt와 같은 필터
// 같은 계산의 파이썬 판(onnxruntime)과 녹화 630장면으로 비교해 같은 결과를 확인했다(2026-11-03, 관절 위치 차이 어깨너비 0.01~0.02, 3D 손목 8 mm).
// 결과를 기다려 받는다(장면마다 GPU → CPU, RTX 4070 노트북 4자리 약 18 ms).
using System;
using System.Collections.Generic;
using Unity.InferenceEngine;
using Unity.Mathematics;
using UnityEngine;

namespace Noddsay.Motion
{
    // 결과 자료(PoseLandmark · Joint3 · SeatPose)는 PoseTypes.cs. Seats[i] = 원본 영상 왼쪽부터 i번째 칸(화면 거울로는 4 - i번 자리).
    public sealed class PoseTracker4 : IDisposable
    {
        internal const int k_NumAnchors = 2254, k_DetectorSize = 224, k_LandmarkerSize = 256, k_Points = 39;
        const float k_ScoreThreshold = 0.3f, k_PresenceThreshold = 0.3f; // 녹화 도구 · 4명 시험과 같은 기준
        // 칸 몫 여유(2026-11-04 실제 웹캠): 칸 경계 가까이 선 사람이 노를 저으며 몸이 경계를 넘나들 때마다 놓쳐서(1분에 14~15번, 젓는 시간의 15~25%)
        // 이미 따라가던 사람은 어깨 가운데가 몫을 이만큼 넘어도 계속 따라간다. 새로 찾을 때는 몫 안만(칸 그림은 몫보다 0.065 넓어 여유 안쪽이 다 보인다).
        const float k_KeepMargin = 0.05f;
        // 같은 사람: 이웃 두 칸이 잡은 사람의 어깨 가운데가 가로 · 세로 모두 이만큼 안이면 한 사람으로 보고, 어깨 가운데가 몫 밖인 칸 쪽을 놓는다.
        const float k_SameMan = 0.04f;
        // 사람을 새로 찾을 때 '가장 가까운 사람'으로 고를 수 있는 크기 상한(원본 영상 높이 비율, DetectionPicker)
        const float k_MaxNearSize = 1.2f;
        // 자리 주인을 지키는 칸은 주인이 옆 칸 쪽으로 기울어도 칸 그림 끝(몫 + 0.065) 가까이까지 따라간다(S15P31A206-268)
        const float k_OwnedMargin = 0.06f;
        // 주인과 닮은 후보: 엉덩이가 주인 몸 크기의 1.5배 안, 크기가 주인의 0.5~2배
        const float k_OwnerReach = 1.5f, k_OwnerMinSize = 0.5f, k_OwnerMaxSize = 2f;
        const int k_ColorSize = 16; // 몸통 색을 재는 작은 그림 한 변(픽셀)
        static readonly int[] k_TorsoPoints = { 11, 12, 23, 24 }; // 양 어깨 · 양 엉덩이
        // 뺏김 막기(S15P31A206-268, 11-11 시험: 주인이 깊이 숙이거나 쪼그려 앉는 순간 관절이 바로 뒤에 선 사람에게 붙고, 다음 장면 영역도 그 사람을 따라갔다).
        // 주인을 지키는 칸은 다음 장면 영역의 가운데(몸 중심 보조점)를 주인이 똑바로 서 있던 곳(기준점) 둘레에 묶는다:
        //   옆으로 몸 크기의 0.5배, 위로 0.3배, 아래로 1.0배(주저앉기)까지, 영역 크기는 서 있을 때의 0.7~1.3배. 잘라 낸 그림 가운데에 늘 주인이 있게.
        const float k_AnchorSide = 0.5f, k_AnchorUp = 0.3f, k_AnchorDown = 1.0f, k_RoiMin = 0.7f, k_RoiMax = 1.3f, k_AnchorRate = 0.1f;
        // 주인이 숙이거나 주저앉는 중: 몸통이 서 있을 때의 80%보다 짧음 · 고개가 어깨선 아래 · 몸 중심이 기준점보다 몸 크기 0.25배 넘게 아래.
        //   이때는 다음 장면에 사람 찾기를 같이 돌려 주인 기준점에 가장 가까운 후보로 영역을 다시 맞춘다(사람 찾기는 숙인 사람도 잘 찾는다).
        const float k_LowTorso = 0.8f, k_LowDrop = 0.25f;
        const float k_TorsoHealRate = 0.02f, k_TorsoJumpMax = 1.3f; // 서 있을 때 몸통 기준: 머리 들고 똑바로 선데 몸통만 짧으면 2%씩 내려 잡음(1.6배 부풀었으면 약 4초에 풀림) · 한 장면에 30% 넘게 커진 값은 30%까지만

        // 화면 4자리(원본 영상 왼쪽부터): x0, x1, 몫 [이상, 미만)
        static readonly float[][] k_Tiles =
        {
            new[] { 0f, 0.315f, -1e9f, 0.25f }, new[] { 0.185f, 0.565f, 0.25f, 0.5f },
            new[] { 0.435f, 0.815f, 0.5f, 0.75f }, new[] { 0.685f, 1f, 0.75f, 1e9f },
        };

        sealed class SeatState
        {
            public float2? kp1, kp2; // 다음 장면 관절 상자를 잡을 두 점(칸 그림 픽셀, 아래가 0)
            public LowPassArray visibility;
            public OneEuroArray landmarks, world, aux;
            public RenderTexture image;

            public void Lose()
            {
                kp1 = kp2 = null;
                visibility = null; // 놓치면 필터도 처음부터(MediaPipe와 같음)
            }
        }

        readonly float[,] m_Anchors;
        // GPU 일괄 실행(docs/design/android-pose-batch.md): 칸마다 관절 실행기 · 입력을 따로 두고, 사람 찾기는 한 장면 예산(DetectPerFrame)만큼 둔다.
        //   4칸 일을 먼저 다 맡기고 결과는 묶음마다 한 번만 기다린다(폰 GPU는 기다림 한 번에 20~30 ms, 칸마다 기다리면 S26 4인 5~6 fps였다).
        //   칸 사이에 공유하는 판단 상태가 없어(SeatOwner는 자리별) 결과는 칸마다 차례로 하던 때와 같다. Batched = false면 예전 순서(비교 · 되돌리기용).
        //   실행기 · 입력은 PoseWorkers에 묶어 두고, 판이 끝나면 떼어 다음 판에 넘긴다(DetachWorkers, CameraWarm).
        PoseWorkers m_Workers;
        readonly List<Worker> m_Detectors;
        readonly List<Tensor<float>> m_DetectorInputs;
        readonly Worker[] m_Landmarkers;
        readonly Tensor<float>[] m_LandmarkerInputs;
        public bool ReusedWorkers { get; } // 앞 판의 실행기를 이어 받았나(켜기 시간 기록용)
        Worker m_Detector => DetectorSlot(0);                        // 진단 도구용(에디터)
        Tensor<float> m_DetectorInput => m_DetectorInputs[0];
        Worker m_Landmarker => m_Landmarkers[m_CurTile];             // 지금 다루는 칸의 실행기 · 입력
        Tensor<float> m_LandmarkerInput => m_LandmarkerInputs[m_CurTile];
        public bool Batched = true;
        readonly SeatState[] m_State = new SeatState[4];
        readonly bool m_Smooth;

        public SeatPose[] Seats { get; } = { new(), new(), new(), new() };
        public int DetectorCalls { get; private set; }
        // 진단(fps): 단계별 누적 시간(ms)과 횟수 — 관절 모델(그림 만들기+실행 걸기 / 결과 읽기 대기), 사람 찾기, 옷 색 읽기
        public double MsLandmarkSubmit, MsLandmarkWait, MsDetect, MsColor;
        public int NLandmark, NColor;
        /// <summary>사람을 새로 찾을 때 후보 중 칸 몫 안의 가장 크게 보이는(가까운) 사람을 고른다. false면 예전처럼 점수가 가장 높은 사람(비교 시험용).</summary>
        public bool PreferNearest = true;
        /// <summary>사람 찾기를 돌릴 때마다(칸, 결과): 후보 수 · 고른 사람 · 예전 방식이 골랐을 사람. 진단 로그 DET 줄용.</summary>
        public event Action<int, DetectionPicker.Result> Detected;
        /// <summary>자리 주인(S15P31A206-268): 칸마다 한 번 인식한 플레이어를 기억하고 매 장면 그 사람인지 본다. Owners.Enabled = false면 예전 방식.</summary>
        public readonly SeatOwner Owners = new SeatOwner();
        /// <summary>자리 주인 판단(칸, 로그 줄 "등록 · 보류 · 거절 · 교대 …"). 진단 로그 OWN 줄용.</summary>
        public event Action<int, string> OwnerNote;
        /// <summary>주인이 숙이는 동안 사람 찾기로 영역을 다시 맞추기(11-11 녹화에서 1P 숙이기가 47 → 27로 줄어 기본 끔, 비교 시험용).</summary>
        public bool LowAssist;

        readonly SeatPose m_Probe = new SeatPose();          // 주인 검사용(어깨 · 엉덩이 4점만 채움)
        readonly bool[] m_Checked = new bool[4], m_OwnerOk = new bool[4];
        readonly float[] m_UprightAux = new float[4];        // 똑바로 서서 통과한 마지막 장면의 몸 크기(보조점 거리, 칸 그림 픽셀) — 사람 찾기 주인 기준
        readonly float2[] m_Anchor = new float2[4];          // 주인 기준점: 똑바로 서서 통과한 장면의 몸 중심 보조점(칸 그림 픽셀, 아래가 0), 천천히 따라감 — 사람 찾기 주인 기준
        readonly bool[] m_HasAnchor = new bool[4], m_Low = new bool[4];
        readonly float[] m_StandTorso = new float[4];        // 똑바로 섰을 때 화면 몸통 길이(칸 그림 픽셀)

        // ---- 숙이는 동안 영역을 주인에게 붙여 두기(S15P31A206-268 2차, 2026-11-11) ----
        // 11-11 녹화 분석: 뺏김은 주인이 숙이는 0.5~2초 동안만 일어난다(서 있기 · 노 젓기 중 다른 사람 관절 0~2%). 숙이기 초반 3~4장면은 관절이 주인에 붙어
        // 있다가 영역 위쪽으로 뒷사람 머리 · 어깨가 들어오며 뼈대 위쪽부터 넘어가고, 그 뼈대로 다음 영역을 정해 영역이 밀린다. 숙인 주인은 사람 찾기 후보에도
        // 거의 안 잡혀(점수 0.1~0.3, 뒷사람 0.8~0.95) 다시 찾기로는 못 살린다. 선행 실험(뺏긴 28장면, 숙이기 직전 영역 고정): 무가림 1/28, 위 25% 가림 21/28,
        // 37.5% 가림 27/28에서 뼈대가 숙인 주인에 붙었다.
        //   A(RoiKeep): 믿을 수 있는 영역 두 개 — trustedStanding(숙이기 직전, 똑바로 서서 옷 색까지 맞고 직전 장면과 이어진 영역) · trustedLow(숙이기 초반, 관절이
        //      2장면 이어진 것이 확인된 영역). 거절 · 보류 · 사람 없음이 나오면 영역을 버리지 않고 trustedLow → (2번 실패하면) trustedStanding으로 되돌려 다음 장면을 본다.
        //      숙이는 동안 주인 기준(위치 · 크기 · 색)은 갱신하지 않는다(SeatOwner.Take). 믿을 영역이 4초 넘게 오래됐거나 없으면 기존 다시 찾기로.
        //   B(TopCut): 숙이기 전환(고개 내려감 · 몸통 짧아짐)이 직전 통과 장면과 이어지는 것이 확인되면 '보호' 시작 — 관절 입력 256 그림의 위 TopCut만큼을 0으로 지운다.
        //      보호 중 ReleaseEvery 장면마다 가리지 않은 입력으로 한 번 더 보고, 그 결과가 똑바로 선 주인(옷 색 맞음)이면 가림을 풀고 그 결과를 쓴다
        //      (같은 장면의 두 결과는 후보일 뿐, 상태 갱신은 고른 하나로 한 번). 회전각은 보호 중 trustedStanding의 각도(RotationLock). 보호가 6초 넘거나
        //      연속 15장면 실패하면 놓고 다시 찾는다. 거절만으로는 보호를 켜지 않는다(숙이기 전환이 관측된 뒤에만).
        public bool RoiKeep = true;
        public float TopCut = 0.375f;
        public bool RotationLock = true;
        public int ReleaseEvery = 3;
        public int ProtectFrames, UnmaskChecks, Releases, Restores; // 진단
        // 빈 자리 사람 찾기는 한 장면에 DetectPerFrame 자리까지만(돌아가며). 사람 찾기는 자리마다 약 8ms라 빈 자리가 둘이면 장면당 16ms가 더 들어
        //   출발 전 O 확인 화면(자리 둘이 빔)에서 카메라가 끊겨 보였다(11-12 16:03: 빈 자리 2 → 장면당 사람 찾기 2.1번 · 65ms, 경기 중 0.5번 · 49ms)
        public int DetectPerFrame = 2;
        // 오래 빈 자리 사람 찾기 줄이기: 주인을 지키지 않는 자리가 EmptyIdleMs 넘게 비어 있으면 EmptySearchEvery 장면에 한 번만 찾는다(자리마다 엇갈림).
        //   사람 찾기 1번이 약 11ms라, 빈 자리 둘이 매 장면 찾으면 장면당 20ms 넘게 들었다(11-13 측정: rec3 장면당 60ms 중 사람 찾기 19ms).
        //   새 사람이 들어와도 3장면(약 0.25초) 안에 잡힌다. 경기 중 주인을 놓친 자리와 방금 놓친 자리는 매 장면 그대로.
        public int EmptySearchEvery = 3;
        public double EmptyIdleMs = 1000;
        readonly double[] m_LastPresentMs = { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
        // 두 손을 머리 위로 드는 O 요청 중 '몸통 밴드 밖 지우기'(ArmsBand): 관절 입력 크롭(몸이 똑바로 선 좌표, 엉덩이가 가로 가운데)에서
        //   가운데 ± ArmsBandPx 열만 남기고 밖은 0으로 — 바로 뒤 사람의 내린 팔(몸통 양옆)을 지워 플레이어 팔로 붙지 않게. 크롭 · 보조점은 그대로.
        //   밴드는 어깨너비(약 ±20px) + 몸통 길이 0.4(약 23px). 앞 보고 악어박수에서는 바로 뒤 사람이 있을 때 4/15 → 6/15였지만, 악어박수를 몸을 옆으로 돌려
        //   팔을 앞(화면에선 옆)으로 뻗는 동작으로 바꿔(11-13 시험: 바로 뒤 사람 있을 때 앞 보고 4/12 → 옆으로 7/12, 4명 나란히 12/12) 옆으로 뻗은 팔이
        //   밴드에 잘리므로 악어박수에서는 끈다. 독수리 · 상상도 못한 정체도 팔을 옆으로 뻗어 제외.
        public bool ArmsBand = true;
        public int ArmsBandPx = 48;
        public readonly bool[] ArmsUp = new bool[4]; // 칸별: 손 드는 요청이 열려 있나(CameraMotionSource · 재생 도구가 채움)
        // 피하기 요청 중 칸 그림 넓히기(2026-11-22 크리스마스 맵 카메라 시험): 칸마다 정해진 범위만 잘라 보기 때문에(k_Tiles) 옆으로 크게 기울어
        //   머리가 칸 그림 밖으로 나가면 관절이 머리를 못 따라갔다(1P 머리가 영상 0.58까지 갔는데 1P 칸 그림은 0.685~1). 피하기 요청이 열린 칸(Wide,
        //   CameraMotionSource가 채움 — 요청이 끝난 뒤 잠깐 더)은 칸 그림을 양옆으로 WideMargin(영상 가로 비율)만큼 넓히고, 따라가던 사람의 칸 몫 여유도
        //   그만큼 준다. 칸 그림 왼쪽이 바뀌면 칸 그림 좌표로 기억한 상태(따라갈 영역 · 떨림 필터 · 기준점 · 믿을 영역)를 같이 옮긴다(ShiftTile).
        public readonly bool[] Wide = new bool[4];
        public float WideMargin = 0.15f;
        readonly float[] m_TileW = new float[4]; // m_TileX0을 정한 원본 영상 너비(같을 때만 상태를 옮긴다)
        public int ArmsBandFrames; // 진단
        public static bool WantsArmsUp(MotionCode[] codes)
        {
            if (codes == null) return false;
            foreach (var code in codes) if (code == MotionCode.CircleO) return true; // 악어박수(옆으로) · 독수리 · 상상도 못한 정체는 팔을 옆으로 뻗어 밴드 밖이라 제외
            return false;
        }
        // (시도했다 뺀 것, 11-12) 손 올리는 요청 중 관절 크롭을 위로 넓히기(반지름 ×1.16 · 가운데를 머리 쪽으로 0.2): 악어박수 때 머리 위로 든 손이 크롭 밖이라 바로 뒤 사람의
        //   손이 플레이어 손목으로 붙는 것을 막으려 했으나, 넓힌 크롭에서 모델이 내놓는 다음 영역이 자꾸 커져(사람이 크롭 안에서 작아짐) 거리 척도가 흔들리고 주인 검사가 깨졌다.
        //   rec3 재생 악어박수 4/15 → 0/15. 크롭 크기는 모델이 학습된 1.25배를 지켜야 한다.
        //   '팔만 따로 한 번 더'(같은 영역을 머리 쪽으로 0.35 올려 잡은 그림으로 팔 점만 다시 보기)도 시도했다 뺐다: 든 손이 그림 안에 들어와도 모델이 손목을 허리 높이에
        //   찍는다 — 바로 뒤에 바짝 선 사람과 겹치면 팔을 그 사람 것과 섞는 한 사람용 모델의 한계. rec3 재생 악어박수 4/15 그대로. 운영으로(플레이어 바로 뒤에 서지 않기) 막는다.
        readonly bool[] m_DetectNow = new bool[4];
        // 거절 즉시 가림 재확인(A안, S15P31A206-268): 뒷사람으로 넘어가 거절된 장면에서 아직 가리고 있지 않으면 서 있던 영역에 위 TopCut을 가리고 한 번 더 본다.
        //   그 결과가 숙인 주인(낮은 자세 · 서 있던 자리 근처 · 주인 검사 통과)이면 이 장면에 쓰고 보호를 시작한다. 숙이는 순간 뼈대가 한 장면 만에 뒷사람으로
        //   점프하면 '숙이기 전환'을 못 봐 보호가 안 켜졌고, 가리지 않은 다시 찾기는 계속 뒷사람만 내놓아 자리가 비었다(11-12 1P 14번, 0.1~2.5초씩 · 최악 16초).
        public bool RecheckOnReject = true;
        public int Rechecks, RecheckHits; // 진단: 재확인 횟수 · 그중 숙인 주인을 찾은 횟수
        public readonly int[] ReleasesByTile = new int[4], TimeoutsByTile = new int[4], ProtectsByTile = new int[4]; // 진단(칸별)
        /// <summary>숙이기 보호 시작 · 끝(칸, 줄). 시작 "start,까닭(turn · reject · recheck)", 끝 "끝난 방식,보호한 ms,해제 검사 수,못 푼 까닭=수|…"
        /// (끝난 방식 release · timeout · stand · refind · fails). 진단 로그 PROT 줄용 — 보호가 시간 끝으로만 풀리면 해제 검사의 어느 조건이 막았는지 본다.</summary>
        public event Action<int, string> ProtectNote;
        readonly int[] m_ReleaseChecks = new int[4];
        readonly Dictionary<string, int>[] m_ReleaseMiss = { new(), new(), new(), new() };
        const double k_ProtectMaxMs = 6000, k_TrustMaxSec = 4.0;
        const int k_ProtectMaxFails = 15, k_LowConfirm = 2, k_LowFailsToStand = 2;
        const float k_ContHip = 0.2f, k_ContShoulder = 0.35f, k_ContSizeMin = 0.7f, k_ContSizeMax = 1.4f;

        struct Roi { public bool valid; public double t; public float2 kp1, kp2, sh, hip; public float size; }
        readonly Roi[] m_TrustStand = new Roi[4], m_TrustLow = new Roi[4], m_LastAcc = new Roi[4];
        readonly int[] m_LowRun = new int[4], m_ProtectFails = new int[4], m_LowFails = new int[4];
        readonly bool[] m_Protect = new bool[4];
        readonly string[] m_TrustSkip = new string[4]; // 진단: 마지막 통과 장면에서 서 있던 영역을 갱신하지 않은 까닭
        readonly double[] m_ProtectSince = new double[4];
        int m_Frame;
#if UNITY_EDITOR
        // 진단(에디터 전용): 이 칸의 관절 모델 입력 그림(256×256)과 찾은 관절 · 판단을 저장한다(뺏김 장면에서 모델이 무엇을 보는지 확인)
        public int DumpTile = -1;
        public double DumpFromMs, DumpToMs;
        public string DumpDir;
        int m_DumpN;
        string m_DumpLast;
#endif
        int m_CurTile;
#if UNITY_EDITOR
        float[] m_LastRaw; // 마지막 관절 찾기의 입력 그림(256) 좌표 관절(진단용)
        // 진단: 칸마다 최근 2초의 영역(보조점) 기록과 '서 있음' 여부(똑바로 · 고개 듦 · 몸통이 서 있을 때의 85% 이상)
        readonly List<(double t, float2 kp1, float2 kp2, bool standing)>[] m_RoiHist = { new(), new(), new(), new() };
        readonly float[] m_StandTorsoEma = new float[4];
        void RecordRoi(int i, double t, float[] pts, float2 kp1, float2 kp2)
        {
            var sh = new float2(0.5f * (pts[22] + pts[24]), 0.5f * (pts[23] + pts[25]));
            var hip = new float2(0.5f * (pts[46] + pts[48]), 0.5f * (pts[47] + pts[49]));
            var torso = math.distance(sh, hip);
            var up = torso > 1e-3f ? (sh.y - hip.y) / torso : 0;
            var headUp = pts[1] > sh.y;
            var standing = up >= 0.7f && headUp; // (몸통 길이 조건은 뺌: 뒷사람이 잡힌 장면이 평균을 키워 주인의 서 있는 장면을 걸러 냈다)
            if (standing) m_StandTorsoEma[i] = m_StandTorsoEma[i] <= 0 ? torso : math.lerp(m_StandTorsoEma[i], torso, 0.1f);
            var h = m_RoiHist[i];
            h.Add((t, kp1, kp2, standing));
            while (h.Count > 0 && t - h[0].t > 4.0) h.RemoveAt(0);
        }
        // 선행 실험(S15P31A206-268): 이 칸에서 '최소 minAgo초 전에 서 있던' 영역을 고정한 채, 입력 위쪽을 cuts 비율만큼 지우고 관절을 찾아 그림 · 관절을 저장. 추적 상태는 안 건드림
        public string DebugLandmarkProbe(int tile, double t, float[] cuts, string dir, double minAgo = 0.6)
        {
            var h = m_RoiHist[tile];
            var idx = -1;
            for (var k = h.Count - 1; k >= 0; k--) if (h[k].standing && t - h[k].t >= minAgo) { idx = k; break; }
            var tag = $"{t:000.000}_{MotionBrain.SlotOfTile(tile)}P";
            if (idx < 0) { System.IO.File.WriteAllText(System.IO.Path.Combine(dir, tag + "_none.txt"), "no standing roi\n"); return tag + " no standing roi"; }
            var (rt, kp1, kp2, _) = h[idx];
            var img = m_State[tile].image;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            m_CurTile = tile; // 이 칸의 관절 실행기 · 입력을 쓴다
            foreach (var f in cuts)
            {
                var rows = Mathf.RoundToInt(f * k_LandmarkerSize);
                Landmarks(img, kp1, kp2, out _, out _, out _, out var presence, k_NoMask, rows);
                var name = System.IO.Path.Combine(dir, $"{tag}_c{Mathf.RoundToInt(f * 1000):000}");
                WriteInputPng(name + ".png");
                var sb = new System.Text.StringBuilder($"presence {presence.ToString("0.00", inv)} cut {rows} roiAge {(t - rt).ToString("0.00", inv)}\n");
                for (var k = 0; k < k_Points; k++) sb.Append(m_LastRaw[2 * k].ToString("0.0", inv)).Append(',').Append(m_LastRaw[2 * k + 1].ToString("0.0", inv)).Append('\n');
                System.IO.File.WriteAllText(name + ".txt", sb.ToString());
            }
            return tag + $" roi {t - rt:0.00}s ago";
        }
        void WriteInputPng(string path)
        {
            using var inp = m_LandmarkerInput.ReadbackAndClone();
            var a = inp.DownloadToArray();
            var tex = new Texture2D(k_LandmarkerSize, k_LandmarkerSize, TextureFormat.RGB24, false);
            var px = new Color32[k_LandmarkerSize * k_LandmarkerSize];
            for (var y = 0; y < k_LandmarkerSize; y++)
                for (var x = 0; x < k_LandmarkerSize; x++)
                {
                    var o = (y * k_LandmarkerSize + x) * 3;
                    px[(k_LandmarkerSize - 1 - y) * k_LandmarkerSize + x] = new Color32((byte)(Mathf.Clamp01(a[o]) * 255), (byte)(Mathf.Clamp01(a[o + 1]) * 255), (byte)(Mathf.Clamp01(a[o + 2]) * 255), 255);
                }
            tex.SetPixels32(px);
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
#endif
#if UNITY_EDITOR
        // 진단(에디터 전용): 이 칸의 현재 장면(Process 뒤 칸 그림)으로 사람 찾기를 한 번 더 돌려 원시 후보(점수 0.05 이상)를 파일로 남긴다. 추적 상태는 건드리지 않는다.
        // 줄: 앵커, 점수, 엉덩이 x · y(원본 영상 비율, y 아래), 크기(영상 높이 비율), 상자 cx · cy · w · h(검출기 그림 픽셀)
        public void DebugDetectDump(int tile, float W, float H, string path)
        {
            var img = m_State[tile].image;
            if (img == null) return;
            var x0 = m_TileX0[tile];
            var size = Mathf.Max(img.width, img.height);
            var scale = size / (float)k_DetectorSize;
            var M = BlazeUtils.mul(BlazeUtils.TranslationMatrix(0.5f * (new float2(img.width, img.height) + new float2(-size, size))), BlazeUtils.ScaleMatrix(new float2(scale, -scale)));
            BlazeUtils.SampleImageAffine(img, m_DetectorInput, M);
            m_Detector.Schedule(m_DetectorInput);
            using var boxT = (m_Detector.PeekOutput(0) as Tensor<float>).ReadbackAndClone();
            using var scoreT = (m_Detector.PeekOutput(1) as Tensor<float>).ReadbackAndClone();
            var stride = boxT.shape[2];
            var boxes = boxT.DownloadToArray();
            var scores = scoreT.DownloadToArray();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder("anchor,score,hx,hy,size,cx,cy,w,h\n");
            for (var a = 0; a < scores.Length; a++)
            {
                var sc = Sigmoid(scores[a]);
                if (sc < 0.05f) continue;
                float ax = k_DetectorSize * m_Anchors[a, 0], ay = k_DetectorSize * m_Anchors[a, 1];
                var o = a * stride;
                var k1 = BlazeUtils.mul(M, new float2(ax + boxes[o + 4], ay + boxes[o + 5]));
                var k2 = BlazeUtils.mul(M, new float2(ax + boxes[o + 6], ay + boxes[o + 7]));
                sb.Append(a).Append(',').Append(sc.ToString("0.000", inv)).Append(',')
                  .Append(((x0 + k1.x) / W).ToString("0.0000", inv)).Append(',').Append((1 - k1.y / H).ToString("0.0000", inv)).Append(',')
                  .Append((math.distance(k1, k2) / H).ToString("0.0000", inv)).Append(',')
                  .Append((ax + boxes[o]).ToString("0.0", inv)).Append(',').Append((ay + boxes[o + 1]).ToString("0.0", inv)).Append(',')
                  .Append(Mathf.Abs(boxes[o + 2]).ToString("0.0", inv)).Append(',').Append(Mathf.Abs(boxes[o + 3]).ToString("0.0", inv)).Append('\n');
            }
            System.IO.File.WriteAllText(path, sb.ToString());
        }
#endif
        static readonly float4 k_NoMask = new float4(1, 1, 0, 0);
        double m_NowMs;
        RenderTexture m_ColorRT;
        Texture2D m_ColorTex;
        byte[] m_ColorBytes;

        // reuse: 앞 판에서 떼어 둔 실행기(같은 모델 · 같은 실행 방식일 때만 이어 쓴다). 사람 따라가기 상태는 늘 새로 시작한다.
        public PoseTracker4(ModelAsset detector, ModelAsset landmarker, TextAsset anchorsCsv, bool smooth = true, PoseWorkers reuse = null)
        {
            m_Smooth = smooth;
            m_Anchors = BlazeUtils.LoadAnchors(anchorsCsv.text, k_NumAnchors);
            if (reuse != null && reuse.Matches(detector, landmarker)) { m_Workers = reuse; ReusedWorkers = true; }
            else { reuse?.Dispose(); m_Workers = new PoseWorkers(detector, landmarker); }
            m_Detectors = m_Workers.Detectors;
            m_DetectorInputs = m_Workers.DetectorInputs;
            m_Landmarkers = m_Workers.Landmarkers;
            m_LandmarkerInputs = m_Workers.LandmarkerInputs;
            for (var i = 0; i < 4; i++) m_State[i] = new SeatState();
            for (var k = 0; k < Mathf.Max(1, DetectPerFrame); k++) DetectorSlot(k);
        }

        // k번째 사람 찾기 실행기(모자라면 만든다: DetectPerFrame을 늘린 경우)
        Worker DetectorSlot(int k)
        {
            while (m_Detectors.Count <= k) m_Workers.AddDetector();
            return m_Detectors[k];
        }

        // 판이 끝날 때: 실행기 · 입력을 떼어 돌려준다(다음 판이 모델을 다시 읽고 실행기를 다시 만들지 않게). 뗀 뒤 Dispose는 나머지만 정리한다.
        // 맡겨 둔 장면은 먼저 버린다(Abandon) — 다음 판의 첫 결과에 앞 판 장면이 섞이지 않게.
        public PoseWorkers DetachWorkers()
        {
            Abandon();
            var w = m_Workers;
            m_Workers = null;
            return w;
        }

        // 그 칸에서 따라가던 사람을 놓고 다음 장면에 다시 찾는다(뒷사람을 잡고 있는 동안 플레이어가 들어오면 찾을 수 있게).
        public void Forget(int tile)
        {
            if (Pending) { m_ForgetLater[tile] = true; return; } // 맡겨 둔 장면을 마친 뒤 놓는다(그 장면의 판단 중에 영역이 사라지지 않게)
            m_State[tile].Lose();
            LostReason[tile] = "forget";
        }

        // 마지막으로 놓친 까닭(기록용): presence(사람 확률 낮음) · share(어깨 가운데가 칸 몫 + 여유 밖) · detect(새로 찾았는데 없음) · same(옆 칸과 같은 사람) · forget
        //   · hold(자리 주인인지 보류 중) · owner(자리 주인이 아니라 거절)
        public readonly string[] LostReason = new string[4];
        // 마지막 장면의 어깨 가운데(원본 영상 비율, 사람이 없으면 마지막 값)
        public readonly float[] CenterX = new float[4], CenterY = new float[4];

        // ---- 한 장면 늦게 받기(비동기): 게임이 GPU 결과를 기다리지 않게 ----
        // Begin이 사람 찾기 · 4칸 첫 관절을 맡기고 관절 결과 읽기를 요청만 한다. TryComplete가 다음 장면들에서 끝났는지만 보고, 끝났으면 판단까지 마친다.
        //   결과가 올 때까지 새 장면은 받지 않는다(칸 그림을 덮지 않아 옷 색도 같은 장면에서 읽는다). 계산 · 판단 순서는 Process와 같다.
        //   기다리는 곳이 남는 것: 사람 찾기 결과(놓친 칸만, Begin 안) · 드문 추가 관절(새 후보 재시도 · 보호 해제 검사 · 재확인, 마칠 때).
        //   Batched = false(차례 모드)면 Begin이 Process와 같다(바로 마침).
        public bool Pending { get; private set; }
        double m_PendingMs;
        readonly bool[] m_ForgetLater = new bool[4];
        static readonly string[] k_LmOutputs = { "Identity", "Identity_1", "Identity_4" };
        // 끝난 읽기 결과는 그 프레임에만 꺼낼 수 있다(AsyncGPUReadback). 4칸이 다 끝날 때까지 기다렸다 한꺼번에 읽으면 먼저 끝난 칸은 이미 지워져
        //   'Cannot access the data as it is not available'이 났다(2026-11-22 카메라 시험: 경기 2.5분 19번 · 카메라만 켠 5분 89번, 날 때마다 그 장면 판정이 빠짐).
        //   그래서 TryComplete가 매 프레임 볼 때 끝난 출력은 바로 CPU로 복사해 두고(m_Fetched), 첫 관절 읽기(LandmarksRead)는 그 복사본을 쓴다.
        readonly Tensor<float>[,] m_Fetched = new Tensor<float>[4, 3];
        int m_ReadFetched = -1; // 이 칸의 다음 LandmarksRead는 m_Fetched를 쓴다(첫 관절 한 번만)
        public int FetchRetries; // 진단: 끝났다는데 꺼낼 수 없어 다시 요청한 횟수
        const double k_AsyncMaxWaitMs = 500; // 이보다 오래 안 끝나면 기다려서라도 마친다(읽기 요청이 끝나지 않는 일에 대비)

        public void Begin(Texture frame, double timeMs, bool flipY = false)
        {
            if (Pending) return; // 맡긴 장면을 마칠 때까지 새 장면은 받지 않는다
            if (!Batched) { Process(frame, timeMs, flipY); return; }
            Plan(timeMs);
            var timeSec = timeMs / 1000.0;
            for (var i = 0; i < 4; i++) ScheduleDetect(i, frame, flipY);
            for (var i = 0; i < 4; i++) Prepare(i, timeSec);
            for (var i = 0; i < 4; i++)
                if (m_Prep[i].go)
                    foreach (var name in k_LmOutputs) m_Landmarkers[i].PeekOutput(name).ReadbackRequest();
            ClearFetched();
            m_PendingMs = timeMs;
            Pending = true;
        }

        // 맡긴 장면의 관절이 다 왔으면(또는 너무 오래 걸리면) 판단까지 마치고 true. nowMs = 지금 시각(Begin과 같은 시계).
        public bool TryComplete(double nowMs)
        {
            if (!Pending) return false;
            var all = true;
            for (var i = 0; i < 4; i++)
            {
                if (!m_Prep[i].go) continue;
                for (var k = 0; k < k_LmOutputs.Length; k++)
                {
                    if (m_Fetched[i, k] != null) continue;
                    var output = m_Landmarkers[i].PeekOutput(k_LmOutputs[k]) as Tensor<float>;
                    if (!output.IsReadbackRequestDone()) { all = false; continue; }
                    try { m_Fetched[i, k] = output.ReadbackAndClone(); } // 끝난 이 프레임에 꺼낸다
                    catch (InvalidOperationException) { output.ReadbackRequest(); FetchRetries++; all = false; } // 그래도 지워졌으면 다시 요청(출력은 그대로 남아 있다)
                }
            }
            if (!all && nowMs - m_PendingMs < k_AsyncMaxWaitMs) return false;
            Pending = false;
            for (var i = 0; i < 4; i++) { m_ReadFetched = i; Complete(i, m_PendingMs); }
            m_ReadFetched = -1;
            ClearFetched();
            DropSamePerson();
            for (var i = 0; i < 4; i++)
                if (m_ForgetLater[i]) { m_ForgetLater[i] = false; Forget(i); }
            return true;
        }

        // 맡겨 둔 장면을 판단 없이 버린다(카메라를 닫을 때). 자리 결과는 앞 장면 그대로, 미뤄 둔 Forget은 지금 한다.
        public void Abandon()
        {
            if (!Pending) return;
            Pending = false;
            ClearFetched();
            for (var i = 0; i < 4; i++)
                if (m_ForgetLater[i]) { m_ForgetLater[i] = false; Forget(i); }
        }

        // 한 장면 처리. frame = 카메라 원본(거울 아님), timeMs = 그 장면을 받은 시각(필터가 씀), flipY = 웹캠 그림이 위아래로 뒤집혀 오면 true.
        public void Process(Texture frame, double timeMs, bool flipY = false)
        {
            if (Pending) TryComplete(double.PositiveInfinity); // 비동기로 맡긴 장면이 남았으면 먼저 마친다
            Plan(timeMs);
            var timeSec = timeMs / 1000.0;
            if (Batched)
            {
                // 사람 찾기를 다 맡기고 → 칸마다 사람 찾기 결과를 읽어 첫 관절을 맡기고 → 칸마다 관절 결과를 읽어 판단(기다림은 묶음마다 한 번)
                for (var i = 0; i < 4; i++) ScheduleDetect(i, frame, flipY);
                for (var i = 0; i < 4; i++) Prepare(i, timeSec);
                for (var i = 0; i < 4; i++) Complete(i, timeMs);
            }
            else
                for (var i = 0; i < 4; i++) { ScheduleDetect(i, frame, flipY); Prepare(i, timeSec); Complete(i, timeMs); }
            DropSamePerson();
        }

        // 장면 시작: 시각 · 장면 번호, 이번 장면에 사람 찾기를 할 빈 자리, 칸별 표시 초기화
        void Plan(double timeMs)
        {
            m_NowMs = timeMs;
            m_Frame++;
            var budget = Mathf.Max(1, DetectPerFrame);
            for (var k = 0; k < 4; k++) // 빈 자리 중 이번 장면에 사람 찾기를 할 자리: 장면마다 시작 자리를 돌려 공평하게
            {
                var i = (m_Frame + k) % 4;
                var lost = m_State[i].kp1 == null;
                var idle = lost && !(Owners.Enabled && Owners.Guarding(i)) && timeMs - m_LastPresentMs[i] > EmptyIdleMs; // 주인 없는 자리가 1초 넘게 빔
                m_DetectNow[i] = lost && budget > 0 && (!idle || EmptySearchEvery <= 1 || (m_Frame + i) % EmptySearchEvery == 0);
                if (m_DetectNow[i]) budget--;
            }
            for (var i = 0; i < 4; i++) m_Checked[i] = m_OwnerOk[i] = false;
            m_DetectUsed = 0;
        }

        void DropSamePerson()
        {
            // 이웃 칸이 같은 사람을 잡았으면(여유 때문에 생길 수 있음) 놓을 칸을 고른다:
            // 한쪽만 그 사람을 자기 주인으로 통과시켰으면 주인 쪽이 갖고, 아니면 그 사람이 몫 밖인 칸 쪽을 놓는다
            for (var i = 0; i < 3; i++)
            {
                if (!Seats[i].present || !Seats[i + 1].present) continue;
                if (Mathf.Abs(CenterX[i] - CenterX[i + 1]) > k_SameMan || Mathf.Abs(CenterY[i] - CenterY[i + 1]) > k_SameMan) continue;
                var drop = m_OwnerOk[i] != m_OwnerOk[i + 1] ? (m_OwnerOk[i] ? i + 1 : i) : InShare(i, CenterX[i]) ? i + 1 : i;
                m_State[drop].Lose();
                Seats[drop].present = false;
                LostReason[drop] = "same";
            }
        }

        static bool InShare(int i, float cx) => cx >= k_Tiles[i][2] && cx < k_Tiles[i][3];

        // ---- 한 칸 처리 = ScheduleDetect → Prepare → Finish (예전 Track 하나를 GPU 결과 읽는 곳에서 나눔, 계산 · 판단 순서는 그대로) ----
        // 칸마다 Prepare가 Finish에 넘기는 것
        struct Prep
        {
            public bool go;                                  // false = 이 장면은 관절을 안 봄(차례 아님 · 못 찾음, 까닭은 LostReason)
            public bool fresh, guarding, protect;
            public List<(float2 a, float2 b)> alts;         // 새로 찾을 때 주인과 닮은 순서의 후보(최대 3명)
            public int tried, cut, keepX0, keepX1;
            public LmJob job;                                // 맡겨 둔 첫 관절
        }
        // 맡겨 둔 관절 실행(결과를 읽어 칸 그림 좌표로 되돌릴 때 필요한 것)
        struct LmJob { public float2x3 M2; public float theta; public double submitMs; }
        readonly Prep[] m_Prep = new Prep[4];
        readonly int[] m_DetectSlot = new int[4], m_TileX0 = new int[4];
        int m_DetectUsed;
        float m_FrameW, m_FrameH;

        // 칸 그림을 자르고, 이 장면에 사람 찾기를 할 칸이면 실행을 맡긴다(결과는 Prepare에서 읽음)
        void ScheduleDetect(int i, Texture frame, bool flipY)
        {
            var st = m_State[i];
            float W = frame.width, H = frame.height;
            m_FrameW = W; m_FrameH = H;
            var tile = k_Tiles[i];
            float left = tile[0], right = tile[1];
            if (Wide[i]) { left = Mathf.Max(0f, left - WideMargin); right = Mathf.Min(1f, right + WideMargin); }
            var x0 = Mathf.RoundToInt(left * W);
            var tw = Mathf.RoundToInt(right * W) - x0;
            if (m_TileW[i] == W && m_TileX0[i] != x0) ShiftTile(i, m_TileX0[i] - x0);
            m_TileX0[i] = x0;
            m_TileW[i] = W;
            if (st.image == null || st.image.width != tw || st.image.height != (int)H)
            {
                if (st.image != null) st.image.Release();
                st.image = new RenderTexture(tw, (int)H, 0);
            }
            Graphics.Blit(frame, st.image, new Vector2(tw / W, flipY ? -1f : 1f), new Vector2(x0 / W, flipY ? 1f : 0f));
            m_DetectSlot[i] = -1;
            if (st.kp1 == null && m_DetectNow[i])
            {
                m_DetectSlot[i] = m_DetectUsed++;
                DetectSchedule(m_DetectSlot[i], st.image);
            }
        }

        // 칸 그림 왼쪽이 dx 픽셀만큼 옮겨졌다(새 좌표 = 예전 + dx): 칸 그림 좌표로 기억한 상태를 같이 옮긴다
        void ShiftTile(int i, int dx)
        {
            var d = new float2(dx, 0);
            var st = m_State[i];
            if (st.kp1.HasValue) st.kp1 = st.kp1.Value + d;
            if (st.kp2.HasValue) st.kp2 = st.kp2.Value + d;
            st.landmarks?.ShiftEven(dx);
            st.aux?.ShiftEven(dx);
            if (m_HasAnchor[i]) m_Anchor[i] += d;
            ShiftRoi(ref m_TrustStand[i], d);
            ShiftRoi(ref m_TrustLow[i], d);
            ShiftRoi(ref m_LastAcc[i], d);
#if UNITY_EDITOR
            var h = m_RoiHist[i];
            for (var k = 0; k < h.Count; k++) h[k] = (h[k].t, h[k].kp1 + d, h[k].kp2 + d, h[k].standing);
#endif
        }

        static void ShiftRoi(ref Roi r, float2 d) { r.kp1 += d; r.kp2 += d; r.sh += d; r.hip += d; }

        // 사람 찾기 결과를 읽어 따라갈 사람을 정하고(새로 찾는 칸), 보호 · 가림을 정한 뒤 첫 관절 실행을 맡긴다
        void Prepare(int i, double timeSec)
        {
            m_CurTile = i;
            ref var p = ref m_Prep[i];
            p = default;
            var st = m_State[i];
            var img = st.image;
            float W = m_FrameW;
            var x0 = m_TileX0[i];
            if (st.kp1 == null && !m_DetectNow[i])
            {
                if (LostReason[i] == null) LostReason[i] = "wait"; // 이번 장면은 다른 빈 자리 차례(사람 찾기 예산)
                return;
            }
            if (st.kp1 == null)
            {
                DetectorCalls++;
                p.alts = new List<(float2, float2)>();
                if (!Detect(i, m_DetectSlot[i], img, W, x0, out var a, out var b, p.alts))
                {
                    if (LostReason[i] == null) LostReason[i] = "detect";
                    return;
                }
                p.fresh = true;
                st.kp1 = a;
                st.kp2 = b;
                p.tried = 1;
                EndProtect(i, timeSec, "refind"); // 새로 찾았으면 보호는 끝(믿을 영역은 남겨 둔다)
            }

            var guarding = Owners.Enabled && Owners.Guarding(i);
            var protect = guarding && m_Protect[i];
            if (protect && timeSec * 1000 - m_ProtectSince[i] > k_ProtectMaxMs)
            {
                // 너무 오래 보호(옷 색이 경계선인 사람은 해제 검사를 못 넘긴다): 놓지 않고 서 있던 영역에서 가림 없이 이어 본다 — 주인 검사는 그대로 돈다
                EndProtect(i, timeSec, "timeout");
                TimeoutsByTile[i]++;
                if (m_TrustStand[i].valid) { st.kp1 = m_TrustStand[i].kp1; st.kp2 = m_TrustStand[i].kp2; }
                protect = false;
            }
            if (protect && RotationLock && m_TrustStand[i].valid) LockRotation(i, st);
            var cut = protect && TopCut > 0 ? Mathf.RoundToInt(TopCut * k_LandmarkerSize) : 0;
            int keepX0 = 0, keepX1 = 0; // 손 드는 요청 중: 몸통 밴드 밖 지우기
            if (ArmsBand && ArmsUp[i]) { keepX0 = k_LandmarkerSize / 2 - ArmsBandPx; keepX1 = k_LandmarkerSize / 2 + ArmsBandPx; ArmsBandFrames++; }
            if (protect) ProtectFrames++;

            // 1) 관절(보호 중이면 위쪽을 지운 입력): 실행만 맡기고 결과는 Finish에서
            p.go = true;
            p.guarding = guarding;
            p.protect = protect;
            p.cut = cut;
            p.keepX0 = keepX0;
            p.keepX1 = keepX1;
            p.job = LandmarksSchedule(img, st.kp1.Value, st.kp2.Value, k_NoMask, cut, keepX0, keepX1);
        }

        // 칸 하나 마무리: 관절 결과로 판단하고 자리를 채운 뒤, 사람이 안 잡혔으면 주인 없음을 센다(칸 순서대로 불림)
        void Complete(int i, double timeMs)
        {
            Seats[i].present = Finish(i, timeMs / 1000.0);
            if (Seats[i].present) m_LastPresentMs[i] = timeMs;
            if (!m_Checked[i]) Note(i, Owners.Missing(i, timeMs)); // 사람이 안 잡힌 장면: 주인이 3초 넘게 없으면 교대 대기
        }

        bool Finish(int i, double timeSec)
        {
            ref var p = ref m_Prep[i];
            if (!p.go) return false;
            m_CurTile = i;
            var st = m_State[i];
            var img = st.image;
            float W = m_FrameW, H = m_FrameH;
            var tile = k_Tiles[i];
            var x0 = m_TileX0[i];
            var fresh = p.fresh;
            var alts = p.alts;
            var tried = p.tried;
            var guarding = p.guarding;
            var protect = p.protect;
            var cut = p.cut;
            int keepX0 = p.keepX0, keepX1 = p.keepX1;
            LandmarksRead(p.job, out var pts, out var vis, out var world, out var presence, k_NoMask, cut, keepX0, keepX1);
            var fail = Evaluate(i, img, x0, W, H, tile, fresh, pts, world, presence, timeSec, out var obs);
            // 새로 찾은 첫 후보가 주인이 아니면 같은 장면에서 다음 후보도 본다(점수 0.3 이상인 보통 후보들, 최대 3명 — 뒷사람이 먼저 잡혀 주인을 몇 초씩 못 찾던 일을 막는다)
            while (fresh && fail == "owner" && alts != null && tried < alts.Count && tried < 3)
            {
                st.kp1 = alts[tried].a;
                st.kp2 = alts[tried].b;
                tried++;
                Landmarks(img, st.kp1.Value, st.kp2.Value, out var pts3, out var vis3, out var world3, out var presence3, k_NoMask, cut, keepX0, keepX1);
                var fail3 = Evaluate(i, img, x0, W, H, tile, fresh, pts3, world3, presence3, timeSec, out var obs3);
                if (fail3 == "owner" || fail3 == "presence" || fail3 == "share") continue;
                pts = pts3; vis = vis3; world = world3; presence = presence3; obs = obs3; fail = fail3;
                break;
            }
            // 2) 보호 중 해제 검사: 가리지 않은 입력으로 한 번 더 보고, 똑바로 선 주인(옷 색 맞음)이면 그쪽을 쓴다(상태 갱신은 아래에서 한 번)
            if (protect && cut > 0 && m_Frame % Mathf.Max(1, ReleaseEvery) == 0)
            {
                UnmaskChecks++;
                Landmarks(img, st.kp1.Value, st.kp2.Value, out var pts2, out var vis2, out var world2, out var presence2, k_NoMask, 0);
                m_ForceColor = true; // 해제는 옷 색을 실제로 재서 정한다
                var fail2 = Evaluate(i, img, x0, W, H, tile, fresh, pts2, world2, presence2, timeSec, out var obs2);
                m_ForceColor = false;
                // 해제: 가리지 않은 결과가 주인 검사를 통과하고, 똑바로 서 있고, 옷 색이 주인과 어긋나지 않고(못 재면 통과), 서 있던 영역 가까이 있을 때.
                // 못 풀면 처음 걸린 조건을 센다(PROT 줄: 주인 검사 실패 까닭 그대로 · unstable · color · far)
                var why2 = fail2 ?? (!Owners.IsStable(i, obs2) ? "unstable" : Owners.ColorMatch(i, obs2) == false ? "color" : !NearTrusted(i, pts2) ? "far" : null);
                m_ReleaseChecks[i]++;
                if (why2 == null)
                {
                    pts = pts2; vis = vis2; world = world2; presence = presence2; obs = obs2; fail = null;
                    Releases++;
                    ReleasesByTile[i]++;
                    EndProtect(i, timeSec, "release");
                    protect = false;
                }
                else m_ReleaseMiss[i][why2] = m_ReleaseMiss[i].TryGetValue(why2, out var n) ? n + 1 : 1;
            }
            var cx = (x0 + 0.5f * (pts[2 * 11] + pts[2 * 12])) / W;
            // 3) 고른 결과로 주인 상태를 한 번 갱신
            if (Owners.Enabled && fail != "presence" && fail != "share")
            {
                m_Checked[i] = true;
                var d = Owners.Check(i, obs, timeSec * 1000, out var note);
                Note(i, note);
#if UNITY_EDITOR
                if (m_DumpLast != null) { System.IO.File.AppendAllText(m_DumpLast, "decision " + d + " " + (note ?? "") + "\n"); m_DumpLast = null; }
#endif
                fail = d == SeatOwner.Decision.Reject ? "owner" : d == SeatOwner.Decision.Hold ? "hold" : null;
            }
            // 4) 거절 즉시 가림 재확인(A안): 서 있던 영역(최근 4초 안)에 위를 가리고 한 번 더 — 숙인 주인이 나오면 이 장면에 쓰고 보호 시작
            if (fail == "owner" && RecheckOnReject && guarding && TopCut > 0 && (protect || !m_TrustStand[i].valid || timeSec - m_TrustStand[i].t >= k_TrustMaxSec))
                Note(i, "RECHECK," + (protect ? "masked" : "stale-" + (m_TrustStand[i].valid ? (timeSec - m_TrustStand[i].t).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "none") + "-" + (m_TrustSkip[i] ?? "?")) + ",,,,"); // 진단: 재확인을 못 하는 거절(이미 가린 중 · 서 있던 영역이 없거나 4초 넘음 + 마지막으로 갱신을 거른 까닭)
            if (fail == "owner" && RecheckOnReject && guarding && !protect && TopCut > 0 && m_TrustStand[i].valid && timeSec - m_TrustStand[i].t < k_TrustMaxSec)
            {
                Rechecks++;
                var r = m_TrustStand[i];
                Landmarks(img, r.kp1, r.kp2, out var pts4, out var vis4, out var world4, out var presence4, k_NoMask, Mathf.RoundToInt(TopCut * k_LandmarkerSize));
                var fail4 = Evaluate(i, img, x0, W, H, tile, false, pts4, world4, presence4, timeSec, out var obs4);
                var why4 = fail4 ?? (!IsLow(i, obs4, pts4) ? "upright" : !NearTrusted(i, pts4) ? "far" : null);
                if (why4 != null) Note(i, "RECHECK,miss-" + why4 + ",,,,"); // 진단: 가린 결과가 숙인 주인이 아님(presence · share · owner · hold · upright · far)
                if (why4 == null)
                {
                    var d4 = Owners.Check(i, obs4, timeSec * 1000, out var note4);
                    Note(i, note4);
#if UNITY_EDITOR
                    if (m_DumpLast != null) { System.IO.File.AppendAllText(m_DumpLast, "decision " + d4 + " recheck " + (note4 ?? "") + "\n"); m_DumpLast = null; }
#endif
                    Note(i, "RECHECK," + (d4 == SeatOwner.Decision.Accept ? "hit" : "miss-check") + ",,,,");
                    if (d4 == SeatOwner.Decision.Accept)
                    {
                        RecheckHits++;
                        pts = pts4; vis = vis4; world = world4; presence = presence4; obs = obs4;
                        cx = (x0 + 0.5f * (pts[2 * 11] + pts[2 * 12])) / W;
                        st.kp1 = r.kp1;
                        st.kp2 = r.kp2;
                        StartProtect(i, timeSec, "recheck");
                        protect = true;
                        fail = null;
                    }
                }
            }
            if (fail != null)
            {
                if (guarding && RoiKeep && TryRestore(i, st, timeSec))
                {
                    // A: 영역을 버리지 않고 믿을 수 있는 영역으로 되돌려 다음 장면을 본다(이 장면은 놓침)
                    if (++m_ProtectFails[i] > k_ProtectMaxFails) { EndProtect(i, timeSec, "fails"); st.Lose(); }
                }
                else if (fail == "hold")
                {
                    st.kp1 = new float2(pts[66], pts[67]); // 보류: 같은 사람을 계속 보며 자리를 잰다
                    st.kp2 = new float2(pts[68], pts[69]);
                }
                else st.Lose(); // 다음 장면에 다시 찾기
                LostReason[i] = fail;
                CenterX[i] = cx;
                return false;
            }
            m_ProtectFails[i] = 0;
            m_OwnerOk[i] = guarding;
            if (Owners.Enabled && Owners.StateOf(i) != SeatOwner.State.None) UpdateStance(i, obs, pts);
            CenterX[i] = cx;
            CenterY[i] = 1f - 0.5f * (pts[2 * 11 + 1] + pts[2 * 12 + 1]) / H;
            LostReason[i] = null;

            if (m_Smooth)
            {
                if (st.visibility == null)
                {
                    st.visibility = new LowPassArray();
                    st.landmarks = new OneEuroArray(0.05, 80, 1);
                    st.world = new OneEuroArray(0.1, 40, 1);
                    st.aux = new OneEuroArray(0.01, 10, 1);
                }
                // 값 크기 = 1 ÷ 보조점으로 잡은 상자 크기(MediaPipe OBJECT_SCALE_ROI)
                var scale = 1f / Mathf.Max(1e-6f, 2f * math.distance(new float2(pts[66], pts[67]), new float2(pts[68], pts[69])));
                var aux = st.aux.Apply(timeSec, new[] { pts[66], pts[67], pts[68], pts[69] }, scale);
                vis = st.visibility.Apply(vis, 0.1f);
                var body = new float[66];
                Array.Copy(pts, body, 66);
                body = st.landmarks.Apply(timeSec, body, scale);
                Array.Copy(body, pts, 66);
                Array.Copy(aux, 0, pts, 66, 4);
                world = st.world.Apply(timeSec, world);
            }
            st.kp1 = new float2(pts[66], pts[67]); // 다음 장면은 보조점으로 따라가기
            st.kp2 = new float2(pts[68], pts[69]);
#if UNITY_EDITOR
            RecordRoi(i, timeSec, pts, st.kp1.Value, st.kp2.Value);
#endif
            if (guarding) UpdateTrust(i, timeSec, obs, pts, st);
            if (guarding && m_Protect[i]) ClampToTrusted(i, st); // 보호 중: 영역이 흘러가지 않게 서 있던 영역 둘레에 묶는다(11-11 1차 시험에서 영역이 화면 밖까지 흘러갔다)

            var seat = Seats[i];
            for (var k = 0; k < 33; k++)
            {
                seat.landmarks[k] = new PoseLandmark { x = (x0 + pts[2 * k]) / W, y = 1f - pts[2 * k + 1] / H, visibility = vis[k] };
                seat.world[k] = new Joint3(world[3 * k], world[3 * k + 1], world[3 * k + 2]);
            }
            return true;
        }

        // 한 결과를 판정 전 검사(상태는 안 바꿈): 사람 확률 · 칸 몫 · 주인 검사(apply = false). 실패 까닭(presence · share · owner · hold) 또는 null
        string Evaluate(int i, Texture img, int x0, float W, float H, float[] tile, bool fresh, float[] pts, float[] world, float presence, double timeSec, out SeatOwner.Obs obs)
        {
            obs = default;
            var cx = (x0 + 0.5f * (pts[2 * 11] + pts[2 * 12])) / W;
            var margin = Owners.Guarding(i) ? k_OwnedMargin : fresh ? 0f : k_KeepMargin; // 새로 찾은 사람은 몫 안만, 따라가던 사람은 여유까지, 주인을 지키는 칸은 칸 그림 끝 가까이까지
            if (Wide[i] && !fresh) margin = Mathf.Max(margin, WideMargin); // 피하기 중: 옆으로 기운 사람(어깨 가운데가 칸 몫 밖으로 나감)을 놓치지 않게
            if (presence < k_PresenceThreshold) return "presence";
            if (cx < tile[2] - margin || cx >= tile[3] + margin) return "share"; // 칸 몫 밖(옆 사람을 잡음)
            if (!Owners.Enabled) return null; // 주인이 없어도 관측은 쌓아야 등록(O)할 수 있다
            m_ObserveTile = i;
            obs = Observe(img, x0, W, H, pts, world);
            var d = Owners.Check(i, obs, timeSec * 1000, out _, apply: false);
            return d == SeatOwner.Decision.Reject ? "owner" : d == SeatOwner.Decision.Hold ? "hold" : null;
        }

        // 칸 그림을 정사각형으로 맞춰(남는 곳은 0) 사람 찾기 — 예제와 같은 계산. kp1 = 엉덩이 가운데, kp2 = 몸 크기 · 기울기 점.
        // 칸 그림에서 사람 찾기: 후보 중 칸 몫 안에서 가장 크게 보이는 사람(PreferNearest), 몫 안 후보가 없으면 점수가 가장 높은 사람.
        // tile = 칸 번호, W = 원본 영상 너비, x0 = 칸 그림 왼쪽(원본 픽셀)
        static float2x3 DetectMatrix(Texture img, out float scale)
        {
            var size = Mathf.Max(img.width, img.height);
            scale = size / (float)k_DetectorSize;
            return BlazeUtils.mul(BlazeUtils.TranslationMatrix(0.5f * (new float2(img.width, img.height) + new float2(-size, size))), BlazeUtils.ScaleMatrix(new float2(scale, -scale)));
        }

        // 사람 찾기 실행만 맡긴다(slot번 실행기 · 입력). 결과는 Detect에서 읽는다.
        void DetectSchedule(int slot, Texture img)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var worker = DetectorSlot(slot);
            BlazeUtils.SampleImageAffine(img, m_DetectorInputs[slot], DetectMatrix(img, out _));
            worker.Schedule(m_DetectorInputs[slot]);
            MsDetect += sw.Elapsed.TotalMilliseconds;
        }

        bool Detect(int tile, int slot, Texture img, float W, int x0, out float2 kp1, out float2 kp2, List<(float2 a, float2 b)> ranked = null)
        {
            kp1 = kp2 = default;
            var M = DetectMatrix(img, out var scale);
            var swD = System.Diagnostics.Stopwatch.StartNew();
            var worker = m_Detectors[slot];
            using var boxT = (worker.PeekOutput(0) as Tensor<float>).ReadbackAndClone();
            using var scoreT = (worker.PeekOutput(1) as Tensor<float>).ReadbackAndClone();
            var stride = boxT.shape[2];
            var share = k_Tiles[tile];
            bool InShare(float x, float y)
            {
                var p = BlazeUtils.mul(M, new float2(x, y));
                var cx = (x0 + p.x) / W;
                return cx >= share[2] && cx < share[3];
            }
            var boxes = boxT.DownloadToArray();
            var scores = scoreT.DownloadToArray();
            for (var k = 0; k < scores.Length; k++) scores[k] = 1f / (1f + Mathf.Exp(-Mathf.Clamp(scores[k], -100f, 100f))); // 예제 ScoreFiltering과 같은 점수(0~1)
            var h = Mathf.Max(1, img.height);
            // 자리 주인을 지키는 칸(S15P31A206-268): 가장 큰 사람 대신 주인을 마지막으로 본 곳에 가장 가깝고 크기가 비슷한 후보만.
            // 최근에 주인이 아니라고 거절한 위치는 건너뛰고, 맞는 후보가 없으면 아무도 잡지 않는다(다른 사람을 대신 잡지 않음).
            Func<float, float, float, float> ownerCost = null;
            var aux = m_UprightAux[tile];
            if (Owners.Guarding(tile) && aux > 0 && Owners.TryOwnerHip(tile, out var ox, out var oy))
            {
                if (m_HasAnchor[tile]) { ox = (x0 + m_Anchor[tile].x) / W; oy = 1 - m_Anchor[tile].y / h; } // 기준점(주인이 서 있던 곳)이 있으면 그걸로
                var now = m_NowMs;
                ownerCost = (x, y, sz) =>
                {
                    var p = BlazeUtils.mul(M, new float2(x, y)); // 칸 그림 픽셀(아래가 0)
                    double fx = (x0 + p.x) / W, fy = 1 - p.y / h;
                    if (Owners.IsRejected(tile, fx, fy, now)) return float.PositiveInfinity;
                    var dist = Math.Sqrt((fx - ox) * (fx - ox) * W * W + (fy - oy) * (fy - oy) * h * h) / aux; // 주인 몸 크기 단위
                    var ratio = sz * scale / aux;
                    if (dist > k_OwnerReach || ratio < k_OwnerMinSize || ratio > k_OwnerMaxSize) return float.PositiveInfinity;
                    return (float)(dist + Math.Abs(Math.Log(ratio)));
                };
            }
            // 가까운 사람이라도 크기가 화면 높이의 1.2배를 넘으면 헛잡힘으로 본다(플레이어는 0.3~0.5, 카메라 바로 앞도 1 안쪽)
            var r = DetectionPicker.Pick(scores, boxes, stride, m_Anchors, k_DetectorSize, InShare, PreferNearest, k_MaxNearSize * h / scale, ownerCost);
            MsDetect += swD.Elapsed.TotalMilliseconds;
            // 크기를 원본 영상 높이 비율로 바꿔 알린다(검출기 그림 1픽셀 = 칸 그림 scale 픽셀)
            r.Size *= scale / h;
            r.TopSize *= scale / h;
            Detected?.Invoke(tile, r);
            if (r.Anchor < 0 || r.Score < k_ScoreThreshold)
                return false;
            (float2, float2) Kp(int o)
            {
                var anchor = k_DetectorSize * new float2(m_Anchors[o, 0], m_Anchors[o, 1]);
                return (BlazeUtils.mul(M, anchor + new float2(boxes[o * stride + 4], boxes[o * stride + 5])),
                    BlazeUtils.mul(M, anchor + new float2(boxes[o * stride + 6], boxes[o * stride + 7])));
            }
            (kp1, kp2) = Kp(r.Anchor);
            if (ranked != null)
            {
                if (r.Ranked != null) foreach (var o in r.Ranked) ranked.Add(Kp(o));
                else ranked.Add((kp1, kp2));
            }
            return true;
        }

        // 관절: 가운데 kp1, 반지름 1.25 × |kp2 − kp1|, 몸이 똑바로 서게 돌린 256 그림 → 39점(칸 그림 픽셀) · 보임 · 3D 관절(돌린 만큼 되돌림) · 사람 있음.
        // keepX0 < keepX1: 출력 그림의 그 가로 열만 남김(손 드는 요청 중 몸통 밴드)
        void Landmarks(Texture img, float2 kp1, float2 kp2, out float[] pts, out float[] vis, out float[] world, out float presence, float4 mask, int cutRows = 0, int keepX0 = 0, int keepX1 = 0)
        {
            var job = LandmarksSchedule(img, kp1, kp2, mask, cutRows, keepX0, keepX1);
            LandmarksRead(job, out pts, out vis, out world, out presence, mask, cutRows, keepX0, keepX1);
        }

        // 관절 실행만 맡긴다(지금 칸 m_CurTile의 실행기 · 입력). 결과는 LandmarksRead에서 같은 칸으로 읽는다.
        LmJob LandmarksSchedule(Texture img, float2 kp1, float2 kp2, float4 mask, int cutRows, int keepX0, int keepX1)
        {
            var delta = kp2 - kp1;
            var radius = 1.25f * math.length(delta);
            var theta = math.atan2(delta.y, delta.x);
            var origin = new float2(0.5f * k_LandmarkerSize, 0.5f * k_LandmarkerSize);
            var s = radius / (0.5f * k_LandmarkerSize);
            var M2 = BlazeUtils.mul(BlazeUtils.mul(BlazeUtils.mul(BlazeUtils.TranslationMatrix(kp1), BlazeUtils.ScaleMatrix(new float2(s, -s))), BlazeUtils.RotationMatrix(0.5f * Mathf.PI - theta)), BlazeUtils.TranslationMatrix(-origin));
            var swL = System.Diagnostics.Stopwatch.StartNew();
            BlazeUtils.SampleImageAffine(img, m_LandmarkerInput, M2, mask, cutRows, keepX0, keepX1);
            m_Landmarker.Schedule(m_LandmarkerInput);
            return new LmJob { M2 = M2, theta = theta, submitMs = swL.Elapsed.TotalMilliseconds };
        }

        void LandmarksRead(LmJob job, out float[] pts, out float[] vis, out float[] world, out float presence, float4 mask, int cutRows = 0, int keepX0 = 0, int keepX1 = 0)
        {
            var M2 = job.M2;
            var theta = job.theta;
            var swL = System.Diagnostics.Stopwatch.StartNew();
            // 비동기로 맡긴 첫 관절이면 TryComplete가 꺼내 둔 복사본(없으면 — 0.5초 넘게 안 끝남 — 여기서 기다려 읽는다)
            var cached = m_ReadFetched == m_CurTile;
            m_ReadFetched = -1;
            using var raw = Output(cached, 0, "Identity");     // (1, 195) = 39 × (x, y, z, 보임, 있음)
            using var pres = Output(cached, 1, "Identity_1");  // (1, 1)
            using var wraw = Output(cached, 2, "Identity_4");  // (1, 117) = 39 × 3D
            MsLandmarkSubmit += job.submitMs; MsLandmarkWait += swL.Elapsed.TotalMilliseconds; NLandmark++;

            pts = new float[2 * k_Points];
            vis = new float[k_Points];
            world = new float[3 * k_Points];
            var phi = 0.5f * Mathf.PI - theta;
            float c = Mathf.Cos(phi), n = Mathf.Sin(phi);
            for (var k = 0; k < k_Points; k++)
            {
                var p = BlazeUtils.mul(M2, new float2(raw[5 * k], raw[5 * k + 1]));
                pts[2 * k] = p.x;
                pts[2 * k + 1] = p.y;
                vis[k] = Sigmoid(raw[5 * k + 3]);
                float wx = wraw[3 * k], wy = wraw[3 * k + 1];
                world[3 * k] = c * wx - n * wy; // MediaPipe처럼 관절 상자를 돌린 만큼 3D 관절을 되돌린다
                world[3 * k + 1] = n * wx + c * wy;
                world[3 * k + 2] = wraw[3 * k + 2];
            }
            presence = Sigmoid(pres[0]);
#if UNITY_EDITOR
            if (m_LastRaw == null) m_LastRaw = new float[2 * k_Points];
            for (var k = 0; k < k_Points; k++) { m_LastRaw[2 * k] = raw[5 * k]; m_LastRaw[2 * k + 1] = raw[5 * k + 1]; }
            if (m_CurTile == DumpTile && DumpDir != null && m_NowMs >= DumpFromMs && m_NowMs <= DumpToMs)
            {
                using var inp = m_LandmarkerInput.ReadbackAndClone();
                var a = inp.DownloadToArray();
                var tex = new Texture2D(k_LandmarkerSize, k_LandmarkerSize, TextureFormat.RGB24, false);
                var px = new Color32[k_LandmarkerSize * k_LandmarkerSize];
                for (var y = 0; y < k_LandmarkerSize; y++)
                    for (var x = 0; x < k_LandmarkerSize; x++)
                    {
                        var o = (y * k_LandmarkerSize + x) * 3;
                        px[(k_LandmarkerSize - 1 - y) * k_LandmarkerSize + x] = new Color32((byte)(Mathf.Clamp01(a[o]) * 255), (byte)(Mathf.Clamp01(a[o + 1]) * 255), (byte)(Mathf.Clamp01(a[o + 2]) * 255), 255);
                    }
                tex.SetPixels32(px);
                var name = System.IO.Path.Combine(DumpDir, $"{m_NowMs / 1000:000.000}_{m_DumpN++:000}");
                System.IO.File.WriteAllBytes(name + ".png", tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                var sb = new System.Text.StringBuilder($"presence {presence:0.00} mask {(mask.x <= mask.z ? 1 : 0)} band {keepX0}-{keepX1}\n");
                for (var k = 0; k < 33; k++) sb.Append($"{raw[5 * k]:0.0},{raw[5 * k + 1]:0.0}\n");
                // 손목 히트맵(Identity_3) 봉우리: 회귀 좌표가 허리로 뭉개져도 히트맵에 진짜 손 자리가 남아 있나 보려고(악어박수 · 뒤에 바짝 선 사람)
                try
                {
                    using var hm = (m_Landmarker.PeekOutput("Identity_3") as Tensor<float>).ReadbackAndClone();
                    var hs = hm.shape; var ha = hm.DownloadToArray();
                    var nhwc = hs.rank == 4 && hs[3] == k_Points; var hh = nhwc ? hs[1] : hs[2]; var Wd = nhwc ? hs[2] : hs[3];
                    sb.Append($"heatmap shape {hs} layout {(nhwc ? "NHWC" : "NCHW")}\n");
                    foreach (var ch in new[] { 15, 16, 13, 14 })
                    {
                        var peaks = new System.Collections.Generic.List<(float v, int x, int y)>();
                        for (var y = 0; y < hh; y++) for (var x = 0; x < Wd; x++)
                        {
                            var val = ha[nhwc ? (y * Wd + x) * k_Points + ch : (ch * hh + y) * Wd + x];
                            var best = true; // 3×3 국소 최댓값
                            for (var dy = -1; dy <= 1 && best; dy++) for (var dx = -1; dx <= 1; dx++)
                            {
                                int yy = y + dy, xx = x + dx; if ((dx == 0 && dy == 0) || yy < 0 || xx < 0 || yy >= hh || xx >= Wd) continue;
                                if (ha[nhwc ? (yy * Wd + xx) * k_Points + ch : (ch * hh + yy) * Wd + xx] > val) { best = false; break; }
                            }
                            if (best) peaks.Add((val, x, y));
                        }
                        peaks.Sort((p1, p2) => p2.v.CompareTo(p1.v));
                        sb.Append($"heat{ch}");
                        for (var q = 0; q < peaks.Count && q < 4; q++) sb.Append($" ({peaks[q].x * k_LandmarkerSize / Wd},{peaks[q].y * k_LandmarkerSize / hh},{peaks[q].v:0.00})");
                        sb.Append('\n');
                    }
                }
                catch (System.Exception ex) { sb.Append("heatmap error " + ex.Message + "\n"); }
                System.IO.File.WriteAllText(name + ".txt", sb.ToString());
                m_DumpLast = name + ".txt";
            }
#endif
        }

        static float Sigmoid(float v) => 1f / (1f + Mathf.Exp(-Mathf.Clamp(v, -100f, 100f)));

        // 사람 찾기 주인 기준(기준점 · 서 있을 때 몸 크기 · 몸통 길이)을 새로 고치고, 지금 숙이거나 주저앉는 중인지 정한다(통과한 장면만)
        void UpdateStance(int i, SeatOwner.Obs obs, float[] pts)
        {
            var center = new float2(pts[66], pts[67]);
            var size = math.distance(center, new float2(pts[68], pts[69]));
            var low = IsLow(i, obs, pts);
            m_Low[i] = low;
            var tp = TorsoPx(pts);
            if (low)
            {
                // 머리를 들고 똑바로 섰는데 몸통만 짧음: 서 있을 때 몸통 기준이 부풀었을 수 있다(11-12 1P: 첫 장면의 긴 뼈대로 기준이 1.6배가 돼 경기 내내 '숙임'으로 굳어
                // 서 있던 영역 · 보호 · 재확인이 모두 죽었다). 장면당 2%씩 내려 잡아 몇 초 안에 풀리게 한다(허리만 굽힌 1초 숙임에는 8%쯤만 움직인다)
                if (!obs.HeadDown && obs.Upright >= SeatOwner.StandUpright && m_StandTorso[i] > 0) m_StandTorso[i] = math.lerp(m_StandTorso[i], tp, k_TorsoHealRate);
                return;
            }
            m_UprightAux[i] = size;
            m_StandTorso[i] = m_StandTorso[i] > 0 ? math.lerp(m_StandTorso[i], math.min(tp, k_TorsoJumpMax * m_StandTorso[i]), k_AnchorRate) : tp;
            m_Anchor[i] = m_HasAnchor[i] ? math.lerp(m_Anchor[i], center, k_AnchorRate) : center;
            m_HasAnchor[i] = true;
        }

        static float TorsoPx(float[] pts) =>
            math.distance(new float2(0.5f * (pts[22] + pts[24]), 0.5f * (pts[23] + pts[25])), new float2(0.5f * (pts[46] + pts[48]), 0.5f * (pts[47] + pts[49])));

        // 숙이거나 주저앉는 중: 고개가 어깨선 아래 · 몸통 방향이 기울어짐 · 몸통이 서 있을 때의 80%보다 짧음
        bool IsLow(int i, SeatOwner.Obs obs, float[] pts) =>
            obs.HeadDown || obs.Upright < SeatOwner.StandUpright || (m_StandTorso[i] > 0 && TorsoPx(pts) < k_LowTorso * m_StandTorso[i]);

        // 통과한 장면으로 믿을 수 있는 영역을 갱신하고, 숙이기 전환이 이어져 보이면 보호를 시작한다
        void UpdateTrust(int i, double t, SeatOwner.Obs obs, float[] pts, SeatState st)
        {
            var cur = new Roi
            {
                valid = true, t = t, kp1 = st.kp1.Value, kp2 = st.kp2.Value,
                sh = new float2(0.5f * (pts[22] + pts[24]), 0.5f * (pts[23] + pts[25])),
                hip = new float2(0.5f * (pts[46] + pts[48]), 0.5f * (pts[47] + pts[49])),
                size = math.distance(st.kp1.Value, st.kp2.Value),
            };
            var last = m_LastAcc[i];
            // 직전 통과 장면과 이어지나: 엉덩이 · 어깨가 몸 크기 비율 안에서 움직였고 크기가 급변하지 않음(머리 · 어깨만 다른 사람 쪽으로 튄 섞인 뼈대를 거른다)
            var cont = !last.valid || t - last.t > 1.0 ? !last.valid
                : math.distance(cur.hip, last.hip) < k_ContHip * last.size && math.distance(cur.sh, last.sh) < k_ContShoulder * last.size
                  && cur.size > k_ContSizeMin * last.size && cur.size < k_ContSizeMax * last.size;
            var low = IsLow(i, obs, pts);
            m_TrustSkip[i] = low ? "low:" + (obs.HeadDown ? "head" : obs.Upright < SeatOwner.StandUpright ? "upright" : "torso" + (m_StandTorso[i] > 0 ? (TorsoPx(pts) / m_StandTorso[i]).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : ""))
                : !cont ? "cont" : !Owners.IsStable(i, obs) ? "stable" : Owners.ColorMatch(i, obs) == false ? "color" : "ok";
            if (!low)
            {
                if (cont && Owners.IsStable(i, obs) && Owners.ColorMatch(i, obs) != false) m_TrustStand[i] = cur;
                m_LowRun[i] = 0;
                m_TrustLow[i].valid = false;
                m_LowFails[i] = 0;
                if (m_Protect[i]) EndProtect(i, t, "stand"); // 똑바로 선 주인으로 통과: 보호 끝
            }
            else
            {
                if (cont)
                {
                    m_LowRun[i]++;
                    if (m_LowRun[i] >= k_LowConfirm) { m_TrustLow[i] = cur; m_LowFails[i] = 0; }
                }
                else m_LowRun[i] = 0;
                if (!m_Protect[i] && m_LowRun[i] >= 1 && (TopCut > 0 || RoiKeep) && m_TrustStand[i].valid && t - m_TrustStand[i].t < k_TrustMaxSec) StartProtect(i, t, "turn");
            }
            m_LastAcc[i] = cur;
        }

        // 거절 · 보류 · 사람 없음: 믿을 수 있는 영역으로 되돌린다(trustedLow → 2번 실패하면 trustedStanding). 없으면 false
        bool TryRestore(int i, SeatState st, double t)
        {
            var lowOk = m_TrustLow[i].valid && m_LowFails[i] < k_LowFailsToStand && t - m_TrustLow[i].t < k_TrustMaxSec;
            var standOk = m_TrustStand[i].valid && t - m_TrustStand[i].t < k_TrustMaxSec;
            if (!standOk) return false; // 서 있던 영역이 없으면 되돌릴 기준이 없다(11-11: 기준 없이 보호가 켜져 영역이 화면 밖으로 흘러갔다)
            var r = lowOk ? m_TrustLow[i] : m_TrustStand[i];
            if (lowOk) m_LowFails[i]++;
            st.kp1 = r.kp1;
            st.kp2 = r.kp2;
            Restores++;
            if (!m_Protect[i] && m_LowRun[i] >= 1 && standOk) StartProtect(i, t, "reject"); // 숙이기 전환이 관측된 뒤의 거절이면 보호(가림)도 시작 — 묶을 기준(서 있던 영역)이 있을 때만
            return true;
        }

        // 보호 중 영역 묶기: 가운데는 서 있던 영역에서 옆 0.5 · 위 0.3 · 아래 1.0 몸 크기 안, 크기는 0.7~1.3배
        void ClampToTrusted(int i, SeatState st)
        {
            var r = m_TrustStand[i];
            if (!r.valid || r.size <= 0 || st.kp1 == null || st.kp2 == null) return;
            var k1 = st.kp1.Value;
            var d = st.kp2.Value - k1;
            k1.x = Mathf.Clamp(k1.x, r.kp1.x - k_AnchorSide * r.size, r.kp1.x + k_AnchorSide * r.size);
            k1.y = Mathf.Clamp(k1.y, r.kp1.y - k_AnchorDown * r.size, r.kp1.y + k_AnchorUp * r.size);
            var len = math.length(d);
            if (len > 1e-3f) d *= Mathf.Clamp(len, k_RoiMin * r.size, k_RoiMax * r.size) / len;
            st.kp1 = k1;
            st.kp2 = k1 + d;
        }

        // 이 관절의 엉덩이가 서 있던 영역의 가운데에서 몸 크기 0.6배 안인가
        bool NearTrusted(int i, float[] pts)
        {
            var r = m_TrustStand[i];
            if (!r.valid || r.size <= 0) return true;
            var hip = new float2(0.5f * (pts[46] + pts[48]), 0.5f * (pts[47] + pts[49]));
            return math.distance(hip, r.hip) < 0.6f * r.size;
        }

        void StartProtect(int i, double t, string why)
        {
            m_Protect[i] = true; m_ProtectSince[i] = t * 1000; m_ProtectFails[i] = 0; ProtectsByTile[i]++;
            m_ReleaseChecks[i] = 0;
            m_ReleaseMiss[i].Clear();
            ProtectNote?.Invoke(i, "start," + why);
        }

        // 보호 중이었으면 PROT 끝 줄: 끝난 방식, 보호한 ms, 해제 검사 수, 못 푼 까닭=수(많은 순, | 구분)
        void EndProtect(int i, double t, string how)
        {
            if (m_Protect[i] && ProtectNote != null)
            {
                var miss = new List<KeyValuePair<string, int>>(m_ReleaseMiss[i]);
                miss.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key));
                var parts = new string[miss.Count];
                for (var k = 0; k < miss.Count; k++) parts[k] = miss[k].Key + "=" + miss[k].Value;
                ProtectNote(i, how + "," + Math.Max(0, t * 1000 - m_ProtectSince[i]).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                    + "," + m_ReleaseChecks[i] + "," + string.Join("|", parts));
            }
            m_Protect[i] = false; m_LowRun[i] = 0;
        }

        // 보호 중 영역의 회전각을 숙이기 직전 서 있던 영역의 각도로(가운데 · 크기는 그대로)
        void LockRotation(int i, SeatState st)
        {
            var d0 = m_TrustStand[i].kp2 - m_TrustStand[i].kp1;
            var len0 = math.length(d0);
            if (len0 < 1e-3f || st.kp1 == null || st.kp2 == null) return;
            var len = math.distance(st.kp1.Value, st.kp2.Value);
            st.kp2 = st.kp1.Value + d0 / len0 * len;
        }

        void Note(int tile, string note)
        {
            if (note != null) OwnerNote?.Invoke(tile, note);
        }

        // 자리 주인 검사에 쓸 한 장면 값(S15P31A206-268): 엉덩이 위치 · 거리 척도 · 화면 몸통 길이 · 어깨너비 · 서 있는 정도(SeatGate와 같은 계산) + 몸통 색.
        // pts = 칸 그림 픽셀(아래가 0), world = 3D 관절(미터)
        int m_ObserveTile;
        bool m_ForceColor; // 이 관측에서는 색을 반드시 잰다(보호 해제 검사 — 색을 안 잰 장면에서 뒷사람이 주인으로 통과해 보호가 풀리던 일을 막는다, 11-12 4P 51~55초)

        SeatOwner.Obs Observe(Texture img, int x0, float W, float H, float[] pts, float[] world)
        {
            foreach (var k in k_TorsoPoints)
            {
                m_Probe.landmarks[k] = new PoseLandmark { x = (x0 + pts[2 * k]) / W, y = 1f - pts[2 * k + 1] / H };
                m_Probe.world[k] = new Joint3(world[3 * k], world[3 * k + 1], world[3 * k + 2]);
            }
            var l = m_Probe.landmarks;
            double ar = H / W;
            double shx = (l[11].x + l[12].x) / 2, shy = (l[11].y + l[12].y) / 2, hx = (l[23].x + l[24].x) / 2, hy = (l[23].y + l[24].y) / 2;
            return new SeatOwner.Obs
            {
                X = shx,
                HipX = hx,
                HipY = hy,
                Scale = SeatGate.ScaleOf(m_Probe, ar),
                Upright = SeatGate.UprightOf(m_Probe, ar),
                HeadDown = 1f - pts[1] / H > shy - 0.02, // 코(0번)가 어깨선보다 아래(화면 위가 0)
                Top = FaceTop(pts, H),
                Head = shy - (1f - pts[1] / H),
                Torso = Math.Sqrt((shx - hx) * (shx - hx) + (shy - hy) * (shy - hy) * ar * ar),
                Shoulder = Math.Sqrt((l[11].x - l[12].x) * (l[11].x - l[12].x) + (l[11].y - l[12].y) * (l[11].y - l[12].y) * ar * ar),
                // 몸통 색: 주인을 따라가는 중이면 칸마다 두 장면에 한 번, 찾는 중이면 매 장면. 읽기(GPU 동기)가 비싸서 보호 중에도 매 장면 읽지 않는다(11-11: 매 장면 읽자 장면당 20 → 50ms)
                Color = m_ForceColor || Owners.StateOf(m_ObserveTile) != SeatOwner.State.Tracking || (m_Frame + m_ObserveTile) % 2 == 0 ? TorsoColor(img, pts) : null,
            };
        }

        // 얼굴 점(0~10번: 코 · 눈 · 귀) 가운데 가장 높은 곳의 y(원본 영상 비율, 아래로 증가) — 박스 규칙(SeatOwner.BoxMargin). 팔은 안 센다(독수리 · 노 젓기에 팔이 박스를 벗어난다)
        static double FaceTop(float[] pts, float H)
        {
            var top = double.MaxValue;
            for (var k = 0; k <= 10; k++) top = Math.Min(top, 1f - pts[2 * k + 1] / H);
            return top;
        }

        // 몸통 색 분포: 양 어깨 · 양 엉덩이로 만든 상자의 안쪽(가로 가운데 50%, 세로 가운데 70%)을 16×16으로 줄여 CPU로 읽는다.
        // 몸통이 화면에서 납작하거나(깊이 숙임) 너무 작으면 null. 관절 결과도 매 장면 CPU로 읽으므로 작은 읽기 하나가 더 붙는 정도다.
        float[] TorsoColor(Texture img, float[] pts)
        {
            float minX = Mathf.Min(Mathf.Min(pts[22], pts[24]), Mathf.Min(pts[46], pts[48]));
            float maxX = Mathf.Max(Mathf.Max(pts[22], pts[24]), Mathf.Max(pts[46], pts[48]));
            float top = 0.5f * (pts[23] + pts[25]), bottom = 0.5f * (pts[47] + pts[49]); // 아래가 0: 어깨가 위(큰 값)
            float w = maxX - minX, h = top - bottom;
            if (w < 8 || h < 8) return null;
            float bx0 = Mathf.Max(0, minX + 0.25f * w), bx1 = Mathf.Min(img.width, maxX - 0.25f * w);
            float by0 = Mathf.Max(0, bottom + 0.15f * h), by1 = Mathf.Min(img.height, top - 0.15f * h);
            if (bx1 - bx0 < 4 || by1 - by0 < 4) return null;
            if (m_ColorRT == null)
            {
                m_ColorRT = new RenderTexture(k_ColorSize, k_ColorSize, 0, RenderTextureFormat.ARGB32);
                m_ColorTex = new Texture2D(k_ColorSize, k_ColorSize, TextureFormat.RGBA32, false);
                m_ColorBytes = new byte[k_ColorSize * k_ColorSize * 4];
            }
            var swC = System.Diagnostics.Stopwatch.StartNew();
            Graphics.Blit(img, m_ColorRT, new Vector2((bx1 - bx0) / img.width, (by1 - by0) / img.height), new Vector2(bx0 / img.width, by0 / img.height));
            var prev = RenderTexture.active;
            RenderTexture.active = m_ColorRT;
            m_ColorTex.ReadPixels(new Rect(0, 0, k_ColorSize, k_ColorSize), 0, 0, false);
            RenderTexture.active = prev;
            var px = m_ColorTex.GetPixels32();
            MsColor += swC.Elapsed.TotalMilliseconds; NColor++;
            for (var k = 0; k < px.Length; k++)
            {
                m_ColorBytes[4 * k] = px[k].r;
                m_ColorBytes[4 * k + 1] = px[k].g;
                m_ColorBytes[4 * k + 2] = px[k].b;
                m_ColorBytes[4 * k + 3] = 255;
            }
            return SeatOwner.Histogram(m_ColorBytes, px.Length);
        }

        // 관절 출력 하나를 CPU 텐서로(쓴 쪽이 Dispose). cached면 꺼내 둔 복사본을 넘겨받는다.
        Tensor<float> Output(bool cached, int k, string name)
        {
            if (cached && m_Fetched[m_CurTile, k] != null)
            {
                var t = m_Fetched[m_CurTile, k];
                m_Fetched[m_CurTile, k] = null;
                return t;
            }
            var output = m_Landmarker.PeekOutput(name) as Tensor<float>;
            try { return output.ReadbackAndClone(); }
            catch (InvalidOperationException) { FetchRetries++; return output.ReadbackAndClone(); } // 끝난 비동기 읽기가 지워졌으면 두 번째는 기다려서 읽는다
        }

        void ClearFetched()
        {
            for (var i = 0; i < 4; i++)
                for (var k = 0; k < k_LmOutputs.Length; k++)
                {
                    m_Fetched[i, k]?.Dispose();
                    m_Fetched[i, k] = null;
                }
        }

        public void Dispose()
        {
            ClearFetched();
            if (m_ColorRT != null) m_ColorRT.Release();
            if (m_ColorTex != null) { if (Application.isPlaying) UnityEngine.Object.Destroy(m_ColorTex); else UnityEngine.Object.DestroyImmediate(m_ColorTex); }
            m_Workers?.Dispose(); // DetachWorkers로 뗐으면 null(다음 판 것)
            m_Workers = null;
            foreach (var st in m_State)
                if (st?.image != null) st.image.Release();
        }
    }
}
