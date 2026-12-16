// 판 사이에 카메라 모듈의 비싼 것(관절 실행기 · 웃음 모델 · 켜 둔 웹캠)을 맡아 두는 곳.
// CameraMotionSource는 맵 장면마다 하나라 판이 끝나면 꺼진다. 그때 다 버리면 다음 판 시작 때 모델 읽기 · 실행기 6개 만들기 ·
// 첫 실행 GPU 준비 · 웹캠 다시 열기(WebCamTexture.Play)로 게임이 멈칫했다(2026-11-23 사용자). 꺼질 때 여기 맡기고 다음 판이 켜질 때 찾아간다.
// 아무도 안 찾아가면 웹캠은 IdleStopSeconds 뒤에 끈다(카메라 불이 계속 켜져 있지 않게). 실행기 · 웃음 모델은 게임을 끌 때까지 둔다.
// 첫 판도 멈칫하지 않게 게임을 켤 때(AppBootstrap) Prewarm이 실행기 · 웃음 모델을 만들고 첫 실행을 한 번 돌려 여기 맡겨 둔다(웹캠은 안 켬).
using System;
using System.Diagnostics;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Motion
{
    public static class CameraWarm
    {
        public const float IdleStopSeconds = 120f;
        const int k_WarmDetectors = 2; // PoseTracker4.DetectPerFrame 기본값

        static PoseWorkers s_Workers;
        static SmileScorer s_Smile;
        static WebCamTexture s_Cam;
        static int s_CamLevel;
        static bool s_CamChecked;
        static float s_ParkedAt;
        static bool s_Quitting;
        static Keeper s_Keeper;

        public static bool HasCamera => s_Cam != null;

        // 게임을 켤 때 한 번(AppBootstrap, 첫 화면 전): 관절 실행기 · 웃음 모델을 만들고 빈 입력으로 한 번씩 돌려 맡겨 둔다.
        // 2026-11-23 에디터 시험에서 첫 판 카메라 켜기가 2.2초(첫 인식 GPU 준비 1.7초)였는데, 그 멈춤을 게임 켜는 화면으로 옮긴다. 폰 판은 하지 않는다.
        public static void Prewarm()
        {
            if (s_Quitting || s_Workers != null || Application.platform == RuntimePlatform.Android) return;
            var set = Resources.Load<MotionModelSet>(MotionModelSet.ResourcePath);
            if (set == null || set.poseDetector == null || set.poseLandmarker == null) return;
            var sw = Stopwatch.StartNew();
            PoseWorkers workers = null;
            SmileScorer smile = null;
            try
            {
                Prepare();
                workers = new PoseWorkers(set.poseDetector, set.poseLandmarker);
                BlazeUtils.SampleImageAffine(Texture2D.blackTexture, workers.LandmarkerInputs[0], new float2x3(1, 0, 0, 0, 1, 0)); // 그림 자르기 셰이더도 한 번
                workers.Warm(k_WarmDetectors);
                smile = SmileScorer.TryCreate();
                smile?.Warm();
                Park(workers, smile, null, 0, false);
                UnityEngine.Debug.Log($"[camera] 미리 데우기 {sw.Elapsed.TotalMilliseconds:0}ms(관절 실행기 {workers.Detectors.Count + 4}개 · 웃음 {(smile != null ? "있음" : "없음")})");
            }
            catch (Exception e)
            {
                workers?.Dispose();
                smile?.Dispose();
                UnityEngine.Debug.LogWarning("[camera] 미리 데우기 실패(첫 판에 새로 만듦): " + e.Message);
            }
        }

        // 켜질 때(CameraMotionSource.OnEnable) 미리 만든다: 꺼질 때(장면 내리는 중)는 새 오브젝트를 만들지 않으려고
        public static void Prepare()
        {
            if (s_Keeper != null || s_Quitting) return;
            var go = new GameObject("CameraWarm") { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(go);
            s_Keeper = go.AddComponent<Keeper>();
        }

        // 꺼질 때 맡긴다. 끝내는 중이거나 맡을 곳이 없으면 바로 정리한다. level · checkedSpeed = 웹캠을 연 해상도 단계 · 속도를 이미 쟀는지.
        public static void Park(PoseWorkers workers, SmileScorer smile, WebCamTexture cam, int level, bool checkedSpeed)
        {
            if (s_Quitting || s_Keeper == null)
            {
                workers?.Dispose();
                smile?.Dispose();
                Stop(cam);
                return;
            }
            if (workers != null) { if (s_Workers != workers) s_Workers?.Dispose(); s_Workers = workers; }
            if (smile != null) { if (s_Smile != smile) s_Smile?.Dispose(); s_Smile = smile; }
            if (cam != null)
            {
                if (s_Cam != cam) Stop(s_Cam);
                cam.hideFlags |= HideFlags.DontUnloadUnusedAsset; // 다음 맵 장면을 여는 동안 안 쓰는 자원 정리에 걸리지 않게
                s_Cam = cam; s_CamLevel = level; s_CamChecked = checkedSpeed;
            }
            s_ParkedAt = Time.unscaledTime;
            s_Keeper.enabled = true;
        }

        public static PoseWorkers TakeWorkers() { var w = s_Workers; s_Workers = null; return w; }

        public static SmileScorer TakeSmile()
        {
            var s = s_Smile;
            s_Smile = null;
            s?.Reset();
            return s;
        }

        // 같은 웹캠 · 같은 해상도 단계로 켜져 있으면 그대로 넘긴다(다시 열지 않음). 다르면 맡아 둔 것은 끈다.
        public static WebCamTexture TakeCamera(string device, int level, out bool checkedSpeed)
        {
            checkedSpeed = false;
            var cam = s_Cam;
            s_Cam = null;
            if (cam == null) return null;
            if (cam.deviceName == device && s_CamLevel == level && cam.isPlaying)
            {
                checkedSpeed = s_CamChecked;
                return cam;
            }
            Stop(cam);
            return null;
        }

        static void Stop(WebCamTexture cam)
        {
            if (cam == null) return;
            cam.Stop();
            Object.Destroy(cam);
        }

        static void DisposeAll()
        {
            s_Workers?.Dispose(); s_Workers = null;
            s_Smile?.Dispose(); s_Smile = null;
            Stop(s_Cam); s_Cam = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() // 에디터에서 도메인 다시 읽기 없이 플레이를 다시 시작할 때(앞 플레이 것은 Keeper가 정리함)
        {
            s_Workers = null; s_Smile = null; s_Cam = null; s_Keeper = null; s_Quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }

        static void OnQuitting() { s_Quitting = true; DisposeAll(); }

        sealed class Keeper : MonoBehaviour
        {
            void Update()
            {
                if (s_Cam != null && Time.unscaledTime - s_ParkedAt > IdleStopSeconds) { Stop(s_Cam); s_Cam = null; }
                if (s_Cam == null) enabled = false; // 끌 웹캠이 없으면 쉰다(다음 Park가 깨움). 실행기 · 웃음 모델은 게임을 끌 때 정리
            }

            void OnDestroy()
            {
                DisposeAll();
                if (s_Keeper == this) s_Keeper = null;
            }
        }
    }
}
