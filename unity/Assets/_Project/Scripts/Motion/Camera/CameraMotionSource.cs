// 실제 카메라 모듈(IMotionSource + 선택 영상 IMotionPreviewSource). 씬의 VisionInputRouter.MotionSourceComponent에 이 컴포넌트를 넣으면
// FakeMotionSource 대신 웹캠 인식으로 게임이 움직인다(팀 docs/development/motion-input-handoff.md).
//   웹캠(WebCamTexture, 이 컴포넌트가 하나만 연다) → 장면마다 PoseTracker4(4자리 사람 · 관절, GPU) → CameraMotionCore(판정 · 이벤트).
// 이벤트는 Update(메인 스레드)에서, 그 장면을 받은 시각(capturedAtMs = Time.realtimeSinceStartupAsDouble × 1000)으로 낸다.
// 모델 · 자료: pose_detection.onnx · pose_landmarks_detector_full.onnx(MediaPipe BlazePose, Apache-2.0), anchors.csv, rowing-model.json(노 젓기 숲).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Noddsay.Core;
using Noddsay.Networking;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Noddsay.Motion
{
    [DisallowMultipleComponent, DefaultExecutionOrder(-100)]
    public sealed class CameraMotionSource : MonoBehaviour, IMotionSource, ITeamEscapeSource, ITeamMotionSource, IMotionPreviewSource
    {
        [SerializeField] ModelAsset poseDetector;
        [SerializeField] ModelAsset poseLandmarker;
        [SerializeField] TextAsset anchorsCsv;
        [SerializeField, Tooltip("실험실 train-model.mjs가 만든 노 젓기 모델(rowing-model.json)")] TextAsset rowingModel;
        [SerializeField, Tooltip("설정 화면에서 고른 웹캠(CameraDevicePreference)이 없을 때 쓸 장치 이름, 비우면 첫 번째 웹캠")] string webcamName = "";
        [SerializeField] int requestWidth = 1280, requestHeight = 720, requestFps = 30;
        [SerializeField, Tooltip("자리 주인 고정 추적(S15P31A206-268): O 확인 때 등록한 플레이어를 끝까지 따라간다. 끄면 예전 방식(칸 안의 사람이면 누구든)")]
        bool ownerLock = true;
        [SerializeField, Tooltip("숙이는 동안 관절 영역을 주인에게 붙여 두기(S15P31A206-268): 거절 · 보류 때 믿을 수 있는 영역으로 되돌림")]
        bool roiKeep = true;
        [SerializeField, Range(0f, 0.5f), Tooltip("숙이는 동안 관절 입력 그림의 위쪽을 이 비율만큼 지움(뒷사람 머리 · 어깨). 0이면 안 지움")]
        float topCut = 0.375f;
        [SerializeField, Tooltip("관절 결과를 한 장면 늦게 받기: 게임이 GPU 결과를 기다리지 않는다(PoseTracker4.Begin · TryComplete). 끄면 예전처럼 장면마다 기다림")]
        bool asyncPose = true;

        /// <summary>자리 주인 고정 추적 켜기 · 끄기(시험 · 비교용). 끄면 지금 주인을 모두 잊는다.</summary>
        public bool OwnerLock
        {
            get => ownerLock;
            set
            {
                ownerLock = value;
                if (m_Tracker == null) return;
                m_Tracker.Owners.Enabled = value;
                if (!value) m_Tracker.Owners.Clear();
#if UNITY_EDITOR
                if (m_Verify != null) { m_Verify.Owners.Enabled = value; if (!value) m_Verify.Owners.Clear(); }
#endif
                m_Log?.Event("OWN", "0,SWITCH," + (value ? "on" : "off"));
            }
        }

        // 웹캠이 느리면 해상도를 낮춘다: Logitech C920은 Unity에서 1280×720을 압축 안 된 형식으로 받아 10 fps뿐이고 800×448부터 30 fps(2026-11-04 측정).
        // 첫 장면부터 3초 동안 15 fps가 안 나오면 다음 단계로 다시 연다(켤 때마다 다시 잰다, 저장하지 않음). 노트북 내장 카메라는 1280×720 30 fps.
        // (느린 형식은 10 fps, 정상은 27~31 fps. 켜진 직후 노출을 맞추는 동안 잠깐 느려서 20 fps로 보면 800×448에서도 내려갔다.)
        // 장면 수는 게임 Update에서 세므로(게임 장면 하나에 새 카메라 장면은 하나까지만 보임) 15 fps가 안 나왔어도 다음 때는 결론을 내지 않고 다시 센다:
        //   게임이 0.25초 넘게 멈칫한 장면이 있었다(에디터 멈칫 · 화면 저장 등, 그동안 들어온 장면을 못 셈).
        //   게임 장면 5번 중 4번 넘게 새 카메라 장면이 있었다(게임이 카메라보다 느려 장면을 다 못 셌을 수 있음).
        // 예전에는 게임이 초당 25번 미만이면 무조건 다시 셌는데, 1280×720 인식 때문에 게임이 초당 17번으로 느려진 C920(10 fps)을
        // 끝까지 못 낮췄다(2026-11-05 4인 경기). 그때 카메라 장면은 게임 장면의 57%, 0.25초 넘는 틈이 있었던 3초 구간은 14%.
        static readonly Vector2Int[] k_Fallback = { new(800, 448), new(640, 360) };
        const float k_MinCameraFps = 15f, k_FpsCheckSeconds = 3f, k_MaxStallSeconds = 0.25f, k_MaxCamShare = 0.8f;
        const int k_UseSavedLevel = -1; // OpenCamera: 이 웹캠이 전에 내린 해상도 단계로(CameraDevicePreference.SavedLevel)

        CameraMotionCore m_Core;
        PoseTracker4 m_Tracker;
        WebCamTexture m_Cam;
        string m_Error;
        int m_Level, m_CamFrames, m_GameFrames;
        CameraMotionLog m_Log;
        readonly bool[] m_WasPresent = new bool[4];
        float m_LogFlushAt;
        readonly double[] m_Redetect = new double[4];
        const double k_RedetectMs = 1000; // 뒷사람 · 앉은 사람으로 걸러진 칸은 1초마다 사람을 다시 찾는다(추적기는 한 번 잡은 사람을 놓칠 때까지 따라가서)
        float m_OpenedAt, m_LongestFrame;
        bool m_SpeedChecked;
        bool m_CamReused;          // 이번에 연 웹캠이 앞 판 것을 이어 받은 것(CameraWarm)
        // 켜기 단계별 시간(실행기 · 웃음 모델 · 웹캠, 이어 썼는지)과 첫 결과까지 걸린 시간: Player.log에 한 줄([camera] 켜기)
        string m_Boot = "";
        double m_BootAt;
        bool m_BootFirst;
        bool m_Foldable, m_Unfolded; // 폴더블 폰: 연 카메라가 펼침/접힘 중 어느 상태 것인지(상태가 바뀌면 다시 연다)
        // 웃음 점수(웃음 하이라이트용, SmileScorer): 플레이어 자리만, 0.05초마다 한 명씩 돌아가며(4명이면 한 사람당 초당 약 5번).
        // 4명을 한 번에 매기면 약 7ms가 한 장면에 몰려서 나눴다. 모델(Resources/Models/SmileFerPlus)이 없으면 안 함.
        SmileScorer m_Smile;
        HighlightRecorder m_Highlight; // 경기 동안 웃음 하이라이트를 담는다(웃음 모델이 있을 때만)
        readonly float[] m_SlotSmile = new float[4];
        readonly HighlightPlayer[] m_Players = new HighlightPlayer[2]; // 팀마다 재생 부품(PlayHighlight가 처음 부를 때 만듦)
        double m_NextSmile;
        const double k_SmileMs = 50, k_SmileMsAndroid = 150; // 웃음 점수 한 명을 매기는 간격(폰은 느리게: 한 명 약 14 ms라 fps 손해를 줄임)
        // 경기 하나의 인식 요약(서버 카메라 진단 로그 schema 1). 늘 세고, 로그인했으면 경기 원본과 함께 서버로 보낸다(CameraLogUploader, 끄기 없음).
        CameraRaceStats m_Stats = new(); // 노 젓기 확인 동안은 멈출 수 있는 시계로 새로 만든다(TutorialClock)
        readonly Dictionary<int, double> m_ReqAt = new(); // 요청 번호 → 받은 시각(CANCEL 줄에 요청부터 ms를 남기려고)
        // 팀 아이템 보유(ITEM 줄): 경기 중 이 카메라를 쓰는 경기 무대의 두 팀 보관함을 읽어 바뀐 때만 적는다(게임 코드는 그대로)
        readonly CameraItemWatch m_Items = new();
        readonly List<string> m_ItemNames = new(3);
        Noddsay.Gameplay.RaceStageRoot m_ItemStage;
        Action<string> m_LogItem;
        readonly float[] m_StatSmile = new float[4];
        string m_RaceUser;     // 이 경기 기록을 보낼 계정(수집 안 하면 null)
        RaceMeta m_RaceMeta;
        CameraInfo m_RaceCamera;
        Func<int, TrackingState> m_GetTracking; // 장면마다 새로 만들지 않게
        // 그림자 판정(S15P31A206-259): 경기 동안 후보 기준(Resources/camera-shadow.txt)을 실제 판정기 옆에서 같이 돌려 로그 · 요약에만 남긴다.
        // 후보가 없으면 아무것도 안 돈다. 후보가 있으면 비교용 '지금 기준'을 하나 더 돌린다(판정기 하나에 장면당 약 0.4ms).
        readonly List<CameraShadow> m_Shadows = new();
        readonly HashSet<int> m_LiveHit = new(); // 실제 판정기가 잡은 요청(게임이 거둬도 그림자는 스스로 잡거나 창이 끝날 때까지 봄)
        List<(string name, MoveThresholds thresholds)> m_ShadowCandidates;
        RowingModel m_ShadowModel;

        CameraMotionCore Core => m_Core ??= new CameraMotionCore(RowingModel.FromJson(rowingModel.text), Now);
        static double Now() => Time.realtimeSinceStartupAsDouble * 1000;

        public string Error => m_Error;
        public WebCamTexture Webcam => m_Cam;
        public string CurrentDevice => m_Cam != null ? m_Cam.deviceName : null;
        public static string[] DeviceNames => Array.ConvertAll(WebCamTexture.devices, d => d.name);

        // 웹캠 바꾸기: 고른 장치를 설정 화면과 같은 곳(CameraDevicePreference)에 기억해 다음 실행에도 쓴다. 사람 찾기는 새 장면부터 다시 한다.
        public bool UseDevice(string deviceName)
        {
            if (Array.IndexOf(DeviceNames, deviceName) < 0) return false;
            CameraDevicePreference.Select(deviceName);
            if (isActiveAndEnabled && m_Tracker != null)
            {
                CloseCamera();
                m_Level = k_UseSavedLevel;
                OpenCamera();
            }
            return true;
        }

        // 다음 웹캠으로(카메라 확인 화면의 '카메라 바꾸기' 버튼용). 바꾼 장치 이름, 장치가 없으면 null.
        public string UseNextDevice()
        {
            var names = DeviceNames;
            if (names.Length == 0) return null;
            var next = names[(Array.IndexOf(names, CurrentDevice) + 1) % names.Length];
            return UseDevice(next) ? next : null;
        }
        public MotionBrain Brain => Core.Brain;
        public SeatGate Gate => Core.Gate; // 자리 거르기 판정(칸 순서 = 원본 영상 왼쪽부터, 화면 거울로는 4 - 칸번호 자리)
        public SeatPose[] Seats => m_Tracker?.Seats;
        // 그 자리 플레이어의 웃음 점수(FER+ '행복' 확률 0~1, 0.2초마다 새로), 얼굴을 못 봤거나 플레이어가 아니면 -1
        public float Smile(int playerSlot) => m_Smile != null && playerSlot >= 1 && playerSlot <= 4 ? m_Smile.Happy[MotionBrain.TileOfSlot(playerSlot)] : -1;
        public float SmileMs => m_Smile?.LastMs ?? 0; // 웃음 점수 한 번(한 명)에 걸린 시간

        // ---- 웃음 하이라이트(HighlightRecorder): 경기(RaceSession)가 출발 · 끝 · 그만둠을 알려 준다 ----
        // 경기 끝에 고른 팀별 하이라이트(최대 10초씩, [0] = 1팀 · [1] = 2팀). 카메라 입력이 아니었거나 아직 없으면 null,
        // 그 팀이 웃은 순간이 없었으면 그 팀 Clips가 빈 것.
        public Highlight[] LastHighlights { get; private set; }
        public Highlight TeamHighlight(int team) => LastHighlights != null && team >= 0 && team < LastHighlights.Length ? LastHighlights[team] : null;
        public event Action<Highlight[]> HighlightReady; // 경기 끝에 하이라이트를 다 골랐을 때(메인 스레드)
        public bool HighlightRecording => m_Highlight != null && m_Highlight.Recording;

        // 결과 화면용: 그 팀(0 = 1팀 · 1 = 2팀) 하이라이트를 튼 재생 부품 — Texture를 RawImage.texture에 넣으면 된다(그 팀 쪽 절반, 거울, 반복).
        // 하이라이트가 없거나 그 팀이 웃은 순간이 없으면 null(사진 등 다른 걸 보여 주면 됨).
        public HighlightPlayer PlayHighlight(int team, bool loop = true)
        {
            var hl = TeamHighlight(team);
            if (hl == null || hl.Clips.Count == 0) return null;
            var p = m_Players[team];
            if (p == null)
            {
                var go = new GameObject($"Highlight Player {team + 1}팀");
                go.transform.SetParent(transform, false);
                p = m_Players[team] = go.AddComponent<HighlightPlayer>();
            }
            return p.Play(hl, loop) ? p : null;
        }

        // 결과 화면 '저장' 버튼: 그 팀 하이라이트를 MP4로 다운로드 폴더에 저장한다(재생과 같은 화면, 1~2초 동안 나눠서 함).
        // done(저장한 경로) · 못 하면 done(null)(까닭은 HighlightSaver.LastError). 메인 스레드에서 한 번 불린다.
        public void SaveHighlight(int team, Action<string> done) => HighlightSaver.Save(TeamHighlight(team), done);

        // 결과 화면을 떠날 때: 재생을 멈추고 재생 화면을 놓는다(하이라이트는 다음 경기 시작 때 지워짐)
        public void StopHighlights()
        {
            foreach (var p in m_Players)
                if (p != null) p.Stop();
        }

        public void BeginHighlight()
        {
            StopHighlights();
            LastHighlights = null;
            if (isActiveAndEnabled && m_Highlight != null) m_Highlight.Begin();
        }

        public Highlight[] EndHighlight()
        {
            if (m_Highlight == null || !m_Highlight.Recording) return LastHighlights;
            LastHighlights = m_Highlight.End(Now());
            HighlightReady?.Invoke(LastHighlights);
            return LastHighlights;
        }

        public void CancelHighlight() => m_Highlight?.Cancel();

        // ---- 경기(RaceSession이 출발 · 끝 · 그만둠을 알려 줌): 웃음 하이라이트 + 인식 요약 · 진단 로그 ----
        public void BeginRace(Guid? eventId = null)
        {
            FinishRowingCheck(true); // 화면이 확인을 닫지 않고 출발했으면 여기서 닫는다(경기 기록과 섞이지 않게)
            if (s_PendingTutorials.Count > 0) LinkTutorialLogs(eventId); // 이 경기 앞 튜토리얼 로그를 이 경기 ID로 이어서 보낸다
            BeginHighlight();
            if (!isActiveAndEnabled || m_Tracker == null || m_Log == null) return;
            if (m_Stats.Active) FinishRace(false, null); // 끝 신호 없이 다시 출발: 앞 경기는 그만둔 것
            var id = eventId ?? RaceEventId();
            m_RaceMeta = MakeRaceMeta();
            m_RaceCamera = new CameraInfo
            {
                Name = RaceMeta.Clean(m_Cam != null ? m_Cam.deviceName : null, "unknown"),
                Width = m_Cam != null && m_Cam.width > 16 ? m_Cam.width : requestWidth,
                Height = m_Cam != null && m_Cam.height > 16 ? m_Cam.height : requestHeight,
            };
            m_Stats.Begin(id, DateTimeOffset.Now, Core.GetTracking, Core.GetRow);
            if (CameraLogUploader.TryBegin(id, out m_RaceUser, out var csv) && !m_Log.BeginRace(csv, m_Stats.MetaJson(m_RaceCamera, m_RaceMeta)))
                m_RaceUser = null;
            m_Log.Event("RACE", "begin," + id.ToString("D") + "," + (m_RaceUser != null ? "upload" : "local"));
            // 출발 때 성능 조절 단계 · 전원(배터리면 느려질 수 있음, 2026-11-23). 단계가 바뀌면 LogPerf가 같은 줄을 더 남긴다.
            m_Log.Event("PERF", PerformanceGovernor.Level + ",start," + PerformanceGovernor.PowerName + ",");
            m_ItemStage = FindItemStage();
            m_Items.Reset();
            PollItems(); // 출발 때 보유(ITEM start 줄)
            StartShadows();
        }

        // 후보 기준: Resources/camera-shadow.txt(한 줄에 하나 "이름: 기준=값; …", # 주석, 최대 2개). 처음 한 번만 읽는다.
        List<(string name, MoveThresholds thresholds)> ShadowCandidates()
        {
            if (m_ShadowCandidates != null) return m_ShadowCandidates;
            var errors = new List<string>();
            var asset = Resources.Load<TextAsset>("camera-shadow");
            m_ShadowCandidates = CameraShadow.ParseCandidates(asset != null ? asset.text : null, errors);
            foreach (var e in errors) UnityEngine.Debug.LogWarning("CameraMotionSource: 그림자 판정 후보를 못 써요 " + e);
            return m_ShadowCandidates;
        }

        void StartShadows()
        {
            m_Shadows.Clear();
            m_LiveHit.Clear();
            var candidates = ShadowCandidates();
            if (candidates.Count == 0) return;
            m_ShadowModel ??= RowingModel.FromJson(rowingModel.text);
            var all = new List<(string name, MoveThresholds thresholds)> { (CameraShadow.BaselineName, MoveThresholds.Default) };
            all.AddRange(candidates);
            for (var i = 0; i < all.Count; i++)
            {
                var idx = i;
                var shadow = new CameraShadow(all[i].name, all[i].thresholds, m_ShadowModel) { Log = line => m_Log?.Event("SHADOW", idx + "," + line) };
                m_Shadows.Add(shadow);
                m_Log?.Event("SHADOW", i + ",SET," + all[i].name.Replace(',', ' ') + "," + all[i].thresholds.Diff());
            }
        }

        // 경기 끝: 그림자마다 요약 JSON 객체를 모아 배열로(없으면 null)
        string EndShadows()
        {
            if (m_Shadows.Count == 0) return null;
            var now = Now();
            var parts = new List<string>();
            foreach (var s in m_Shadows) parts.Add(s.End(now));
            m_Shadows.Clear();
            m_LiveHit.Clear();
            return "[" + string.Join(",", parts) + "]";
        }

        public void EndRace() => FinishRace(true, EndHighlight());

        public void AbortRace()
        {
            CancelHighlight();
            FinishRace(false, null);
        }

        void FinishRace(bool completed, Highlight[] highlights)
        {
            if (!m_Stats.Active || m_Log == null || m_Cue != null) return; // 노 젓기 확인 기록은 FinishRowingCheck가 닫는다
            // 경기가 끝나면 자리 주인을 모두 잊는다(다음 경기는 연결 확인의 O로 새로 등록 — 남겨 두면 새 사람이 O를 하기 전에 거절된다).
            // 출발 전 준비를 그만둔 것(경기 기록 없음)으로는 지우지 않는다: 연결 확인에서 등록한 주인이 출발 직전에 사라지지 않게.
            if (m_Tracker != null && m_Tracker.Owners.Enabled)
            {
                m_Tracker.Owners.Clear();
#if UNITY_EDITOR
                m_Verify?.Owners.Clear();
#endif
                m_Log.Event("OWN", "0,CLEAR," + (completed ? "completed" : "aborted"));
            }
            PollItems(); // 끝나기 직전 변화까지
            m_ItemStage = null;
            m_Log.Event("RACE", "end," + (completed ? "completed" : "aborted"));
            var clips = highlights == null ? null : new[] { highlights[0]?.Seconds ?? 0, highlights[1]?.Seconds ?? 0 };
            var id = m_Stats.EventId;
            var summary = m_Stats.End(completed, m_RaceCamera, clips, m_RaceMeta, EndShadows());
            var csv = m_Log.EndRace();
            if (m_RaceUser != null) CameraLogUploader.Enqueue(m_RaceUser, id, summary, csv);
            else CameraLogUploader.Discard(csv);
            m_RaceUser = null;
            LastRaceSummary = summary;
            // 개발용: 요약을 개발용 기록 옆에 남긴다(Logs/camera/race-날짜-시각.json, 서버로 보내지 않아도)
            if (m_Log.Path != null)
                try { File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(m_Log.Path)!, "race-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"), summary); }
                catch (Exception) { }
        }

        public string LastRaceSummary { get; private set; } // 마지막 경기 요약 JSON(개발 확인용), 없으면 null

        // 경기 ID: 업적 저장과 같은 ID(LocalGameClient가 경기 중이면), 아니면 새로
        static Guid RaceEventId()
        {
            try
            {
                var c = AppSession.LocalGame;
                if (c != null && c.Phase == Noddsay.Networking.LocalPlayPhase.Playing && c.EventId != Guid.Empty) return c.EventId;
            }
            catch (Exception) { }
            return Guid.NewGuid();
        }

        // 버전 · 맵: 서버 맵을 골랐으면 그 값, 아니면(오프라인 · 시험) 씬 이름과 local
        static RaceMeta MakeRaceMeta()
        {
            string mapId = null, mapVersion = null, rules = null;
            try
            {
                var c = AppSession.LocalGame;
                if (c != null && c.Phase == Noddsay.Networking.LocalPlayPhase.Playing)
                {
                    var map = c.SelectedMap;
                    mapId = map?.mapId;
                    mapVersion = map?.mapVersion;
                    rules = map?.rulesVersion;
                }
            }
            catch (Exception) { }
            return new RaceMeta
            {
                ClientVersion = RaceMeta.Clean(Application.version, "0"),
                MapId = RaceMeta.Clean(mapId ?? SceneManager.GetActiveScene().name, "unknown"),
                MapVersion = RaceMeta.Clean(mapVersion, "local"),
                RulesVersion = RaceMeta.Clean(rules, "local"),
            };
        }

        // ---- IMotionSource: 이벤트는 CameraMotionCore가 낸다 ----
        public event Action<StrokeEvent> StrokeDetected { add => Core.StrokeDetected += value; remove => Core.StrokeDetected -= value; }
        public event Action<RowStateEvent> RowStateChanged { add => Core.RowStateChanged += value; remove => Core.RowStateChanged -= value; }
        public event Action<GestureEvent> GestureDetected { add => Core.GestureDetected += value; remove => Core.GestureDetected -= value; }
        public event Action<TrackingEvent> TrackingChanged { add => Core.TrackingChanged += value; remove => Core.TrackingChanged -= value; }
        public event Action<Team> TeamEscapeDetected { add => Core.TeamEscapeDetected += value; remove => Core.TeamEscapeDetected -= value; } // 요청 없는 팀 탈출 X
        public event Action<Team, MotionCode> TeamMotionDetected { add => Core.TeamMotionDetected += value; remove => Core.TeamMotionDetected -= value; } // 요청 없는 팀 독수리(S15P31A206-250)
        public MotionStatus Status => Core.Status;
        public TrackingState GetTracking(int playerSlot) => Core.GetTracking(playerSlot);
        public void Request(MotionRequest request)
        {
            if (request != null && request.motionCodes != null)
            {
                m_Log?.Event("REQ", request.requestId + "," + request.playerSlot + "," + request.team + "," + string.Join("|", request.motionCodes) + "," + request.windowMs);
                m_ReqAt[request.requestId] = Now();
                m_OpenReq[request.requestId] = request;
                UpdateCandidateSeats();
                m_Stats.Request(request);
                foreach (var s in m_Shadows) s.Request(request, Now());
            }
            Core.Request(request);
        }
        public void Cancel(int requestId)
        {
            var age = m_ReqAt.TryGetValue(requestId, out var at) ? ((long)(Now() - at)).ToString() : "";
            m_ReqAt.Remove(requestId);
            if (m_OpenReq.Remove(requestId)) UpdateCandidateSeats();
            m_Log?.Event("CANCEL", requestId + "," + age);
            m_Stats.CancelRequest(requestId);
            foreach (var s in m_Shadows) s.Cancel(requestId, Now(), m_LiveHit.Contains(requestId));
            m_LiveHit.Remove(requestId);
            Core.Cancel(requestId);
        }
        public void SetRound(RoundState state)
        {
            m_Log?.Event("ROUND", state.ToString());
            foreach (var s in m_Shadows) s.SetRound(state, Now());
            Core.SetRound(state);
        }
        public string LogPath => m_Log?.Path; // 개발용 인식 기록 파일(에디터 · 개발 빌드), 없으면 null

        // ---- 노 젓기 지시 기록(S15P31A206-284, 모션 인식 자동 개선 파이프라인 S15P31A206-288) ----
        // 출발 준비(카메라 확인) 화면에서 모두 O로 확인한 뒤 "앞으로 3번" → "뒤로 3번"을 지시하는 동안(BeginRowingCheck ~ FinishRowingCheck),
        // 이미 켜진 이 카메라로 관절(P · J) · 판정(F · ROW · TRK)과 노 젓기 지시(RREQ · RREQEND, RowingCueTracker)를 남긴다.
        // 판정은 경기와 같은 판정기(판 Start — 출발 전 대기라 배는 움직이지 않음).
        // 서버로는 경기 로그와 따로 보낸다(서버가 계정 · eventId마다 로그 하나만 받아서): 새 eventId, mapId "Tutorial",
        // 이어진 경기 eventId는 #meta · 요약의 raceEventId(경기를 안 하고 나가면 null). 경기 ID는 출발 때 정해지므로
        // 확인이 끝나면 기록을 잡아 두고(s_PendingTutorials) 경기 출발(BeginRace) 또는 준비를 떠날 때(LinkTutorialLogs(null)) 보낸다.
        // 서버로 보내는 사본은 경기용 사본 자리(CameraMotionLog.BeginRace)를 잠깐 빌려 쓴다 — 확인이 끝난 뒤에만 경기가 출발한다.
        public const string TutorialMapId = "Tutorial";
        RowingCueTracker m_Cue;
        TutorialClock m_TutorialClock;
        DateTime m_CheckOpenedAt;

        // 끝낼 때 멈추는 시계: 경기 출발까지 기다리는 시간이 지시 기록 요약 길이에 들어가지 않게
        sealed class TutorialClock
        {
            readonly Stopwatch m_Sw = Stopwatch.StartNew();
            double? m_Frozen;
            public double Now() => m_Frozen ?? m_Sw.Elapsed.TotalMilliseconds;
            public void Freeze() => m_Frozen ??= m_Sw.Elapsed.TotalMilliseconds;
        }

        sealed class PendingTutorial
        {
            public string User, Csv, DevPath;
            public DateTime OpenedAt;
            public CameraRaceStats Stats;
            public CameraInfo Camera;
            public RaceMeta Meta;
            public bool Completed;
        }
        static readonly List<PendingTutorial> s_PendingTutorials = new();

        // 도메인 다시 읽기를 끈 에디터 플레이에서 지난 플레이의 기록이 남지 않게
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPendingTutorials()
        {
            foreach (var p in s_PendingTutorials) CameraLogUploader.Discard(p.Csv);
            s_PendingTutorials.Clear();
        }

        // 노 젓기 확인 기록을 연다(지시는 아직). 카메라 모듈이 안 돌거나 경기 중이면 false — 화면은 지시 없이 넘어간다.
        public bool BeginRowingCheck()
        {
            if (!isActiveAndEnabled || m_Tracker == null || m_Log == null || m_Error != null) return false;
            if (m_Cue != null) return true;
            if (m_Stats.Active) return false;
            m_Cue = new RowingCueTracker((kind, rest) => m_Log?.CopyEvent(kind, rest));
            Core.RowStateChanged += CueRow;
            m_TutorialClock = new TutorialClock();
            m_Stats = new CameraRaceStats(m_TutorialClock.Now) { LinksRace = true };
            var id = Guid.NewGuid();
            m_CheckOpenedAt = DateTime.Now;
            m_Stats.Begin(id, DateTimeOffset.Now, Core.GetTracking, Core.GetRow);
            // 사본: 로그인했으면 서버로 보낼 파일. 아니어도 개발용 기록을 쓰는 중이면(에디터 · 개발 빌드) 로컬 지시 기록용 임시 파일을 연다.
            if (!CameraLogUploader.TryBegin(id, out m_RaceUser, out var csv))
            {
                m_RaceUser = null;
                csv = m_Log.Path != null ? System.IO.Path.Combine(Application.temporaryCachePath, "rowing-" + id.ToString("N") + ".csv") : null;
            }
            if (csv != null && !m_Log.BeginRace(csv, null)) m_RaceUser = null;
            m_Log.CopyEvent("TUTORIAL", "begin," + id.ToString("D") + "," + (m_RaceUser != null ? "upload" : "local"));
            return true;
        }

        // 지시 하나 시작: 자리마다 RREQ(앞 지시가 열려 있으면 cancel로 닫고)
        public void BeginRowingCue(bool backward, int windowMs = RowingCueTracker.DefaultWindowMs, int strokes = RowingCueTracker.DefaultStrokes)
        {
            if (m_Cue == null) return;
            m_Cue.Begin(backward ? RowState.Backward : RowState.Forward, Now(), Core.GetRow, windowMs, strokes);
            m_Log?.Flush();
        }

        // 화면이 지시를 끝냄: 남은 자리를 그 까닭(CameraLogFormat.CueTimeout · CueSkip · CueCancel)으로 닫는다
        public void EndRowingCue(string reason)
        {
            if (m_Cue == null || !m_Cue.Active) return;
            m_Cue.Tick(Now()); // 마지막 장면까지 센 횟수를 먼저 반영
            m_Cue.End(reason);
            m_Log?.Flush();
        }

        public bool RowingCheckOpen => m_Cue != null;
        // 보이는 자리가 모두 횟수를 채움(한 자리 이상): 화면을 먼저 넘겨도 된다
        public bool RowingCueSettled => m_Cue != null && m_Cue.Settled(slot => Core.GetTracking(slot) == TrackingState.Tracked);
        public int RowingCueCount(int slot) => m_Cue?.Count(slot) ?? 0;
        public bool RowingCueDone(int slot) => m_Cue != null && m_Cue.IsDone(slot);
        public bool RowingCueActive => m_Cue != null && m_Cue.Active;
        // 지시를 시작한 지 몇 초(화면 남은 시간을 이 시계에 맞춘다 — 화면과 로그 창이 같게). 카메라 장면이 없어도 창 끝(timeout)을 낸다.
        public float RowingCueSeconds
        {
            get
            {
                if (m_Cue == null) return 0;
                m_Cue.Tick(Now());
                return (float)(m_Cue.ElapsedMs(Now()) / 1000);
            }
        }

        // 잡아 둔 지시 기록을 보낸다. raceEventId: 이어진 경기 ID(경기를 안 했으면 null). 메인 스레드에서.
        public static void LinkTutorialLogs(Guid? raceEventId)
        {
            foreach (var p in s_PendingTutorials)
            {
                p.Stats.RaceEventId = raceEventId;
                var summary = p.Stats.End(p.Completed, p.Camera, null, p.Meta);
                var head = "#meta " + p.Stats.MetaJson(p.Camera, p.Meta) + "\n" + CameraMotionLog.Header + "\n";
                // 개발용(에디터 · 개발 빌드): 서버로 보내는 것과 같은 파일을 개발용 기록 옆에 남긴다 — Logs/camera/camera-tutorial-날짜-시각.csv
                // (#meta mapId "Tutorial" + 헤더 + 지시 기록 줄)와 같은 이름의 .json(#meta · 요약). 로그인하지 않아도.
                if (p.DevPath != null)
                    try
                    {
                        var local = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(p.DevPath)!, "camera-tutorial-" + p.OpenedAt.ToString("yyyyMMdd-HHmmss"));
                        if (p.Csv != null && File.Exists(p.Csv)) File.WriteAllText(local + ".csv", head + File.ReadAllText(p.Csv), new System.Text.UTF8Encoding(false));
                        if (summary != null) File.WriteAllText(local + ".json", head.Substring(0, head.IndexOf('\n') + 1) + summary + "\n");
                    }
                    catch (Exception e) { UnityEngine.Debug.LogWarning("CameraMotionSource: 로컬 지시 기록을 못 남겼어요 " + e.Message); }
                if (p.User != null) CameraLogUploader.Enqueue(p.User, p.Stats.EventId, summary, p.Csv, head);
                else CameraLogUploader.Discard(p.Csv);
            }
            s_PendingTutorials.Clear();
        }

        void CueRow(RowStateEvent e) => m_Cue?.Row(e.playerSlot, e.state, Now());

        // 노 젓기 확인을 닫는다: 열린 지시를 닫고 기록을 잡아 둔다(카메라를 닫기 전에 — 웹캠 이름 · 크기를 남기려고).
        // completed: 확인을 마쳤으면 true(요약 endReason completed, 열린 지시는 skip), 화면을 떠났으면 false(aborted, cancel).
        public void FinishRowingCheck(bool completed)
        {
            if (m_Cue == null) return;
            if (m_Cue.Active)
            {
                m_Cue.Tick(Now());
                m_Cue.End(completed ? CameraLogFormat.CueSkip : CameraLogFormat.CueCancel);
            }
            m_Cue = null;
            if (m_Core != null) m_Core.RowStateChanged -= CueRow;
            if (!m_Stats.Active) return;
            m_TutorialClock?.Freeze();
            m_TutorialClock = null;
            m_Log?.CopyEvent("TUTORIAL", "end," + (completed ? "completed" : "aborted"));
            s_PendingTutorials.Add(new PendingTutorial
            {
                User = m_RaceUser,
                OpenedAt = m_CheckOpenedAt,
                Csv = m_Log?.EndRace(),
                DevPath = m_Log?.Path,
                Stats = m_Stats,
                Completed = completed,
                Camera = new CameraInfo
                {
                    Name = RaceMeta.Clean(m_Cam != null ? m_Cam.deviceName : null, "unknown"),
                    Width = m_Cam != null && m_Cam.width > 16 ? m_Cam.width : requestWidth,
                    Height = m_Cam != null && m_Cam.height > 16 ? m_Cam.height : requestHeight,
                },
                Meta = new RaceMeta
                {
                    ClientVersion = RaceMeta.Clean(Application.version, "0"),
                    MapId = TutorialMapId, MapVersion = "local", RulesVersion = "local",
                },
            });
            m_RaceUser = null;
            m_Stats = new CameraRaceStats();
        }

        public void Mark(string label) => m_Log?.Event("MARK", label); // 개발용 시험 표시(로그에만 남음)

        // ---- IMotionPreviewSource: 인식에 쓰는 같은 웹캠 그림(원본, 거울 아님) ----
        public Texture PreviewTexture => m_Cam != null && m_Cam.isPlaying && m_Cam.width > 16 ? Frame : null;

        // 인식 · 미리보기에 쓰는 그림. 폰 카메라가 180° 돌아서 오거나(가로 방향에 따라) Android에서 위아래로 뒤집혀 오면 바로 세운 사본,
        // 아니면 웹캠 그대로(PC는 예전과 같음 — 미리보기 화면들은 위아래 뒤집힘을 보지 않아서 Android는 사본으로 맞춘다).
        RenderTexture m_Upright;
        Texture Frame => m_Upright != null ? m_Upright : m_Cam;
        bool FrameFlipY => m_Upright == null && m_Cam.videoVerticallyMirrored;

        void UpdateUpright()
        {
            var android = Application.platform == RuntimePlatform.Android;
            if (m_Cam.videoRotationAngle != 180 && !(android && m_Cam.videoVerticallyMirrored))
            {
                ReleaseUpright();
                return;
            }
            if (m_Upright == null || m_Upright.width != m_Cam.width || m_Upright.height != m_Cam.height)
            {
                ReleaseUpright();
                m_Upright = new RenderTexture(m_Cam.width, m_Cam.height, 0);
            }
            // 180° = 가로 · 세로 모두 뒤집기. 위아래 뒤집힘은 세로를 한 번 더 뒤집는다.
            var flipX = m_Cam.videoRotationAngle == 180;
            var flipY = flipX != m_Cam.videoVerticallyMirrored;
            Graphics.Blit(m_Cam, m_Upright, new Vector2(flipX ? -1f : 1f, flipY ? -1f : 1f), new Vector2(flipX ? 1f : 0f, flipY ? 1f : 0f));
        }

        void ReleaseUpright()
        {
            if (m_Upright == null) return;
            m_Upright.Release();
            Destroy(m_Upright);
            m_Upright = null;
        }
        public bool PreviewMirrored => false;

        // 자리 영역(거울 화면, 왼쪽 위 원점, 0~1): 가로는 화면 4등분 고정 자리(1P = 왼쪽 끝, 인식이 사람을 찾는 칸 몫과 같음),
        // 세로는 머리 · 든 손 ~ 엉덩이만(화면 위 2~77%, 다리는 뺌). 녹화 4명 영상에서 코 · 든 손목은 위 8% 아래, 엉덩이는 77% 위였다.
        // 화면에 보여 주는 범위일 뿐 인식은 화면 전체를 쓴다. 사람 관절 상자로 주면 움직일 때마다 팀 영상이 확대 · 축소돼서(2026-11-03) 고정한다.
        const float k_RegionTop = 0.02f, k_RegionBottom = 0.77f;
        public bool TryGetPlayerRegion(int playerSlot, out Rect region)
        {
            region = default;
            if (playerSlot < 1 || playerSlot > 4) return false;
            region = new Rect((playerSlot - 1) / 4f, k_RegionTop, 0.25f, k_RegionBottom - k_RegionTop);
            return true;
        }

        void OnEnable()
        {
            m_Error = null;
            try
            {
                if (poseDetector == null || poseLandmarker == null || anchorsCsv == null || rowingModel == null)
                    throw new InvalidOperationException("모델 · anchors.csv · rowing-model.json 참조가 비었어요");
                _ = Core;
                // 개발 중에는 숨겨진 관절 보기 창을 붙인다(F10으로 열기/닫기, 출시 빌드에는 안 붙음)
                if ((Application.isEditor || UnityEngine.Debug.isDebugBuild) && GetComponent<CameraDebugView>() == null) gameObject.AddComponent<CameraDebugView>();
                m_Log = CameraMotionLog.Open(); // 인식 기록: 개발용(Logs/camera, 에디터 · 개발 빌드) + 경기용(로그인했으면 늘)
                Core.RowStateChanged += LogRow;
                Core.TrackingChanged += LogTracking;
                Core.GestureDetected += LogGesture;
                Core.TeamEscapeDetected += LogTeamEscape;
                Core.TeamMotionDetected += LogTeamMotion;
                Core.RequestNear += LogNear;
                Core.RequestPairNear += LogPairNear;
                PerformanceGovernor.LevelChanged += LogPerf;
                m_GovAt = Time.realtimeSinceStartupAsDouble; m_GovCam = m_GovSkip = m_GovDone = 0; m_GovLat = 0;
                // 폰: 웃음 점수는 느리게 매긴다(k_SmileMsAndroid). 하이라이트는 폰에서도 담고, 저장은 HighlightSaver(Android MediaCodec).
                // 앞 판이 맡겨 둔 실행기 · 웃음 모델 · 웹캠이 있으면 이어 쓴다(CameraWarm, 카메라 켤 때 멈칫하지 않게). 단계별 시간은 m_Boot에 모아 첫 결과 때 남긴다.
                CameraWarm.Prepare();
                var boot = Stopwatch.StartNew();
                m_Tracker = new PoseTracker4(poseDetector, poseLandmarker, anchorsCsv, true, CameraWarm.TakeWorkers());
                m_Boot = $"실행기 {boot.Elapsed.TotalMilliseconds:0}ms({(m_Tracker.ReusedWorkers ? "이어 씀" : "새로 만듦")})";
                m_Tracker.Detected += LogDetect;
                m_Tracker.Owners.Enabled = ownerLock;
                m_Tracker.RoiKeep = roiKeep;
                m_Tracker.TopCut = topCut;
                m_Tracker.OwnerNote += LogOwner;
                m_Tracker.ProtectNote += LogProtect;
#if UNITY_EDITOR
                if (VerifyBatch)
                {
                    // 비교용: 예전 순서(칸마다 차례)로 도는 추적기. 본 추적기가 받는 일을 똑같이 받고(아래 m_Verify 줄들), 로그 이벤트는 연결하지 않는다
                    m_Verify = new PoseTracker4(poseDetector, poseLandmarker, anchorsCsv) { Batched = false, RoiKeep = roiKeep, TopCut = topCut };
                    m_Verify.Owners.Enabled = ownerLock;
                    m_VerifyFrames = m_VerifyBad = 0;
                    UnityEngine.Debug.Log("[verifyBatch] 켜짐: 일괄 실행 결과를 칸마다 차례로 도는 추적기와 매 장면 비교해요");
                }
#endif
                boot.Restart();
                m_Smile = CameraWarm.TakeSmile();
                var smileReused = m_Smile != null;
                m_Smile ??= SmileScorer.TryCreate();
                m_Boot += $" · 웃음 {boot.Elapsed.TotalMilliseconds:0}ms({(smileReused ? "이어 씀" : "새로 만듦")})";
                // 웃음 모델이 있을 때만 담는다(웃음 점수로 순간을 고름).
                if (m_Smile != null) m_Highlight = new HighlightRecorder { Log = s => m_Log?.Event("HL", s) };
                m_Level = k_UseSavedLevel;
                boot.Restart();
                OpenCameraWhenAllowed();
                m_Boot += $" · 웹캠 {boot.Elapsed.TotalMilliseconds:0}ms({(m_CamReused ? "이어 씀" : "새로 엶")}) · 전원 {PerformanceGovernor.PowerName} · 성능 {PerformanceGovernor.Level}단계";
                m_BootAt = Time.realtimeSinceStartupAsDouble;
                m_BootFirst = true;
            }
            catch (Exception e)
            {
                m_Error = e.Message;
                UnityEngine.Debug.LogError("CameraMotionSource: " + e.Message);
            }
        }

        // Android: 카메라 권한이 있어야 장치 목록이 보인다. 권한 창은 비동기라 허용된 뒤에 연다.
        void OpenCameraWhenAllowed()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            const string camera = UnityEngine.Android.Permission.Camera;
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(camera))
            {
                m_Error = "카메라 권한을 기다리는 중이에요";
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ =>
                {
                    if (!this || !isActiveAndEnabled || m_Tracker == null || m_Cam != null) return;
                    m_Error = null;
                    try { OpenCamera(); }
                    catch (Exception e) { m_Error = e.Message; UnityEngine.Debug.LogError("CameraMotionSource: " + e.Message); }
                };
                callbacks.PermissionDenied += _ => m_Error = "카메라 권한이 필요해요. 휴대폰 설정 > 앱 > noddsay에서 카메라를 허용해 주세요";
                UnityEngine.Android.Permission.RequestUserPermission(camera, callbacks);
                return;
            }
#endif
            OpenCamera();
        }

        // 쓸 웹캠: 설정 화면(CameraDevicePreference)에서 고른 장치 → Inspector의 webcamName → 첫 번째 장치
        void OpenCamera()
        {
            var devices = WebCamTexture.devices;
            if (devices.Length == 0) throw new InvalidOperationException("웹캠을 찾지 못했어요");
            var name = CameraDevicePreference.Resolve(devices, webcamName); // 설정 화면에서 고른 장치 → Inspector webcamName → 첫 번째
            m_Foldable = CameraDevicePreference.Foldable;
            m_Unfolded = CameraDevicePreference.Unfolded;
            var saved = m_Level == k_UseSavedLevel;
            if (saved) m_Level = CameraDevicePreference.SavedLevel(name, k_Fallback.Length); // 전에 느려서 내린 단계(CameraResolutionMemory)
            var size = m_Level == 0 ? new Vector2Int(requestWidth, requestHeight) : k_Fallback[m_Level - 1];
            if (Application.platform == RuntimePlatform.Android)
                UnityEngine.Debug.Log($"[camera] open {name} foldable={m_Foldable} unfolded={m_Unfolded} screen={Screen.width}x{Screen.height} devices=" +
                    string.Join(", ", Array.ConvertAll(devices, d => $"{d.name}({(d.isFrontFacing ? "front" : "back")})")));
            // 앞 판이 켜 둔 같은 웹캠 · 같은 해상도면 그대로 받는다(WebCamTexture.Play가 게임을 멈추는 다시 열기 없이)
            var parked = CameraWarm.TakeCamera(name, m_Level, out var checkedSpeed);
            m_CamReused = parked != null;
            if (m_CamReused) m_Cam = parked;
            else
            {
                if (saved && m_Level > 0)
                    UnityEngine.Debug.Log($"CameraMotionSource: {name}은 전에 기본 해상도가 느려서 바로 {size.x}×{size.y}로 열어요(다시 열며 멈추지 않게)");
                m_Cam = new WebCamTexture(name, size.x, size.y, requestFps);
                m_Cam.Play();
            }
            m_OpenedAt = Time.unscaledTime;
            m_CamFrames = m_GameFrames = 0;
            m_LongestFrame = 0;
            m_SpeedChecked = m_CamReused && checkedSpeed; // 이어 받은 웹캠은 앞 판에서 속도를 쟀다
        }

        // 첫 장면부터 3초 동안 들어온 장면 수로 웹캠 속도를 보고, 느리면 한 단계 낮은 해상도로 다시 연다.
        void CheckCameraSpeed()
        {
            if (m_SpeedChecked) return;
            var elapsed = Time.unscaledTime - m_OpenedAt;
            if (elapsed < k_FpsCheckSeconds) return;
            var fps = m_CamFrames / elapsed;
            if (fps < k_MinCameraFps && (m_LongestFrame > k_MaxStallSeconds || m_CamFrames > m_GameFrames * k_MaxCamShare))
            {
                m_OpenedAt = Time.unscaledTime; // 게임 때문에 웹캠 장면을 다 못 셌을 수 있다: 처음부터 다시 잰다
                m_CamFrames = m_GameFrames = 0;
                m_LongestFrame = 0;
                return;
            }
            m_SpeedChecked = true;
            if (fps >= k_MinCameraFps)
            {
                if (m_Level == 0) CameraDevicePreference.SaveLevel(m_Cam.deviceName, 0); // 기본 해상도가 충분히 빠름: 기억한 단계를 지움
                return;
            }
            if (m_Level >= k_Fallback.Length) return;
            UnityEngine.Debug.Log($"CameraMotionSource: {m_Cam.deviceName} {m_Cam.width}×{m_Cam.height} {fps:0} fps라 {k_Fallback[m_Level].x}×{k_Fallback[m_Level].y}로 다시 열어요(다음부터는 바로 이 해상도로)");
            m_Level++;
            CameraDevicePreference.SaveLevel(m_Cam.deviceName, m_Level);
            CloseCamera();
            OpenCamera();
        }

        void CloseCamera()
        {
            ReleaseUpright();
            m_Tracker?.Abandon(); // 한 장면 늦게 받던 장면은 버린다(다시 열면 새 장면부터)
            if (m_Cam == null) return;
            m_Cam.Stop();
            Destroy(m_Cam);
            m_Cam = null;
        }

        // Android 성능 측정(docs/design/android-mobile-port.md 2단계): 2초마다 logcat에 한 줄(adb logcat -s Unity | grep "[perf]").
        float m_PerfAt;
        int m_PerfGame, m_PerfCam, m_PerfDetect;
        double m_PerfMs, m_PerfMaxMs;

        void PerfTick()
        {
            if (Application.platform != RuntimePlatform.Android) return;
            m_PerfGame++;
            var now = Time.unscaledTime;
            if (m_PerfAt == 0) m_PerfAt = now;
            var span = now - m_PerfAt;
            if (span < 2f) return;
            var tracked = 0;
            foreach (var s in m_Tracker.Seats) if (s.present) tracked++;
            UnityEngine.Debug.Log($"[perf] backend={MotionBackend.Current} gpu={SystemInfo.graphicsDeviceName} api={SystemInfo.graphicsDeviceType} " +
                $"game={m_PerfGame / span:0.0}fps cam={m_PerfCam / span:0.0}fps {m_Cam.width}x{m_Cam.height} rot={m_Cam.videoRotationAngle} vflip={m_Cam.videoVerticallyMirrored} " +
                $"pose={(m_PerfCam > 0 ? m_PerfMs / m_PerfCam : 0):0}ms max={m_PerfMaxMs:0}ms detect={(m_Tracker.DetectorCalls - m_PerfDetect) / span:0.0}/s tracked={tracked} smile={SmileMs:0.0}ms " +
                $"queue={QualitySettings.maxQueuedFrames} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} " +
                // 인식 단계별(장면당 ms): 사람 찾기 · 관절 결과 기다림 · 옷 색 읽기, 그리고 장면당 관절 실행 수(추가 관절 = 4 넘는 만큼)
                $"batched={m_Tracker.Batched} async={asyncPose} skip={m_AsyncSkipped} retry={m_Tracker.FetchRetries} det={PerFrame(m_Tracker.MsDetect - m_PerfDet):0.0}ms lmWait={PerFrame(m_Tracker.MsLandmarkWait - m_PerfLmWait):0.0}ms " +
                $"color={PerFrame(m_Tracker.MsColor - m_PerfColor):0.0}ms lm={PerFrame(m_Tracker.NLandmark - m_PerfNLm):0.0}");
            m_PerfAt = now;
            m_PerfGame = m_PerfCam = 0;
            m_AsyncSkipped = 0;
            m_PerfMs = m_PerfMaxMs = 0;
            m_PerfDetect = m_Tracker.DetectorCalls;
            m_PerfDet = m_Tracker.MsDetect;
            m_PerfLmWait = m_Tracker.MsLandmarkWait;
            m_PerfColor = m_Tracker.MsColor;
            m_PerfNLm = m_Tracker.NLandmark;
        }
#if UNITY_EDITOR
        // ---- 일괄 실행 검증(에디터 전용, docs/design/android-pose-batch.md): 메뉴로 켜고 Play → 매 장면 차례 모드 추적기와 결과를 비교 ----
        const string k_VerifyKey = "Noddsay.VerifyPoseBatch";
        static bool VerifyBatch => UnityEditor.SessionState.GetBool(k_VerifyKey, false);
        [UnityEditor.MenuItem("noddsay/Motion/Verify Pose Batch (next Play)")]
        static void ToggleVerifyBatch()
        {
            UnityEditor.SessionState.SetBool(k_VerifyKey, !VerifyBatch);
            UnityEngine.Debug.Log("[verifyBatch] 다음 Play부터 " + (VerifyBatch ? "켬" : "끔"));
        }
        [UnityEditor.MenuItem("noddsay/Motion/Verify Pose Batch (next Play)", true)]
        static bool ToggleVerifyBatchCheck() { UnityEditor.Menu.SetChecked("noddsay/Motion/Verify Pose Batch (next Play)", VerifyBatch); return true; }

        PoseTracker4 m_Verify;
        int m_VerifyFrames, m_VerifyBad;
        float m_VerifyLogAt;

        // 비교용을 본 추적기와 같은 장면 · 시각으로 돌린다(본 추적기가 장면을 받은 직후 — 비동기면 Begin 직후, 비교는 결과를 마친 뒤 VerifyCompare)
        void VerifyRun(double t)
        {
            // 본 추적기가 이번 장면에 받은 요청 상태를 그대로 넘긴다
            Array.Copy(m_Tracker.Owners.AllowCandidate, m_Verify.Owners.AllowCandidate, 4);
            Array.Copy(m_Tracker.Owners.HasRequest, m_Verify.Owners.HasRequest, 4);
            Array.Copy(m_Tracker.ArmsUp, m_Verify.ArmsUp, 4);
            Array.Copy(m_Tracker.Wide, m_Verify.Wide, 4);
            Array.Copy(m_Tracker.Owners.Leaning, m_Verify.Owners.Leaning, 4);
            m_Verify.Process(Frame, t, FrameFlipY);
        }

        void VerifyCompare()
        {
            m_VerifyFrames++;
            string diff = null;
            for (var i = 0; i < 4 && diff == null; i++)
            {
                SeatPose a = m_Tracker.Seats[i], b = m_Verify.Seats[i];
                if (a.present != b.present) diff = $"칸 {i} present {a.present}/{b.present}";
                else if (m_Tracker.LostReason[i] != m_Verify.LostReason[i]) diff = $"칸 {i} LostReason {m_Tracker.LostReason[i]}/{m_Verify.LostReason[i]}";
                else if (m_Tracker.Owners.StateOf(i) != m_Verify.Owners.StateOf(i)) diff = $"칸 {i} 주인 {m_Tracker.Owners.StateOf(i)}/{m_Verify.Owners.StateOf(i)}";
                else if (a.present)
                    for (var k = 0; k < 33 && diff == null; k++)
                    {
                        PoseLandmark p = a.landmarks[k], q = b.landmarks[k];
                        if (p.x != q.x || p.y != q.y || p.visibility != q.visibility || !a.world[k].Equals(b.world[k])) diff = $"칸 {i} 관절 {k} ({p.x},{p.y}) / ({q.x},{q.y})";
                    }
            }
            if (diff != null && m_VerifyBad++ == 0) UnityEngine.Debug.LogWarning($"[verifyBatch] 첫 불일치 장면 {m_VerifyFrames}: {diff}");
            if (Time.unscaledTime - m_VerifyLogAt >= 2f)
            {
                m_VerifyLogAt = Time.unscaledTime;
                UnityEngine.Debug.Log($"[verifyBatch] 장면 {m_VerifyFrames} · 불일치 {m_VerifyBad}");
            }
        }
#endif
        double m_PerfDet, m_PerfLmWait, m_PerfColor;
        int m_PerfNLm;
        double PerFrame(double total) => m_PerfCam > 0 ? total / m_PerfCam : 0;

        void Update()
        {
            if (m_Tracker == null || m_Cam == null) return;
            // 폴더블을 접거나 펴면 플레이어 쪽 카메라가 바뀐다(펼침 = 안쪽 화면 카메라, 텐트 = 커버 화면 카메라)
            if (m_Foldable && CameraDevicePreference.Unfolded != m_Unfolded)
            {
                UnityEngine.Debug.Log($"CameraMotionSource: 폴더블 {(m_Unfolded ? "펼침 → 접힘" : "접힘 → 펼침")}, 카메라를 다시 열어요");
                CloseCamera();
                m_Level = k_UseSavedLevel;
                OpenCamera();
                return;
            }
            PerfTick();
            m_Stats.GameFrame();
            PollItems();
            if (m_CamFrames > 0)
            {
                m_GameFrames++;
                m_LongestFrame = Mathf.Max(m_LongestFrame, Time.unscaledDeltaTime);
            }
            // 한 장면 늦게 받기: 맡겨 둔 장면의 관절이 왔으면 판정까지 마친다(새 카메라 장면이 없는 화면에서도 확인)
            if (m_Tracker.Pending)
            {
                var swc = Stopwatch.StartNew();
                var done = m_Tracker.TryComplete(Now());
                m_PendMainMs += swc.Elapsed.TotalMilliseconds;
                if (done) AfterTrack(m_PendT, Now() - m_PendT, m_PendMainMs);
            }
            GovernorTick();
            if (!m_Cam.isPlaying || !m_Cam.didUpdateThisFrame || m_Cam.width < 100) return;
            if (m_CamFrames++ == 0) { m_OpenedAt = Time.unscaledTime; m_GameFrames = 0; m_LongestFrame = 0; } // 첫 장면부터 잰다(웹캠이 켜지는 시간은 빼고)
            CheckCameraSpeed();
            if (m_Cam == null || !m_Cam.didUpdateThisFrame) return; // 방금 다시 열었으면 다음 장면부터
            m_GovCam++;
            var t = Now(); // 이 장면을 받은 시각
            m_LastCamT = t;
            if (m_Tracker.Pending) { m_AsyncSkipped++; m_GovSkip++; return; } // 앞 장면 관절을 기다리는 중: 이 장면은 건너뜀(동기일 때 막혀서 못 받던 장면과 같다)
            var sw = Stopwatch.StartNew();
            UpdateUpright();
            UpdateWideTiles(t);
            if (asyncPose && m_Tracker.Batched)
            {
                m_Tracker.Begin(Frame, t, FrameFlipY);
#if UNITY_EDITOR
                if (m_Verify != null) VerifyRun(t); // 비교용은 같은 장면으로 지금 돌려 두고, 비교는 본 추적기가 마친 뒤
#endif
                m_PendT = t;
                m_PendMainMs = sw.Elapsed.TotalMilliseconds;
                return;
            }
            m_Tracker.Process(Frame, t, FrameFlipY);
            sw.Stop();
#if UNITY_EDITOR
            if (m_Verify != null) VerifyRun(t);
#endif
            AfterTrack(t, sw.Elapsed.TotalMilliseconds, sw.Elapsed.TotalMilliseconds);
        }

        double m_PendT, m_PendMainMs, m_LastCamT;
        int m_AsyncSkipped;

        // 자동 성능 조절(PerformanceGovernor · PerfLevelCore): 1초마다 웹캠이 준 장면 · 관절까지 끝난 장면 · 건너뛴 장면 · 평균 지연을 넘긴다.
        // 느리면 화면 fps 상한 · 웃음 점수 간격 · 후처리 · 그림자를 한 단계씩 줄이고, 바뀔 때마다 경기 기록에 PERF 줄을 남긴다.
        int m_GovCam, m_GovSkip, m_GovDone;
        double m_GovLat, m_GovAt;

        void GovernorTick()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            var span = now - m_GovAt;
            if (span < 1) return;
            PerformanceGovernor.Report(now, m_GovCam, m_GovDone, m_GovSkip, m_GovDone > 0 ? m_GovLat / m_GovDone : double.NaN, span);
            m_GovAt = now;
            m_GovCam = m_GovSkip = m_GovDone = 0;
            m_GovLat = 0;
        }

        void LogPerf(int before, int after, string reason) =>
            m_Log?.Event("PERF", after + "," + before + "," + PerformanceGovernor.PowerName + "," + reason.Replace(',', ' '));

        // 추적기가 한 장면을 마친 뒤: 판정 · 로그 · 통계. t = 그 장면을 받은 시각, latencyMs = 받은 뒤 관절이 나올 때까지,
        // mainMs = 그중 게임(메인 스레드)이 실제로 막힌 시간(동기면 둘이 같다)
        void AfterTrack(double t, double latencyMs, double mainMs)
        {
            if (m_BootFirst)
            {
                m_BootFirst = false;
                UnityEngine.Debug.Log($"[camera] 켜기 {m_Boot} · 첫 결과까지 {(Time.realtimeSinceStartupAsDouble - m_BootAt) * 1000:0}ms(첫 인식 {latencyMs:0}ms)");
            }
#if UNITY_EDITOR
            if (m_Verify != null) VerifyCompare();
#endif
            m_PerfCam++;
            m_GovDone++;
            m_GovLat += latencyMs;
            m_PerfMs += mainMs;
            m_PerfMaxMs = Math.Max(m_PerfMaxMs, mainMs);
            var ar = m_Cam.height / (double)m_Cam.width;
            if (m_Log != null && m_Log.Writing) m_Log.Input(m_Tracker.Seats, ar, Now() - t); // 판정 전 장면(관절) — 재생 벤치용, 판정 결과(F)는 아래
            if (m_Shadows.Count > 0) // 그림자 먼저: 실제 판정에 대한 게임 반응(다음 요청 등)이 그림자의 이번 장면에 섞이지 않게
            {
                var nowMs = Now();
                foreach (var s in m_Shadows) s.Process(t, nowMs, m_Tracker.Seats, ar);
            }
            Core.Process(t, m_Tracker.Seats, ar, (float)latencyMs);
            if (m_Smile != null && t >= m_NextSmile)
            {
                m_NextSmile = t + (Application.platform == RuntimePlatform.Android ? k_SmileMsAndroid : k_SmileMs) * PerformanceGovernor.SmileScale; // 느리면 드물게(자동 성능 조절)
                m_Smile.ScoreNext(Frame, m_Tracker.Seats, FrameFlipY, Core.Gate.Verdict);
            }
            if (m_Highlight != null && m_Highlight.Recording)
            {
                for (var slot = 1; slot <= 4; slot++) m_SlotSmile[slot - 1] = Smile(slot);
                m_Highlight.AddFrame(Frame, FrameFlipY, m_LastCamT, m_SlotSmile); // 담는 그림은 지금 카메라 그림(비동기면 판정한 장면보다 한두 장면 뒤)
            }
            if (m_Stats.Active)
            {
                for (var slot = 1; slot <= 4; slot++) m_StatSmile[slot - 1] = Smile(slot);
                m_Stats.Frame(m_GetTracking ??= Core.GetTracking, m_Smile != null ? m_StatSmile : null, latencyMs); // 요약 inferMs = 장면을 받은 뒤 관절이 나올 때까지(예전과 같은 뜻)
            }
            m_Cue?.Tick(Now()); // 노 젓기 확인: 이어 젓는 횟수 · 창 끝
            if (m_Log != null && m_Log.Writing)
            {
                // 추적기가 사람을 놓친 순간과 까닭(presence · share · detect · same · forget), 그때 어깨 가운데 x(원본 영상 비율)
                for (var tile = 0; tile < 4; tile++)
                {
                    var now = m_Tracker.Seats[tile].present;
                    if (m_WasPresent[tile] && !now) m_Log.Event("LOST", MotionBrain.SlotOfTile(tile) + "," + (m_Tracker.LostReason[tile] ?? "?") + "," + m_Tracker.CenterX[tile].ToString("0.000"));
                    m_WasPresent[tile] = now;
                }
                m_Log.Frame(Core, m_Tracker.Seats, m_Cam.height / (double)m_Cam.width, m_Smile?.Happy);
                if (Time.unscaledTime > m_LogFlushAt) { m_Log.Flush(); m_LogFlushAt = Time.unscaledTime + 2f; }
            }
            Redetect(t);
        }

        void Redetect(double t)
        {
            for (var tile = 0; tile < 4; tile++)
            {
                // 뒷사람으로 걸러지면 1초마다 놓고 다시 찾는다. 자리 주인을 지키는 칸은 하지 않는다(주인 검사가 다른 사람을 처음부터 받지 않음)
                if (m_Tracker.Owners.Guarding(tile)) continue;
                var v = Core.Gate.Verdict[tile];
                if ((v != SeatVerdict.Background && v != SeatVerdict.NotStanding) || t - m_Redetect[tile] < k_RedetectMs) continue;
                m_Redetect[tile] = t;
                m_Tracker.Forget(tile);
#if UNITY_EDITOR
                m_Verify?.Forget(tile); // 비교용은 스스로 판단하지 않고 본 추적기를 따른다
#endif
                Core.Gate.Redetected(tile); // 다른 사람을 잡으면 거르기 기록을 처음부터(같은 사람이면 이어 씀)
            }
        }

        void LogRow(RowStateEvent e)
        {
            m_Log?.Event("ROW", e.playerSlot + "," + e.state);
            m_Stats.Row(e.playerSlot, e.state);
        }

        // 사람 찾기(새로 찾거나 뒷사람으로 걸러 다시 찾을 때)마다: 자리, 서로 다른 후보 수, 칸 몫 안 후보 수, 고른 사람 크기 · 점수, 예전 방식(점수 1등) 크기 · 점수, 다르게 골랐나.
        // 크기 = 원본 영상 높이 비율(가까울수록 큼). 뒷사람 때문에 인식이 끊기는지 로그로 보려고(S15P31A206-266).
        void LogDetect(int tile, DetectionPicker.Result r)
        {
            if (m_Log == null || !m_Log.Writing) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            m_Log.Event("DET", MotionBrain.SlotOfTile(tile) + "," + r.People + "," + r.InShare + "," + r.Size.ToString("0.000", inv) + "," + r.Score.ToString("0.00", inv)
                + "," + r.TopSize.ToString("0.000", inv) + "," + r.TopScore.ToString("0.00", inv) + "," + (r.Switched ? 1 : 0));
        }

        void LogTracking(TrackingEvent e)
        {
            m_Log?.Event("TRK", e.playerSlot + "," + e.state);
            m_Stats.Tracking(e.playerSlot, e.state);
        }

        // 자리마다 열린 요청(자동 교대는 요청이 없을 때만)과 열린 O 요청(교대 대기에서 새 사람의 관절을 판정에 넘겨 O 등록이 되게). 팀 요청(playerSlot 0)은 그 팀 두 자리
        readonly Dictionary<int, MotionRequest> m_OpenReq = new();
        // 피하기 칸(PoseTracker4.Wide · SeatOwner.Leaning): 피하기 요청이 열린 동안 + 끝난 뒤 k_WideHoldMs(기운 몸을 세우는 동안 머리가 다시 잘리지 않게)
        const double k_WideHoldMs = 1500;
        readonly double[] m_WideUntil = { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
        readonly bool[] m_WideOpen = new bool[4];

        void UpdateWideTiles(double now)
        {
            for (var tile = 0; tile < 4; tile++)
            {
                if (m_WideOpen[tile]) m_WideUntil[tile] = now + k_WideHoldMs;
                m_Tracker.Wide[tile] = m_Tracker.Owners.Leaning[tile] = now < m_WideUntil[tile];
            }
        }

        static bool IsDodge(MotionCode[] codes) => Array.IndexOf(codes, MotionCode.DodgeLeft) >= 0 || Array.IndexOf(codes, MotionCode.DodgeRight) >= 0;
        void UpdateCandidateSeats()
        {
            if (m_Tracker == null) return;
            var allow = m_Tracker.Owners.AllowCandidate;
            var has = m_Tracker.Owners.HasRequest;
            var up = m_Tracker.ArmsUp;
            Array.Clear(allow, 0, allow.Length);
            Array.Clear(has, 0, has.Length);
            Array.Clear(up, 0, up.Length);
            var now = Now();
            for (var tile = 0; tile < 4; tile++) { if (m_WideOpen[tile]) m_WideUntil[tile] = now + k_WideHoldMs; m_WideOpen[tile] = false; }
            foreach (var r in m_OpenReq.Values)
                for (var slot = 1; slot <= 4; slot++)
                    if (r.playerSlot == slot || (r.playerSlot == 0 && MotionBrain.TeamOfSlot(slot) == (int)r.team))
                    {
                        var tile = MotionBrain.TileOfSlot(slot);
                        has[tile] = true;
                        if (Array.IndexOf(r.motionCodes, MotionCode.CircleO) >= 0) allow[tile] = true;
                        if (PoseTracker4.WantsArmsUp(r.motionCodes)) up[tile] = true; // O 요청: 몸통 밴드 밖 지우기
                        if (IsDodge(r.motionCodes)) m_WideOpen[tile] = true; // 피하기 요청: 칸 그림 넓히기
                    }
        }

        void LogGesture(GestureEvent e)
        {
            m_Log?.Event("GES", e.requestId + "," + e.playerSlot + "," + e.motionCode);
            if (m_OpenReq.Remove(e.requestId)) UpdateCandidateSeats();
            m_Stats.Gesture(e.requestId);
            if (m_Shadows.Count > 0) m_LiveHit.Add(e.requestId);
            // O를 성공한 사람을 그 자리 주인으로(출발 전 연결 확인 · 교대한 사람의 O). 경기 중 퀴즈 O는 같은 사람이면 기록만 새로 고친다.
            if (e.motionCode == MotionCode.CircleO && e.playerSlot >= 1 && e.playerSlot <= 4 && m_Tracker != null)
            {
                var tile = MotionBrain.TileOfSlot(e.playerSlot);
                var at = Now();
                var note = m_Tracker.Owners.Register(tile, at, "O");
#if UNITY_EDITOR
                m_Verify?.Owners.Register(tile, at, "O"); // 같은 시각으로
#endif
                if (note != null) LogOwner(tile, note);
            }
        }

        // 자리 주인 판단(S15P31A206-268): 자리, 종류(REG · REFRESH · ADOPT · HOLD · SAME · REJECT · FOUND · OPEN · BACK), 까닭, 어깨 가운데 x · 엉덩이 y, 거리 척도 ÷ 주인 기준, 주인 옷 색 겹침
        void LogOwner(int tile, string note) => m_Log?.Event("OWN", MotionBrain.SlotOfTile(tile) + "," + note);

        void LogTeamEscape(Team team) => m_Log?.Event("TEAMX", ((int)team + 1).ToString()); // 요청 없는 팀 탈출 X(팀 1 · 2)
        void LogTeamMotion(Team team, MotionCode code) => m_Log?.Event("TEAM", ((int)team + 1) + "," + code); // 요청 없는 팀 독수리(팀 1 · 2, 동작)
        void LogNear(int requestId, int slot, CameraMotionCore.SeatNear near) // 요청 근접 점수(S15P31A206-258): 로그 NEAR 줄 + 경기 요약 "near"
        {
            m_Log?.Event("NEAR", CameraLogFormat.Near(requestId, slot, near));
            m_Stats.Near(requestId, slot, near);
        }

        // 두 사람 동작 요청 근접 점수: 요청 번호, 동작, 팀 비율 최댓값, 자리마다 자기 몫 비율(CameraLogFormat.PairNear)
        void LogPairNear(int requestId, CameraMotionCore.PairNear near) => m_Log?.Event("PNEAR", CameraLogFormat.PairNear(requestId, near));

        // 숙이기 보호 시작 · 끝(PoseTracker4.ProtectNote): 자리, start,까닭 | 끝난 방식,보호한 ms,해제 검사 수,못 푼 까닭=수|…
        void LogProtect(int tile, string note) => m_Log?.Event("PROT", MotionBrain.SlotOfTile(tile) + "," + note);

        // 이 카메라를 쓰는 경기 무대(아이템 보관함을 읽으려고). 없으면(튜토리얼 · 시험 씬) ITEM 줄 없음
        Noddsay.Gameplay.RaceStageRoot FindItemStage()
        {
            foreach (var stage in FindObjectsByType<Noddsay.Gameplay.RaceStageRoot>())
                if (stage.CameraSource == this) return stage;
            return null;
        }

        void PollItems()
        {
            if (m_ItemStage == null || m_Log == null || !m_Log.Writing) return;
            m_LogItem ??= line => m_Log?.Event(CameraItemWatch.Kind, line);
            for (var team = 0; team < 2; team++)
            {
                var inventory = m_ItemStage.Inventory(team);
                if (inventory == null) continue;
                m_ItemNames.Clear();
                for (var k = 0; k < inventory.Count; k++) m_ItemNames.Add(ItemName(inventory.ItemAt(k)));
                m_Items.Observe(team, m_ItemNames, inventory.IsRouletteRolling, m_LogItem);
            }
        }

        static string ItemName(Noddsay.Gameplay.RaceItemType item) => item switch
        {
            Noddsay.Gameplay.RaceItemType.Wings => "Wings",
            Noddsay.Gameplay.RaceItemType.Siren => "Siren",
            Noddsay.Gameplay.RaceItemType.LightningArrow => "LightningArrow",
            _ => "None",
        };

        void OnDisable()
        {
            FinishRowingCheck(false); // 확인 중에 꺼짐(화면 나감 · 입력 바꿈): 열린 지시는 cancel, 기록은 aborted로 잡아 둔다
            // 캡처 · 인식 자원을 정리하고, 모든 자리를 놓친 것으로 알린다(유지 입력 해제)
            if (m_Core != null)
            {
                m_Core.SetRound(RoundState.End);
                m_Core.LoseAll(Now());
            }
            // 웹캠 · 관절 실행기 · 웃음 모델은 끄지 않고 다음 판에 맡긴다(CameraWarm: 다음 판 시작 때 다시 열고 만드느라 멈칫하지 않게).
            // 맡겨 둔 장면은 버리고(DetachWorkers가 Abandon), 아무도 안 찾아가면 CameraWarm이 웹캠을 끈다.
            ReleaseUpright();
            var parkCam = m_Cam;
            m_Cam = null;
            var parkWorkers = m_Tracker?.DetachWorkers();
            if (m_Stats.Active) // 경기 중에 꺼짐: 이 경기 기록은 버린다
            {
                m_Stats.Cancel();
                m_Shadows.Clear();
                m_RaceUser = null;
                CameraLogUploader.Discard(m_Log?.EndRace());
            }
            m_ReqAt.Clear();
            m_ItemStage = null;
            if (m_Core != null)
            {
                m_Core.RowStateChanged -= LogRow;
                m_Core.TrackingChanged -= LogTracking;
                m_Core.GestureDetected -= LogGesture;
                m_Core.TeamEscapeDetected -= LogTeamEscape;
                m_Core.TeamMotionDetected -= LogTeamMotion;
                m_Core.RequestNear -= LogNear;
                m_Core.RequestPairNear -= LogPairNear;
                PerformanceGovernor.LevelChanged -= LogPerf;
            }
            m_Log?.Dispose();
            m_Log = null;
            m_Tracker?.Dispose();
#if UNITY_EDITOR
            m_Verify?.Dispose();
            m_Verify = null;
#endif
            CameraWarm.Park(parkWorkers, m_Smile, parkCam, m_Level, m_SpeedChecked);
            m_Smile = null;
            m_Highlight?.Dispose(); // 경기 중에 꺼지면 담던 것은 버린다(이미 고른 LastHighlights는 남음)
            m_Highlight = null;
            m_Tracker = null;
        }
    }
}
