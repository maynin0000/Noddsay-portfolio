using System;
using System.Collections;
using System.IO;
using System.Linq;
using Noddsay.Core;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Nodleihi.Characters;
using Noddsay.Nodleihi.UI;
using Noddsay.UI.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Noddsay.Nodleihi
{
    /// <summary>Stage loading, tutorial, camera check, race HUD and result: presentation over the stage's real state.</summary>
    public sealed partial class NodleihiFlow
    {
        private VisionInputRouter subscribedRouter;
        private RaceSession subscribedRace;
        private CrocodileEncounter subscribedCrocodile;
        private RaceItemEffects subscribedItems;
        private string stageLoadError;
        private readonly float[] calloutUntil = new float[2], lastAwardShown = { -100f, -100f };
        private readonly string[] transientCallout = new string[MatchSession.TeamCount], crocodileHeldText = new string[MatchSession.TeamCount];
        private float nextStatusAt;
        private static readonly string[] ItemNames = { "날개", "세이렌", "번개 화살" };

        // ---------------------------------------------------------------- stage lifetime
        private void EnsureStageLoading()
        {
            if (!river || SelectedStage == null) { stageLoadError = "맵 설정이 없어요."; RefreshStageState(); return; }
            if (river.IsLoaded && river.Stage != SelectedStage) ReleaseStage();
            if (river.IsLoaded && stageReady) return;
            if (river.IsLoading && stageLoad != null) return; // our own load is in progress
            river.Stage = SelectedStage;
            stageReady = false; stageLoadError = null;
            if (stageLoad != null) StopCoroutine(stageLoad);
            stageLoad = StartCoroutine(LoadStage());
        }
        private IEnumerator LoadStage()
        {
            yield return river.LoadRoutine();
            stageLoad = null;
            // The stage belongs to camera preparation and the following race/result pages.
            // Leaving preparation cancels this coroutine in ReleaseStage().
            if (!this) yield break;
            if (!river.IsLoaded || river.Root == null)
            {
                stageLoadError = river.Error ?? "맵을 불러오지 못했어요.";
                Notify("맵 로드 실패 · " + stageLoadError);
                RefreshStageState();
                yield break;
            }
            var root = river.Root;
            root.SetDebugOverlay(false);
            ApplyInputMode();
            bool seated = true;
            for (int team = 0; team < 2; team++) seated &= NodleihiRaftCharacters.Apply(root.Boat(team), characters, Session.picks, team);
            if (!seated) Notify("일부 캐릭터를 뗏목에 태우지 못했어요. 선택을 확인해 주세요.");
            SubscribeStage();
            stageReady = true;
            if (Current == NodleihiPage.Camera) { BeginCameraIntro(); RequestReadyPoses(); }
            RefreshStageState(); RefreshCameraFeeds(); UpdateInputMode();
        }
        private void SubscribeStage()
        {
            UnsubscribeStage();
            subscribedRouter = Router; subscribedRace = Race;
            if (subscribedRouter != null)
            {
                subscribedRouter.GestureReceived += OnGesture; subscribedRouter.RequestExpired += OnRequestExpired;
            }
            if (subscribedRace != null) { subscribedRace.Finished += OnRaceFinished; subscribedRace.Notice += OnRaceNotice; }
            subscribedCrocodile = Stage ? Stage.Crocodile : null;
            if (subscribedCrocodile != null) { subscribedCrocodile.TeamChanged += OnCrocodileTeamChanged; subscribedCrocodile.Notice += OnCrocodileNotice; }
            subscribedItems = Stage ? Stage.Items : null;
            if (subscribedItems != null) { subscribedItems.Used += OnItemUsed; subscribedItems.Countered += OnItemCountered; subscribedItems.Notice += OnRaceNotice; }
            for (int t = 0; t < MatchSession.TeamCount; t++) crocodileHeldText[t] = null;
            if (raceMotionGuide) raceMotionGuide.Bind(Stage);
            if (raceWrongWay) raceWrongWay.Bind(Stage);
            if (raceAttackAlert) raceAttackAlert.Bind(Stage);
        }
        private void UnsubscribeStage()
        {
            if (raceMotionGuide) raceMotionGuide.Bind(null);
            if (raceWrongWay) raceWrongWay.Bind(null);
            if (raceAttackAlert) raceAttackAlert.Bind(null);
            if (subscribedRouter != null)
            {
                subscribedRouter.GestureReceived -= OnGesture; subscribedRouter.RequestExpired -= OnRequestExpired;
            }
            if (subscribedRace != null) { subscribedRace.Finished -= OnRaceFinished; subscribedRace.Notice -= OnRaceNotice; }
            if (subscribedCrocodile != null) { subscribedCrocodile.TeamChanged -= OnCrocodileTeamChanged; subscribedCrocodile.Notice -= OnCrocodileNotice; }
            if (subscribedItems != null) { subscribedItems.Used -= OnItemUsed; subscribedItems.Countered -= OnItemCountered; subscribedItems.Notice -= OnRaceNotice; }
            subscribedRouter = null; subscribedRace = null; subscribedCrocodile = null; subscribedItems = null;
        }

        // ---------------------------------------------------------------- items (use request from the HUD, record of real successes)
        /// <summary>HUD slot click: the use request goes to the stage, which validates, applies the effect and spends the item.</summary>
        public void UseItem(int team)
        {
            var items = Stage ? Stage.Items : null;
            if (items == null) { Notify("이 맵에는 아이템 효과가 연결되어 있지 않아요."); return; }
            if (Current != NodleihiPage.Race || !RaceRunning) return;
            items.TryUse(team);
        }
        private void OnItemUsed(int team, RaceItemType item) => ReportItem(item, false);
        private void OnItemCountered(int team) => ReportItem(RaceItemType.LightningArrow, true);
        /// <summary>Records one real use or counter on the server catalog id of GameRules; development input never records (simulation).</summary>
        private void ReportItem(RaceItemType item, bool counter)
        {
            string id = ServerItemId(item);
            if (string.IsNullOrEmpty(id)) return; // catalog id not configured: nothing to record, never an invented id
            try { Service.ReportItem(id, counter); }
            catch (Exception e) { Debug.LogWarning("[Nodleihi] item " + (counter ? "counter" : "use") + " not recorded: " + e.Message, this); }
        }
        private string ServerItemId(RaceItemType item)
        {
            if (!rules) return "";
            switch (item)
            {
                case RaceItemType.Wings: return rules.WingsItemId;
                case RaceItemType.Siren: return rules.SirenItemId;
                case RaceItemType.LightningArrow: return rules.LightningArrowItemId;
                default: return "";
            }
        }
        private void ReleaseStage()
        {
            ClearTeamMemories();
            CancelCountdown();
            if (raceIntro) raceIntro.Release();
            if (stageLoad != null) { StopCoroutine(stageLoad); stageLoad = null; }
            CancelPageRequests();
            UnsubscribeStage();
            stageReady = false;
            if (river) river.Unload();
        }
        private void AbortRace()
        {
            if (Race) Race.Abort();
            try { Service.CancelStart(); } catch (Exception e) { Debug.LogWarning("[Nodleihi] " + e.Message); }
        }
        private void RefreshStageState()
        {
            string state = stageLoadError != null ? "맵 로드 실패 · " + stageLoadError : !stageReady ? (SelectedStage ? SelectedStage.displayName : "맵") + " 맵을 준비하고 있어요…"
                : (SelectedStage ? SelectedStage.displayName : "맵") + " · " + (CameraCheckReady ? "출발 준비 완료" : "두 팀의 연결을 확인해 주세요");
            Set(NodleihiPage.Camera, "LoadState", state);
        }

        // ---------------------------------------------------------------- motion requests (one router path)
        private MotionCode? CurrentPageMotion =>
            Current == NodleihiPage.Camera ? MotionCode.CircleO : (MotionCode?)null;
        private bool RequestMotion(int player, MotionCode code, int windowMs)
        {
            var router = Router;
            if (router == null || !router.HasSource || router.Round != RoundState.Start) return false;
            CancelRequest(player);
            int id = router.AllocateRequestId();
            bool ok = router.Request(new MotionRequest { requestId = id, playerSlot = player + 1, team = (Team)(player / 2), motionCodes = new[] { code }, windowMs = windowMs });
            if (ok) pendingRequests[player] = id;
            return ok;
        }
        private void CancelRequest(int player)
        {
            if (player < 0 || player >= pendingRequests.Length || pendingRequests[player] <= 0) return;
            if (Router != null) Router.Cancel(pendingRequests[player]);
            pendingRequests[player] = 0;
        }
        private void CancelPageRequests() { for (int p = 0; p < 4; p++) CancelRequest(p); }
        private void OnGesture(GestureEvent e)
        {
            int p = Array.IndexOf(pendingRequests, e.requestId);
            if (p < 0) return;
            pendingRequests[p] = 0;
            if (Current == NodleihiPage.Camera) { ready[p] = true; RefreshReady(); }
        }
        private void OnRequestExpired(int requestId)
        {
            int p = Array.IndexOf(pendingRequests, requestId);
            if (p < 0) return;
            pendingRequests[p] = 0;
            var code = CurrentPageMotion;
            if (!ready[p] && code.HasValue) RequestMotion(p, code.Value, ReadyWindowMs);
        }

        // ---------------------------------------------------------------- development input (same router path)
        private void DevPerform(int p)
        {
            var fake = Stage ? Stage.KeyboardSource : null;
            if (fake == null || !KeyboardInput || !stageReady) return;
            var code = CurrentPageMotion;
            if (code.HasValue) fake.Input.DetectGesture(p + 1, code.Value);
        }
        private void DevConfirmAll() { for (int p = 0; p < 4; p++) DevPerform(p); }
        private MotionInputMode DesiredInputMode => AppBootstrap.Instance ? AppBootstrap.Instance.InputMode : editorInputMode;
        private void ApplyInputMode()
        {
            if (!Stage) return;
            bool keyboard = Stage.SelectInputSource(DesiredInputMode == MotionInputMode.Keyboard);
            if (DesiredInputMode == MotionInputMode.Keyboard && !keyboard) Notify("키보드 입력은 에디터·개발 빌드에서만 쓸 수 있어요. 카메라 입력을 사용합니다.");
        }
        private void ToggleInputMode()
        {
            if (!RaceStageRoot.KeyboardInputAllowed) { Notify("입력 전환은 에디터·개발 빌드에서만 가능해요."); return; }
            if (RaceRunning) { Notify("입력 방식은 경기를 마친 후 변경해 주세요."); return; }
            var next = DesiredInputMode == MotionInputMode.Keyboard ? MotionInputMode.Camera : MotionInputMode.Keyboard;
            if (AppBootstrap.Instance) AppBootstrap.Instance.InputMode = next; else editorInputMode = next;
            ApplyInputMode();
            // The router drops every request when its source changes: restart the checks of the current page.
            if (Current == NodleihiPage.Camera) { CancelPageRequests(); Array.Clear(ready, 0, 4); RefreshReady(); RequestReadyPoses(); }
            UpdateInputMode(); RefreshCameraFeeds();
        }
        private void UpdateInputMode()
        {
            bool keyboard = KeyboardInput && stageReady;
            var practice = TryFind<Button>(NodleihiPage.Camera, "CheckPractice"); if (practice) practice.gameObject.SetActive(keyboard);
            foreach (var b in optionsPanel.GetComponentsInChildren<Button>(true))
            {
                if (b.name != "Practice") continue;
                b.gameObject.SetActive(RaceStageRoot.KeyboardInputAllowed);
                var label = b.transform.Find("Label"); if (label) label.GetComponent<TMP_Text>().text = "입력 전환 · 현재 " + (DesiredInputMode == MotionInputMode.Keyboard ? "키보드" : "카메라");
            }
            nextStatusAt = 0f;
            foreach (var page in new[] { NodleihiPage.Camera, NodleihiPage.Race }) Set(page, "InputMode", InputStatusLine());
        }
        private string InputStatusLine()
        {
            if (!stageReady) return stageLoadError != null ? "맵 로드 실패 · " + stageLoadError : "맵과 카메라를 준비하면 입력이 연결돼요";
            var router = Router; var stage = Stage;
            if (router == null || !router.HasSource) return "입력 소스 없음 · 카메라 모듈 연결이 필요해요";
            var sb = new System.Text.StringBuilder(KeyboardInput ? "키보드 입력 · " : "카메라 입력 · ");
            for (int p = 0; p < 4; p++)
            {
                var state = router.Player(p);
                if (p > 0) sb.Append("  ");
                sb.Append(state.Label).Append(' ').Append(router.IsRecognized(state) ? "인식됨" : "인식 안 됨");
                if (Current == NodleihiPage.Race) sb.Append('·').Append(VisionPlayerState.InputLabel(router.DisplayedInput(state)));
            }
            if (KeyboardInput && stage.KeyboardSource) sb.Append("  |  ").Append(stage.KeyboardSource.KeyboardSummary);
            return sb.ToString();
        }
        private void UpdateStatusLine()
        {
            if (Time.unscaledTime < nextStatusAt) return;
            nextStatusAt = Time.unscaledTime + .25f;
            Set(Current, "InputMode", InputStatusLine());
        }

        // ---------------------------------------------------------------- tutorial
        // Demo only: no camera here. The rowing cue log (RREQ · RREQEND) is recorded on the camera-check page (see rowing check).
        private void EnterTutorial()
        {
            Array.Clear(ready, 0, ready.Length); CancelPageRequests();
            int s = Session.tutorialStep;
            bool sphinx = s == EncounterTutorialStep && SelectedStage && SelectedStage.sphinxQuiz;
            Set(NodleihiPage.Tutorial, "StepBadge/Step", (s + 1) + " / " + MotionNames.Length);
            Set(NodleihiPage.Tutorial, "VideoBoard/TutorialHint", sphinx ? SphinxMotionHint : MotionHints[s]);
            Set(NodleihiPage.Tutorial, "VideoBoard/DemoLabel", (s + 1).ToString("00") + " · " + (sphinx ? SphinxMotionName : MotionNames[s]));
            StopTutorialVideo();
            for (int step = 0; step < MotionNames.Length; step++)
                Find<RectTransform>(NodleihiPage.Tutorial, "TutorialStep" + step).gameObject.SetActive(step == s && !sphinx);
            Find<RectTransform>(NodleihiPage.Tutorial, SphinxStepName).gameObject.SetActive(sphinx);
            var rowing = TryFind<TutorialRowingSequence>(NodleihiPage.Tutorial, "TutorialStep" + s);
            if (rowing)
            {
                tutorialPresentation.ShowStep(s, rowing);
                return;
            }
            var demo = Find<UI.NodleihiPoseGraphic>(NodleihiPage.Tutorial, "DemoPose" + s);
            var player = Find<VideoPlayer>(NodleihiPage.Tutorial, "Video" + s);
            bool animated = demo.transform.parent.GetComponentInChildren<TutorialMotionGuidePlayer>(true);
            var clip = !sphinx && !animated && tutorialVideos != null && s < tutorialVideos.Length ? tutorialVideos[s] : null;
            var raw = player.GetComponent<RawImage>(); raw.gameObject.SetActive(clip); demo.gameObject.SetActive(!clip && !animated);
            demo.transform.parent.Find("Action").gameObject.SetActive(!clip); demo.transform.parent.Find("Tip").gameObject.SetActive(!clip);
            if (clip)
            {
                var resolution = tutorialPresentation.settings.videoResolution;
                videoTexture = new RenderTexture(resolution.x, resolution.y, 0);
                raw.texture = videoTexture; player.targetTexture = videoTexture; player.clip = clip; player.Play();
            }
            tutorialPresentation.ShowStep(s);
            // Stage activation also enables its input rig, so loading starts on the camera-check page.
        }
        private void StopTutorialVideo()
        {
            foreach (var player in pages[(int)NodleihiPage.Tutorial].GetComponentsInChildren<VideoPlayer>(true))
            {
                player.Stop(); player.targetTexture = null;
                player.GetComponent<RawImage>().texture = null;
            }
            if (videoTexture) { videoTexture.Release(); Destroy(videoTexture); videoTexture = null; }
        }
        public void PreviousTutorial()
        {
            if (Current != NodleihiPage.Tutorial || Session.tutorialStep <= 0) return;
            Session.tutorialStep--; EnterTutorial();
        }
        public void NextTutorial()
        {
            if (Current != NodleihiPage.Tutorial) return;
            if (Session.tutorialStep >= MotionNames.Length - 1) SkipTutorial();
            else { Session.tutorialStep++; EnterTutorial(); }
        }
        public void SkipTutorial()
        {
            if (Current == NodleihiPage.Tutorial) Navigate(NodleihiPage.Camera);
        }
        private void UpdateTutorial() => tutorialPresentation.Tick(Time.unscaledDeltaTime);

        // ---------------------------------------------------------------- camera check
        private void EnterCamera()
        {
            autoStartAttempted = false; CameraDocked = false; SetCameraDockLayout(0);
            rowingCheckStep = RowingCheckIdle; rowingPreviewStep = -1;
            if (rowingCard) rowingCard.gameObject.SetActive(false);
            Array.Clear(ready, 0, 4); CancelPageRequests();
            Set(NodleihiPage.Camera, "Countdown", ""); RefreshReady();
            foreach (var pose in pages[(int)NodleihiPage.Camera].GetComponentsInChildren<UI.NodleihiPoseGraphic>(true)) { pose.motion = 4; pose.animate = true; pose.SetVerticesDirty(); }
            EnsureStageLoading();
            if (stageReady) BeginCameraIntro();
            RequestReadyPoses();
            RefreshStageState();
        }
        private void RequestReadyPoses()
        {
            if (!stageReady) return;
            var fake = Stage ? Stage.KeyboardSource : null;
            if (fake) fake.SimulatedGesture = MotionCode.CircleO;
            for (int p = 0; p < 4; p++) if (!ready[p]) RequestMotion(p, MotionCode.CircleO, ReadyWindowMs);
        }
        private void RefreshReady()
        {
            for (int p = 0; p < 4; p++)
            {
                Set(NodleihiPage.Camera, "Ready" + p + "/Label", (p + 1) + (ready[p] ? "P 확인 완료" : "P 확인 중"));
                var button = TryFind<Button>(NodleihiPage.Camera, "Ready" + p);
                if (button) button.interactable = KeyboardInput && stageReady && !ready[p];
            }
        }
        // A successful gesture completes that player's check for this preparation attempt.
        // Live tracking still gates gameplay input in the router, but never revokes a completed check.
        // EnterCamera and input-source changes clear ready[] before requesting a new verification.
        private bool CameraCheckReady => Current == NodleihiPage.Camera && stageReady && Race != null && ready.All(v => v);
        private bool CanStartRace => PreparationReady && CameraDocked && raceIntro && raceIntro.IsReady;
        /// <summary>Circle check done, then the camera rowing check (forward → backward) done or not needed. The countdown waits for this.</summary>
        private bool PreparationReady => CameraCheckReady && rowingCheckStep == RowingCheckDone && rowingPreviewStep < 0; // a development preview holds the countdown

        // ---------------------------------------------------------------- rowing check (S15P31A206-284 · 288)
        // After every player confirmed with the circle and the intro split the screen (CameraDocked), the centre card
        // (NodleihiFlow.RowingCheckCard) shows the tutorial's "row forward 3 times" then "row backward 3 times" demo for the players to
        // follow, and the open stage camera logs RREQ · RREQEND per seat with the P · J rows in between (CameraMotionSource.BeginRowingCheck,
        // separate "Tutorial" upload). The countdown starts only after the check.
        // The race is still holding (strokes disabled), so rowing here never moves the boats. Keyboard input or no camera: skipped.
        // Moves on by count, not time: as soon as every visible player has rowed 3 times (seats nobody stands in close as skip).
        // rowingWindowSeconds (30 s) is only a hidden safety cap so an unrecognised stroke never blocks the race → timeout.
        // Leaving the page → cancel.
        private const int RowingCheckIdle = -1, RowingCheckDone = 2;
        private int rowingCheckStep = RowingCheckIdle; // 0 forward, 1 backward
        private CameraMotionSource rowingCheckSource;
        private float RowingWindowSeconds => tutorialPresentation && tutorialPresentation.settings ? tutorialPresentation.settings.rowingWindowSeconds : 30;
        private int RowingStrokes => tutorialPresentation && tutorialPresentation.settings ? tutorialPresentation.settings.rowingStrokes : 3;
        private bool RowingCheckRunning => rowingCheckStep >= 0 && rowingCheckStep < RowingCheckDone;
        private bool RowingCheckEnabled => tutorialPresentation && tutorialPresentation.settings && tutorialPresentation.settings.rowingCheckEnabled;

        private void UpdateRowingCheck()
        {
            // ready[] is cleared on re-entry and input changes: the next circle check asks for a fresh rowing check.
            if (!CameraCheckReady) { CloseRowingCheck(false); return; }
            if (rowingCheckStep == RowingCheckDone) return;
            if (rowingCheckStep == RowingCheckIdle)
            {
                // Switched off again (team decision, 2026-11-20): no card, no RREQ log, straight to the countdown. The whole
                // feature stays in code; turn TutorialPresentation.asset › rowingCheckEnabled back on to bring it back.
                if (!RowingCheckEnabled) { rowingCheckStep = RowingCheckDone; return; }
                if (!CameraDocked) return; // wait until the intro has split the screen
                var source = Stage && !KeyboardInput && DesiredInputMode == MotionInputMode.Camera ? Stage.CameraSource : null;
                if (!source || !source.BeginRowingCheck()) { rowingCheckStep = RowingCheckDone; return; }
                rowingCheckSource = source;
                BeginRowingStep(0);
                return;
            }
            // The camera module went away mid-check (input switched, stage released): it already closed the log as aborted.
            if (!rowingCheckSource || !rowingCheckSource.RowingCheckOpen) { rowingCheckSource = null; rowingCheckStep = RowingCheckDone; return; }
            var kb = Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame) { SkipRowingCheck(); return; }
            _ = rowingCheckSource.RowingCueSeconds; // ticks the cue clock so the window ends (timeout) even without camera frames
            if (!rowingCheckSource.RowingCueActive) { NextRowingStep(); return; }
            if (rowingCheckSource.RowingCueSettled)
            {
                rowingCheckSource.EndRowingCue(CameraLogFormat.CueSkip);
                NextRowingStep();
            }
        }
        private void BeginRowingStep(int step)
        {
            rowingCheckStep = step;
            rowingCheckSource.BeginRowingCue(step == 1, Mathf.RoundToInt(RowingWindowSeconds * 1000), RowingStrokes);
        }
        /// <summary>
        /// Skip button / Space on the centre card: ends the whole rowing check now (open seats close as skip, which the PC pipeline
        /// leaves out of training) and goes on to the countdown, so an unrecognised stroke never holds the race.
        /// </summary>
        public void SkipRowingCheck()
        {
            if (rowingPreviewStep >= 0 && !RowingCheckRunning) { rowingPreviewStep = -1; return; }
            if (!RowingCheckRunning) return;
            if (rowingCheckSource) rowingCheckSource.EndRowingCue(CameraLogFormat.CueSkip);
            CloseRowingCheck(true);
            rowingCheckStep = RowingCheckDone;
        }
        private void NextRowingStep()
        {
            if (rowingCheckStep == 0) { BeginRowingStep(1); return; }
            CloseRowingCheck(true);
            rowingCheckStep = RowingCheckDone;
        }
        /// <summary>completed: the check finished toward the race; false: the page or the circle check went away (open cue → cancel).</summary>
        private void CloseRowingCheck(bool completed)
        {
            if (rowingCheckSource) rowingCheckSource.FinishRowingCheck(completed);
            rowingCheckSource = null;
            if (!completed) rowingCheckStep = RowingCheckIdle;
        }
        /// <summary>Per seat: strokes as dots (1P ●●○ = 2 of 3), "완료" once the seat is done, "안 보임" while the camera does not see the player.</summary>
        private string RowingSeatLine(Func<int, int> count, Func<int, bool> done, Func<int, bool> recognized)
        {
            var sb = new System.Text.StringBuilder();
            for (int slot = 1; slot <= 4; slot++)
            {
                if (slot == 3) sb.Append("    |    "); else if (slot > 1) sb.Append("   ");
                int n = Mathf.Clamp(count(slot), 0, RowingStrokes);
                sb.Append(slot).Append("P ").Append('●', n).Append('○', RowingStrokes - n);
                if (done(slot)) sb.Append(" 완료");
                else if (!recognized(slot)) sb.Append(" 안 보임");
            }
            return sb.ToString();
        }
        private void BeginCameraIntro()
        {
            if (!Stage || !raceIntroSettings || !cameraUiSettings || cameraUiSettings.dockedPositions == null
                || cameraUiSettings.dockedPositions.Length != Stage.TeamCount)
            { Notify("출발 카메라·화면 배치 설정을 확인해 주세요."); return; }
            if (!raceIntro) raceIntro = Stage.GetComponent<RaceIntroDirector>() ?? Stage.gameObject.AddComponent<RaceIntroDirector>();
            raceIntro.Begin(Stage, raceIntroSettings);
        }
        private void UpdateCameraCheck()
        {
            UpdateRowingCheck();
            UpdateCameraDock();
            UpdateRowingCheckCard();
            if (!PreparationReady)
            {
                CancelCountdown(); autoStartAttempted = false;
            }
            if (CanStartRace && !countdown && !autoStartAttempted) StartCountdown();
            var start = Find<Button>(NodleihiPage.Camera, "StartRace");
            start.gameObject.SetActive(autoStartAttempted && !countdown && CanStartRace);
            start.interactable = CanStartRace && !countdown;
            var practice = Find<Button>(NodleihiPage.Camera, "CheckPractice");
            practice.interactable = !countdown && CameraDockProgress == 0;
            RefreshStageState(); UpdateStatusLine();
        }
        private void StartCountdown()
        {
            if (!CanStartRace || countdown) return;
            autoStartAttempted = true;
            countdownRoutine = StartCoroutine(Countdown(pageVersion));
        }
        private void CancelCountdown()
        {
            bool cancelledMidway = countdownRoutine != null;
            if (countdownRoutine != null) StopCoroutine(countdownRoutine);
            countdownRoutine = null; countdown = false;
            // A completed countdown clears its routine before BeginRace, so Navigate(Race) lands here and keeps the start beep.
            if (cancelledMidway || !RaceRunning) GameAudio.Stop("Countdown");
            if (raceStartSignal) raceStartSignal.Hide();
            if (pages != null && pages.Length > (int)NodleihiPage.Camera && pages[(int)NodleihiPage.Camera])
                Set(NodleihiPage.Camera, "Countdown", "");
        }
        private IEnumerator Countdown(int version)
        {
            countdown = true;
            float step = rules ? rules.CountdownSeconds / 3f : 1f;
            for (int remaining = 3; remaining >= 1; remaining--)
            {
                if (!IsCurrent(version)) yield break;
                if (!CanStartRace) { CancelCountdown(); Notify("출발 준비 상태가 바뀌어 카운트다운을 멈췄어요."); yield break; }
                Set(NodleihiPage.Camera, "Countdown", remaining.ToString());
                if (raceStartSignal) raceStartSignal.ShowStep(remaining);
                // One clip for the whole start: its beeps fall on the three lights (1 s apart) and the start.
                if (remaining == 3) GameAudio.Play("Countdown");
                yield return new WaitForSecondsRealtime(step);
            }
            if (!IsCurrent(version)) yield break;
            if (!CanStartRace) { CancelCountdown(); Notify("출발 준비 상태가 바뀌어 카운트다운을 멈췄어요."); yield break; }
            Set(NodleihiPage.Camera, "Countdown", "출발!");
            countdownRoutine = null;
            if (!BeginRace()) CancelCountdown();
            // Navigate(Race) cancels the countdown. Present START only after the actual race accepted Begin.
            else if (raceStartSignal) raceStartSignal.ShowStart();
        }
        private bool BeginRace()
        {
            // Development input exercises the real game but must never create achievement progress.
            Service.SimulateGameplay = KeyboardInput;
            try { Service.BeginRound(CameraCheckReady); }
            catch (Exception e) { Notify(MatchService.Describe(e)); return false; }
            CancelPageRequests();
            if (Race == null || !Race.Begin())
            {
                try { Service.CancelStart(); } catch (Exception) { }
                Notify("경기를 시작하지 못했어요. 맵 상태를 확인해 주세요."); return false;
            }
            Navigate(NodleihiPage.Race);
            return true;
        }

        // ---------------------------------------------------------------- race HUD
        private void EnterRace()
        {
            if (Race == null || !Race.IsRacing) { Navigate(NodleihiPage.Camera); return; }
            ClearPhotos();
            river.SetSplit(true);
            var fake = Stage ? Stage.KeyboardSource : null;
            if (fake) fake.SimulatedGesture = MotionCode.Bow; // the low-log passages ask for Bow during the race
            for (int t = 0; t < 2; t++)
            {
                lastAwardShown[t] = -100f; crocodileHeldText[t] = null;
                Callout(t, raceStartSignal ? "" : "출발!", raceStartSignal ? 0 : 1.2f);
                for (int s = 0; s < RaceItems.MaximumHeld; s++) raceItemSlots[t * RaceItems.MaximumHeld + s].interactable = false;
            }
            Find<RectTransform>(NodleihiPage.Race, "PhotoNotice").gameObject.SetActive(false);
            UpdateRace();
        }
        private void Callout(int team, string message, float seconds = 1.4f)
        {
            transientCallout[team] = message;
            calloutUntil[team] = Time.unscaledTime + seconds;
            if (Race != null) RefreshCallout(team, Race, Race.FinishTime(team));
        }
        /// <summary>Finish, crocodile hold, physical recovery, lightning defense, grace, then transient notices. SOS reuse cooldown never locks movement.</summary>
        private void RefreshCallout(int t, RaceSession race, float finish)
        {
            var boat = Stage ? Stage.Boat(t) : null;
            var sos = raceSosViews != null && t < raceSosViews.Length ? raceSosViews[t] : null;
            string recovery = boat && boat.IsEscapeHeld && sos && sos.style
                ? string.Format(sos.style.sosRecoveryNoticeFormat, Mathf.CeilToInt(boat.EscapeHoldRemaining)) : null;
            string text = finish >= 0f ? "도착! " + NodleihiSession.TimeText(finish)
                : crocodileHeldText[t] ?? recovery ?? (subscribedItems != null && subscribedItems.IsLightningStruck(t) ? "" // the attack banner and defence prompt say it
                : race.GraceRemaining > 0f ? "완주까지 " + Mathf.CeilToInt(race.GraceRemaining) + "초"
                : Time.unscaledTime <= calloutUntil[t] ? transientCallout[t] ?? "" : "");
            Set(NodleihiPage.Race, "Callout" + t, text);
        }
        private void OnRaceNotice(int team, string message) { if (Current == NodleihiPage.Race) Callout(team, message, 2f); }
        private void OnCrocodileNotice(int team, string message)
        {
            if (Current == NodleihiPage.Race && subscribedCrocodile != null) Callout(team, message, subscribedCrocodile.NoticeSeconds);
        }
        /// <summary>Rebuilt only when the encounter reports a change, so the race HUD allocates nothing per frame for it.</summary>
        private void OnCrocodileTeamChanged(int team)
        {
            var croc = subscribedCrocodile;
            crocodileHeldText[team] = croc != null && croc.State(team) == CrocodileTeamState.Held
                ? "악어에게 잡혔어요! 둘 다 악어 박수 " + croc.Claps(team) + "/" + croc.Required : null;
        }
        private Sprite ItemIcon(RaceItemType item) => item == RaceItemType.Wings ? wingsItemIcon : item == RaceItemType.Siren ? sirenItemIcon
            : item == RaceItemType.LightningArrow ? lightningArrowItemIcon : null;
        /// <summary>The icon image of a race item slot, added once under the slot button (no raycast, inset from the frame).</summary>
        private static UnityEngine.UI.Image SlotIcon(Button slot)
        {
            var existing = slot.transform.Find("Icon");
            if (existing) return existing.GetComponent<UnityEngine.UI.Image>();
            var rect = new GameObject("Icon", typeof(RectTransform), typeof(UnityEngine.UI.Image)).GetComponent<RectTransform>();
            rect.SetParent(slot.transform, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(4f, 4f); rect.offsetMax = new Vector2(-4f, -4f);
            var image = rect.GetComponent<UnityEngine.UI.Image>();
            image.preserveAspect = true; image.raycastTarget = false; image.enabled = false;
            return image;
        }
        private static string ItemName(RaceItemType item) =>(int)item >= 0 && (int)item < ItemNames.Length ? ItemNames[(int)item] : "—";
        private void UpdateRace()
        {
            var race = Race; var root = Stage;
            if (race == null || root == null) return;
            float elapsed = race.Elapsed;
            int leader = Leader(race, root);
            for (int t = 0; t < 2; t++)
            {
                var boat = root.Boat(t);
                if (boat == null) continue;
                raceRanks[t].SetRank(leader == t ? 1 : 2);
                if (raceComboViews != null && t < raceComboViews.Length && raceComboViews[t])
                    raceComboViews[t].Present(race.ComboCount(t), race.ComboCapacity, boat.IsComboBoostActive);
                var marker = Find<RectTransform>(NodleihiPage.Race, "Marker" + t); var pos = marker.anchoredPosition; pos.x = Mathf.Lerp(NodleihiUi.RaceProgressMarkerStartX, NodleihiUi.RaceProgressMarkerEndX, boat.Progress); marker.anchoredPosition = pos;
                var inventory = root.Inventory(t);
                bool usable = root.Items != null && root.Items.CanUse(t);
                for (int s = 0; s < RaceItems.MaximumHeld; s++)
                {
                    bool held = inventory != null && s < inventory.Count;
                    var slot = raceItemSlots[t * RaceItems.MaximumHeld + s];
                    // A held item shows its icon; the name stays as the fallback when no icon is assigned.
                    Sprite icon = held ? ItemIcon(inventory.ItemAt(s)) : null;
                    var image = SlotIcon(slot);
                    if (image.sprite != icon) image.sprite = icon;
                    if (image.enabled != (icon != null)) image.enabled = icon != null;
                    string label = inventory == null ? "—" : held ? (icon != null ? "" : ItemName(inventory.ItemAt(s))) : inventory.IsRouletteRolling && s == inventory.Count ? "룰렛…" : "—";
                    Set(NodleihiPage.Race, "Item" + t + "_" + s + "/Label", label);
                    if (slot.interactable != (held && usable)) slot.interactable = held && usable;
                }
                if (inventory != null && inventory.LastAwardedAt > lastAwardShown[t]) { lastAwardShown[t] = inventory.LastAwardedAt; Callout(t, "아이템 획득: " + ItemName(inventory.LastAwardedItem), 2f); }
                float finish = race.FinishTime(t);
                RefreshCallout(t, race, finish);
                bool canEscape = race.IsRacing && finish < 0f && boat.CanEscape;
                if (raceSosViews != null && t < raceSosViews.Length && raceSosViews[t])
                    raceSosViews[t].Present(boat.EscapeCooldownRemaining, boat.EscapeCooldownDuration, canEscape);
                else
                {
                    var sos = TryFind<Button>(NodleihiPage.Race, "Sos" + t);
                    if (sos) sos.interactable = canEscape;
                }
            }
            string time = NodleihiSession.TimeText(elapsed);
            SetRaceHudVisible(!revealHudAfterFirstStroke || race.HasAppliedStroke);
            Set(NodleihiPage.Race, "Timer/Value", time); Set(NodleihiPage.Race, "Timer/TimerShadow", time);
            UpdateStatusLine();
            UpdateRacePhotoCheckpoints();
        }
        private void SetRaceHudVisible(bool visible)
        {
            foreach (var rank in raceRanks) rank.SetVisible(visible);
            foreach (var slot in raceItemSlots)
                if (slot.gameObject.activeSelf != visible) slot.gameObject.SetActive(visible);
        }

        private static int Leader(RaceSession race, RaceStageRoot root)
        {
            int winner = race.Winner;
            if (winner >= 0) return winner;
            float a = root.Boat(0) ? root.Boat(0).Progress : 0f, b = root.Boat(1) ? root.Boat(1).Progress : 0f;
            return a >= b ? 0 : 1;
        }
        private void OnRaceFinished(RaceSession race)
        {
            if (Current != NodleihiPage.Race) return;
            float[] times = race.FinishTimesCopy();
            float[] rates = { race.TogetherRatio(0), race.TogetherRatio(1) };
            int winner = race.Winner;
            try { if (!Service.RecordFinish(winner >= 0, winner, times, rates)) Notify("결과를 기록하지 못했어요."); }
            catch (Exception e) { Notify(MatchService.Describe(e)); }
            if(smileShutter)smileShutter.Stop();
            resultTransition=StartCoroutine(ShowResultAfterCheer(pageVersion));
        }
        private IEnumerator ShowResultAfterCheer(int version)
        {
            yield return new WaitForSecondsRealtime(resultPresentation?resultPresentation.finishCelebrationSeconds:0);
            resultTransition=null;
            if(IsCurrent(version)&&Current==NodleihiPage.Race&&Race&&Race.State==RaceState.Finished)Navigate(NodleihiPage.Result);
        }

        // ---------------------------------------------------------------- result
        private void ShowResult()
        {
            if(smileShutter)smileShutter.Stop();
            if (river && river.IsLoaded) river.SetSplit(false);
            int winner = Match.winnerTeam;
            if (winner >= 0) GameAudio.Play("Victory");
            Set(NodleihiPage.Result, "Winner/Team", winner < 0 ? "기록 없음" : Match.GetTeamName(winner));
            Set(NodleihiPage.Result, "Winner/Time", winner < 0 ? "완주한 팀이 없어요" : "완주 " + NodleihiSession.TimeText(Match.finishTimes[winner]));
            ShowResultRecords(winner);
            string chemistry = winner < 0 ? "함께 노를 저어 기록을 만들어보세요"
                : Match.GetTeamName(winner) + " 함께 젓기 " + Mathf.RoundToInt(Match.syncRates[winner] * 100) + "% · " + (Match.syncRates[winner] >= .8f ? "눈빛만 봐도 통하는 사이!" : Match.syncRates[winner] >= .55f ? "조금만 더 맞추면 완벽해요!" : "다음 판엔 박자를 더 맞춰봐요!");
            Set(NodleihiPage.Result, "Chemistry/Text", IsOffline ? chemistry : chemistry + "\n업적을 저장하는 중…");
            Set(NodleihiPage.Result, "VictoryBadge/Label", winner < 0 ? "다음 도전을 기다려요" : Match.GetTeamName(winner) + " 우승!");
            ShowRematch(winner);
            foreach (string path in new[] { "Winner/Team", "Ranks/Row0", "Ranks/Row1", "VictoryBadge/Label", "Chemistry/Text", "TeamPhoto0/TeamLabel", "TeamPhoto1/TeamLabel" })
            {
                var text = Label(NodleihiPage.Result, path);
                if (text && !text.enableAutoSizing)
                {
                    text.fontSizeMax = text.fontSize; text.fontSizeMin = path == "Winner/Team" || path.EndsWith("TeamLabel") ? 10 : 14; text.enableAutoSizing = true;
                }
            }
            Set(NodleihiPage.Result, "Home/Label", "선택으로");
            for (int team = 0; team < MatchSession.TeamCount; team++)
            {
                var label = Label(NodleihiPage.Result, "TeamPhoto" + team + "/TeamLabel");
                if (label) label.text = Match.GetTeamName(team);
            }
            var celebration = pages[(int)NodleihiPage.Result].GetComponent<NodleihiVictoryStage>();
            if (celebration)
            {
                if (!celebration.viewport) celebration.viewport = TryFind<RawImage>(NodleihiPage.Result, "VictoryViewport");
                if (!celebration.raftPrefab) celebration.raftPrefab = celebrationRaftPrefab;
                celebration.Show(winner, Session.picks);
            }
            // Podium full shot first, then the board fades in (ResultRevealDirector); the podium stops drawing once hidden.
            var reveal = pages[(int)NodleihiPage.Result].GetComponent<ResultRevealDirector>();
            if (reveal)
            {
                reveal.PodiumHidden -= OnResultPodiumHidden; reveal.PodiumHidden += OnResultPodiumHidden;
                reveal.Begin();
            }
            ShowTeamMemories();
            SaveProgress(chemistry);
            LoadResultRanking();
        }
        /// <summary>
        /// This race's two lines, fastest first, each on a lane in its team's colour: "1위  TEAM 2   01:00.06" and the
        /// runner-up's gap ("+3.29초"). Team names are typed by players, so they are shown as written, never as markup.
        /// </summary>
        private void ShowResultRecords(int winner)
        {
            for (int row = 0; row < MatchSession.TeamCount; row++)
            {
                int t = winner < 0 ? row : row == 0 ? winner : 1 - winner;
                string name = Match.GetTeamName(t).Replace("</noparse>", "");
                string line = (row + 1) + "위  <noparse>" + name + "</noparse><pos=50%>" + NodleihiSession.TimeText(Match.finishTimes[t]);
                if (row > 0 && winner >= 0 && Match.finishTimes[t] >= 0 && Match.finishTimes[winner] >= 0)
                    line += "  <size=78%>+" + (Match.finishTimes[t] - Match.finishTimes[winner]).ToString("0.00") + "초</size>";
                Set(NodleihiPage.Result, "Ranks/Row" + row, line);
                var lane = TryFind<Noddsay.StartScreen.RoundedPanel>(NodleihiPage.Result, "RecordLane" + row);
                if (lane && resultPresentation)
                {
                    // A light chip in the team's colour, the winner's a little stronger (as authored by ResultScreenPalette).
                    lane.color = resultPresentation.recordLane;
                    lane.bottomColor = new Color(resultPresentation.recordLane.r, resultPresentation.recordLane.g, resultPresentation.recordLane.b, resultPresentation.recordLane.a * .78f);
                }
                var glassLane = TryFind<Noddsay.Nodleihi.UI.ResultGlassSurface>(NodleihiPage.Result, "RecordLane" + row);
                if (glassLane && resultPresentation)
                {
                    glassLane.color = resultPresentation.recordLane;
                    glassLane.bottomColor = new Color(resultPresentation.recordLane.r, resultPresentation.recordLane.g, resultPresentation.recordLane.b, resultPresentation.recordLane.a * .78f);
                }
            }
        }
        /// <summary>
        /// The call to race again, aimed at the runner-up: "리벤지 한 판!" on the retry action and the time that turns the
        /// result around above it ("TEAM 1, 3.29초만 줄이면 역전!"). Without a winner it stays a plain retry.
        /// </summary>
        private void ShowRematch(int winner)
        {
            int loser = winner < 0 ? -1 : 1 - winner;
            string hint;
            if (loser < 0) hint = "한 판 더 해서 첫 완주 기록을 남겨 봐요!";
            else if (Match.finishTimes[loser] < 0) hint = Match.GetTeamName(loser) + ", 다음엔 끝까지 완주해서 역전!";
            else hint = Match.GetTeamName(loser) + ", " + Mathf.Max(.01f, Match.finishTimes[loser] - Match.finishTimes[winner]).ToString("0.00") + "초만 줄이면 역전!";
            var line = TryFind<Noddsay.StartScreen.RoundedPanel>(NodleihiPage.Result, "RematchHint");
            if (line)
            {
                var text = line.GetComponentInChildren<TMP_Text>(true);
                if (text) text.text = hint;
            }
            var retry = TryFind<Button>(NodleihiPage.Result, "Retry");
            var label = retry ? retry.GetComponentInChildren<TMP_Text>(true) : null;
            if (label) label.text = loser < 0 ? "다시하기" : "리벤지 한 판!";
        }
        private void OnResultPodiumHidden()
        {
            var celebration = pages[(int)NodleihiPage.Result].GetComponent<NodleihiVictoryStage>();
            if (celebration) celebration.Rendering = false;
        }
        private async void SaveProgress(string chemistry)
        {
            if (IsOffline) return;
            int version = pageVersion; var token = pageLifetime.Token;
            string status;
            try
            {
                await Service.SavePendingAsync(token);
                if (!IsCurrent(version)) return;
                var content = Service.Content; var receipt = content.LastReceipt;
                if (content.Simulated) status = "이번 경기 업적 저장 안 함 (미리보기)";
                else if (content.LastRejectionCode != null) status = "이번 경기는 저장할 수 없어요 (" + content.LastRejectionCode + ")";
                else if (receipt != null)
                {
                    status = "업적 저장 완료 · 달성 " + receipt.achievements.Count(a => a.achievedAt != null) + "개";
                    var names = content.Characters.characters.Where(c => receipt.unlockedCharacterIds.Contains(c.characterId)).Select(c => c.name).ToArray();
                    if (names.Length > 0) status += " · 해금: " + string.Join(", ", names);
                }
                else status = "업적 저장을 확인하지 못했어요";
                if (content.PendingCount > 0) status += " · 미저장 " + content.PendingCount + "판";
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { if (!IsCurrent(version)) return; status = MatchService.Describe(e); }
            Set(NodleihiPage.Result, "Chemistry/Text", chemistry + "\n" + status);
        }
        private void RetryRound()
        {
            try { Service.RetryRound(); }
            catch (Exception e) { Notify(MatchService.Describe(e)); return; }
            // A fresh stage load guarantees consumed boxes, inventories, boost pads and requests do not carry over.
            ReleaseStage();
            Navigate(NodleihiPage.Camera);
        }
        private void ReturnToSelection()
        {
            try { Service.ReturnToSelection(); }
            catch (Exception e) { Notify(MatchService.Describe(e)); return; }
            Navigate(NodleihiPage.Character);
        }
    }
}
