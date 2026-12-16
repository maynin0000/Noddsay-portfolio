using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.Core;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Nodleihi.UI;
using Noddsay.UI.Flow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>
    /// Product flow smoke test from Bootstrap: title → four picks → map → tutorial (no capture) →
    /// camera check (stage loads) → countdown → full race driven through the real input path (FakeMotionSource → router → driver)
    /// → result → retry, three rounds in a row. It checks scene ownership (one listener, two race cameras, one
    /// EventSystem), that both rafts move, that bow passages, pickups and photos happen, and that a retry starts clean.
    /// Real webcam recognition and the server account are out of its scope.
    /// </summary>
    [InitializeOnLoad]
    public static class FrontendFlowSmoke
    {
        public const string Report = "Artifacts/Frontend195/flow-smoke.txt";
        public const string PreparationReport = "Artifacts/Frontend195/preparation-smoke.txt";
        private const string Key = "Noddsay.FrontendFlowSmoke.Requested";
        private const string PreparationKey = Key + ".PreparationOnly";
        private static bool preparationOnly;
        private static string ActiveReport => preparationOnly ? PreparationReport : Report;
        private const int Rounds = 3;
        private const float RoundTimeout = 260f;
        private static int state, round, tutorialStep, cycles;
        private static double stateAt;
        private static double nextProgressAt;
        private static float raceStartedAt, nextStroke, lastLog;
        private static int strokeIndex;
        private static NodleihiFlow flow;
        private static readonly List<string> passed = new List<string>(), failed = new List<string>();
        private static bool active, lossChecked;
        private static float[] startProgress = new float[2];
        private static int pickupsSeen, bowsSeen, photosSeen;
        private static int crocClapsSeen, crocHoldsSeen, crocEscapesSeen, crocCrossInterference, crocHoldMismatches, crocHudMisses;
        private static float crocMaxHeldDrift;
        private static CrocodileEncounter trackedCrocodile;
        private static RaceItemEffects trackedItems;
        private static int itemUsesSeen, itemCountersSeen, itemStrikesSeen, itemConsumeMismatches, wingsMovingFrames, itemLightningSeen;
        private static int itemHintFrames, itemIconFrames, itemIconMisses, useGuideLeaks;
        private static readonly float[] nextItemUse = new float[2];
        private static readonly int[] countBeforeUse = new int[2];
        private static readonly CrocodileTeamState[] crocPrevState = new CrocodileTeamState[2];
        private static readonly float[] crocHeldAt = new float[2], nextClap = new float[2];
        private static readonly int[] crocHeldFrames = new int[2];
        private static Color expectedStageAmbient, expectedHomeAmbient;
        private static float expectedStageIntensity;
        private static bool stageLightingCaptured;
        private static string runtimeError;
        static FrontendFlowSmoke() { EditorApplication.playModeStateChanged += PlayModeChanged; }

        [MenuItem("noddsay/Product/Run Frontend Flow Smoke (Bootstrap)")]
        public static void Run() => Run(false);

        [MenuItem("noddsay/Product/Run Frontend Preparation Smoke (Bootstrap)")]
        public static void RunPreparation() => Run(true);

        /// <summary>Batch entry (-executeMethod): the full smoke, then the editor exits with 0 (pass) or 1.</summary>
        public static void RunBatch() { SessionState.SetBool(ExitKey, true); Run(false); }
        private const string ExitKey = Key + ".ExitEditor";

        private static void Run(bool onlyPreparation)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new InvalidOperationException("Save or discard the open scene first.");
            EditorSceneManager.OpenScene(Noddsay.Editor.StagePromotion.BootstrapScenePath, OpenSceneMode.Single);
            preparationOnly = onlyPreparation;
            Directory.CreateDirectory(Path.GetDirectoryName(ActiveReport));
            File.WriteAllText(ActiveReport, "RUNNING\n");
            SessionState.SetBool(Key, true);
            SessionState.SetBool(PreparationKey, preparationOnly);
            EditorApplication.EnterPlaymode();
        }
        private static void PlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false)) Begin();
            if (change == PlayModeStateChange.ExitingPlayMode && active) Finish("play mode left before the test finished");
        }
        private static void Begin()
        {
            SessionState.SetBool(Key, false);
            preparationOnly = SessionState.GetBool(PreparationKey, false);
            SessionState.EraseBool(PreparationKey);
            state = round = tutorialStep = cycles = 0; stateAt = EditorApplication.timeSinceStartup;
            nextProgressAt = 0;
            passed.Clear(); failed.Clear(); active = true; lossChecked = false; pickupsSeen = bowsSeen = photosSeen = 0;
            crocClapsSeen = crocHoldsSeen = crocEscapesSeen = crocCrossInterference = crocHoldMismatches = crocHudMisses = 0; crocMaxHeldDrift = 0f; trackedCrocodile = null;
            itemUsesSeen = itemCountersSeen = itemStrikesSeen = itemConsumeMismatches = wingsMovingFrames = itemLightningSeen = 0; TrackItems(null);
            itemHintFrames = itemIconFrames = itemIconMisses = useGuideLeaks = 0;
            expectedHomeAmbient = RenderSettings.ambientSkyColor;
            stageLightingCaptured = false;
            runtimeError = null;
            Application.logMessageReceived -= RecordRuntimeError;
            Application.logMessageReceived += RecordRuntimeError;
            SceneManager.activeSceneChanged -= CaptureStageLighting;
            SceneManager.activeSceneChanged += CaptureStageLighting;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        private static void CaptureStageLighting(Scene previous, Scene current)
        {
            if (RaceStageRoot.FindIn(current) == null) return;
            expectedStageAmbient = RenderSettings.ambientSkyColor;
            expectedStageIntensity = RenderSettings.ambientIntensity;
            stageLightingCaptured = true;
        }
        private static void RecordRuntimeError(string message, string stack, LogType type)
        {
            if ((type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                && !message.StartsWith("connection.state_change", StringComparison.Ordinal))
                runtimeError = type + ": " + message + "\n" + stack;
        }
        private static bool StageLightingRestored() => stageLightingCaptured
            && Vector4.Distance(RenderSettings.ambientSkyColor, expectedStageAmbient) < .001f
            && Mathf.Abs(RenderSettings.ambientIntensity - expectedStageIntensity) < .001f;
        private static void Check(bool condition, string description)
        {
            (condition ? passed : failed).Add(description);
            if (!condition) Debug.LogWarning("[FlowSmoke] FAIL " + description);
        }
        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            passed.Add(description);
        }
        private static void Next() { state++; stateAt = EditorApplication.timeSinceStartup; }
        private static void Click(NodleihiPage page, string name)
        {
            var b = flow.Find<Button>(page, name);
            Require(b.gameObject.activeInHierarchy && b.interactable, page + "/" + name + " enabled");
            b.onClick.Invoke();
        }
        private static RaceStageRoot Stage => flow.Stage;
        private static FakeMotionSource Fake => Stage ? Stage.KeyboardSource : null;

        private static void Tick()
        {
            if (!active || EditorApplication.isCompiling) return;
            try
            {
                if (runtimeError != null) throw new InvalidOperationException(runtimeError);
                double now = EditorApplication.timeSinceStartup;
                // Rowing, physics and RaceSession use game time. Editor stalls must not consume a race's timeout.
                double elapsed = state == 8 ? Time.time - raceStartedAt : now - stateAt;
                if (elapsed > (state == 8 ? RoundTimeout : 90)) throw new TimeoutException("timed out: " + Progress(now));
                if (!flow) flow = Object.FindFirstObjectByType<NodleihiFlow>();
                if (!flow || !flow.isActiveAndEnabled || now - stateAt < .3) return;
                if (flow.GetComponent<NodleihiOpeningVideo>() is { IsPlaying: true }) return;
                if (now >= nextProgressAt)
                {
                    nextProgressAt = now + 10;
                    File.WriteAllText(ActiveReport, "RUNNING " + Progress(now) + "\n");
                }
                switch (state)
                {
                    case 0:
                        Require(AppBootstrap.Instance != null, "Bootstrap configured the app session");
                        AppBootstrap.Instance.InputMode = MotionInputMode.Keyboard; // development input through the same router path
                        Require(flow.pages.Length == 9 && flow.pages.All(p => p), "9 screen references valid");
                        Require(flow.stages && flow.stages.Count >= 1 && flow.stages.At(0).sceneName == "Stage01_River", "stage catalog maps the river to Stage01_River");
                        Require(flow.characters.Length == 8 && flow.characters.All(c => c && c.rowerPrefab && c.modelPrefab), "8 character definitions with riding and preview models");
                        Require(Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsSortMode.None).Length == 1, "one EventSystem");
                        Require(flow.Current == NodleihiPage.Title, "starts on the title");
                        Click(NodleihiPage.Title, "Start"); Next(); break;
                    case 1:
                        Require(flow.Current == NodleihiPage.Character, "game start goes directly to character selection without login");
                        Require(!flow.pages[(int)NodleihiPage.Login].activeSelf, "legacy login page stays hidden");
                        Require(!flow.optionsPanel.GetComponentsInChildren<Button>(true).Any(b => b.name == "Logout" && b.gameObject.activeSelf), "settings has no logout action");
                        flow.Navigate(NodleihiPage.Login);
                        Require(flow.Current == NodleihiPage.Character, "legacy login navigation redirects to character selection");
                        Next(); break;
                    case 2:
                        if (flow.Current != NodleihiPage.Character) return;
                        Require(flow.IsOffline, "account-free match uses local content");
                        Require(!flow.Find<Button>(NodleihiPage.Character, "Map").interactable, "map locked before picks");
                        int[] choices = { 1, 0, 3, 5 };
                        foreach (int c in choices) Click(NodleihiPage.Character, "Card" + c);
                        Require(flow.Session.Count == 4 && flow.Session.picks.SequenceEqual(choices), "four unique players confirmed in MatchSession");
                        Click(NodleihiPage.Character, "Card" + choices[0]);
                        Require(flow.Session.Count == 3 && flow.Match.characterIds[0] == null && !flow.Find<Button>(NodleihiPage.Character,"Map").interactable, "clicking a selected thumbnail clears its player and locks map navigation");
                        Click(NodleihiPage.Character, "Card" + choices[0]);
                        Require(flow.Session.picks.SequenceEqual(choices), "one click fills the cleared player again");
                        Require(flow.Match.characterIds.All(id => !string.IsNullOrEmpty(id)) && flow.Match.characterIds[0] == flow.characters[1].characterId, "character ids come from the explicit definitions");
                        Click(NodleihiPage.Character, "Map");
                        Require(flow.IsCharacterMapTransitioning, "character-to-map reveal starts");
                        flow.TickCharacterMapTransition(2);
                        Require(flow.Current == NodleihiPage.Map, "map page");
                        Click(NodleihiPage.Map, "River");
                        var mapPresentation = flow.pages[(int)NodleihiPage.Map].GetComponent<Noddsay.Nodleihi.MapSelection.MapSelectionPresentation>();
                        if (mapPresentation) mapPresentation.Tick(2);
                        Click(NodleihiPage.Map, "Begin");
                        // Tutorial navigation must not activate a stage or its input rig.
                        Click(NodleihiPage.Tutorial, "Next"); Click(NodleihiPage.Tutorial, "Previous");
                        Require(flow.Session.tutorialStep == 0, "tutorial navigation keeps camera preparation deferred");
                        Next(); break;
                    case 3:
                        if (flow.Current != NodleihiPage.Tutorial) return;
                        Require(!flow.StageReady && !flow.river.IsLoaded && !flow.river.IsLoading, "tutorial does not load the stage or input rig");
                        Require(Object.FindObjectsByType<CameraMotionSource>(FindObjectsSortMode.None).All(camera => !camera.isActiveAndEnabled), "tutorial has no active camera recognition");
                        Require(Object.FindObjectsByType<Noddsay.UI.VisionInputHud>(FindObjectsSortMode.None).All(hud => !hud.isActiveAndEnabled), "tutorial has no debug camera panels");
                        Require(flow.Session.tutorialStep == tutorialStep, "tutorial step " + tutorialStep);
                        Next(); break;
                    case 4:
                        Require(flow.tutorialPresentation.next.interactable, "tutorial step " + tutorialStep + " advances without player validation");
                        Click(NodleihiPage.Tutorial, "Next"); tutorialStep++;
                        state = tutorialStep < NodleihiFlow.MotionCodes.Length ? 3 : 5; stateAt = now; break;
                    case 5:
                        if (flow.Current != NodleihiPage.Camera || !flow.StageReady) return;
                        Require(Stage != null && Stage.IsComplete, "stage root with boats, cameras and input rig connected");
                        Require(StageLightingRestored(), "additive stage keeps its authored daylight after camera rendering");
                        Require(Stage.IsKeyboardInput && Fake != null && Fake.isActiveAndEnabled && (Stage.CameraSource == null || !Stage.CameraSource.enabled), "keyboard source selected; camera module stays off (one webcam owner)");
                        Require(Stage.Race.State == RaceState.Holding && Stage.Boat(0).Body.isKinematic && Stage.Boat(1).Body.isKinematic, "rafts held during preparation");
                        Require(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(a => a.isActiveAndEnabled) == 1, "one active AudioListener with the stage up");
                        for (int team = 0; team < 2; team++)
                        {
                            var crew = Stage.Boat(team).GetComponent<RaftCrew>();
                            for (int side = 0; side < 2; side++)
                            {
                                int player = team * 2 + side;
                                Require(crew.CharacterPrefab(side) == flow.characters[flow.Session.picks[player]].rowerPrefab, "player " + (player + 1) + " selection seated on the raft");
                                Require(crew.Seat(side).HasPaddleGrip, "player " + (player + 1) + " hands bound to the oar");
                            }
                        }
                        Require(!flow.CameraDocked && flow.CameraDockProgress == 0, "camera check opens in the large four-player view");
                        Require(!flow.Find<Button>(NodleihiPage.Camera, "StartRace").interactable, "race waits for the ready poses");
                        Click(NodleihiPage.Camera, "CheckPractice"); // CircleO through the fake source for all four
                        Next(); break;
                    case 6:
                        if (flow.Current != NodleihiPage.Camera) return;
                        if (!flow.CameraDocked) return;
                        Require(flow.CameraDocked && flow.CameraDockProgress == 1, "camera panels dock before the race can start");
                        Require(flow.RaceIntro && flow.RaceIntro.IsReady, "orbit and split finish before the automatic countdown");
                        Fake.Input.SetTracking(2, TrackingState.Lost);
                        Next(); break;
                    case 7:
                        if (flow.Current != NodleihiPage.Race) return;
                        Require(!flow.Router.IsRecognized(flow.Router.Player(1)), "completed verification starts the race despite tracking loss during countdown");
                        Fake.Input.SetTracking(2, TrackingState.Tracked);
                        Require(flow.RaceRunning && Stage.Race.State == RaceState.Racing, "countdown starts the shared race clock");
                        Require(Mathf.Abs(Stage.Camera(0).rect.width - .5f) < .01f && Mathf.Abs(Stage.Camera(1).rect.x - .5f) < .01f, "50:50 split cameras");
                        Require(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.isActiveAndEnabled && c.targetTexture == null) == 2, "exactly two screen cameras during the race");
                        Require(Stage.Boat(0).Body.isKinematic == false && Stage.Boat(1).Body.isKinematic == false, "race physics released on both rafts");
                        Require(Stage.Driver.StrokesEnabled, "driver gate open for the race");
                        Require(!Stage.Race.HasAppliedStroke, "new race has no accepted stroke, including after retry");
                        var initialRanks = flow.pages[(int)NodleihiPage.Race].GetComponentsInChildren<RaceRankView>(true);
                        Require(initialRanks.Length == MatchSession.TeamCount && initialRanks.All(v => v.gameObject.activeSelf == !flow.revealHudAfterFirstStroke), "rank visibility follows the configured pre-stroke policy");
                        for (int team = 0; team < MatchSession.TeamCount; team++)
                            for (int slot = 0; slot < RaceItems.MaximumHeld; slot++)
                                Require(flow.Find<Button>(NodleihiPage.Race, "Item" + team + "_" + slot).gameObject.activeSelf == !flow.revealHudAfterFirstStroke, "item slot follows the pre-stroke policy: " + team + "/" + slot);
                        for (int t = 0; t < 2; t++) startProgress[t] = Stage.Boat(t).Progress;
                        raceStartedAt = Time.time; nextStroke = Time.time; strokeIndex = 0; lossChecked = false; cycles = 0;
                        Require(Stage.Items != null, "stage root references the item effects");
                        TrackItems(Stage.Items); nextItemUse[0] = nextItemUse[1] = Time.time + 2f;
                        Next(); break;
                    case 8:
                        if (flow.Current == NodleihiPage.Result) { Next(); break; }
                        if (flow.Current != NodleihiPage.Race) throw new InvalidOperationException("race left for " + flow.Current);
                        DriveRace();
                        if (!lossChecked && Time.time - raceStartedAt > 6f)
                        {
                            var ranks = flow.pages[(int)NodleihiPage.Race].GetComponentsInChildren<RaceRankView>(true);
                            Require(Stage.Race.HasAppliedStroke && ranks.All(v => v.gameObject.activeSelf), "accepted rowing reveals both team ranks");
                            for (int team = 0; team < MatchSession.TeamCount; team++)
                                for (int slot = 0; slot < RaceItems.MaximumHeld; slot++)
                                    Require(flow.Find<Button>(NodleihiPage.Race, "Item" + team + "_" + slot).gameObject.activeSelf, "accepted rowing reveals item slot: " + team + "/" + slot);
                            foreach (var rank in ranks)
                            {
                                var text = rank.Label;
                                float size = flow.rankStyle.numberSize * (rank.Rank == 2 ? flow.rankStyle.secondPlaceNumberScale : 1f);
                                Require(Mathf.Abs(text.textInfo.characterInfo[0].pointSize - size) < .01f
                                    && Mathf.Abs(text.textInfo.characterInfo[1].pointSize - flow.rankStyle.numberSize * flow.rankStyle.suffixScale) < .01f, "rank number scaling keeps suffix size: team " + rank.name);
                                var effect = rank.GetComponentInChildren<RaceRankSparkles>(true);
                                Require(effect && effect.enabled == (rank.Rank == 1 && flow.rankStyle.sparklesEnabled && flow.rankStyle.sparkleCount > 0), "outer sparkles belong only to first place: team " + rank.name);
                            }
                            var router = Stage.Router;
                            Fake.Input.SetTracking(3, TrackingState.Lost);
                            Check(!router.IsRecognized(router.Player(2)) && router.DisplayedInput(router.Player(2)) == AppliedInput.None && flow.RaceRunning, "tracking loss releases that player's input without pausing the race");
                            Fake.Input.SetTracking(3, TrackingState.Tracked);
                            lossChecked = true;
                        }
                        if (preparationOnly && lossChecked)
                        {
                            Require(Stage.Boat(0).Progress > startProgress[0] && Stage.Boat(1).Progress > startProgress[1], "both boats move after the intro releases input");
                            Require(Stage.Crocodile != null && Stage.Crocodile.State(0) == CrocodileTeamState.Idle && Stage.Crocodile.State(1) == CrocodileTeamState.Idle,
                                "crocodile challenges remain idle during preparation and initial rowing");
                            Require(flow.pages[(int)NodleihiPage.Race].GetComponentsInChildren<RaceComboView>(true).Length == Stage.TeamCount, "develop combo HUD retained after automatic start");
                            Finish(null);
                        }
                        return;
                    case 9:
                        if (now - stateAt < 1) return;
                        var race = Stage.Race;
                        Require(race.State == RaceState.Finished, "race session finished");
                        var albums = flow.pages[(int)NodleihiPage.Result].GetComponentsInChildren<ResultTeamMediaView>(true);
                        Require(albums.Length == 2 && albums.Select(a => a.teamIndex).OrderBy(i => i).SequenceEqual(new[] { 0, 1 }), "result has an independent album for each team");
                        Require(albums.All(a => a.picture && a.page && a.empty && a.previous && a.next && a.save), "result album media and control references are bound");
                        Require(StageLightingRestored(), "cave camera rendering restores the stage daylight");
                        Require(flow.Match.winnerTeam == race.Winner && flow.Match.finishTimes[0] == race.FinishTime(0) && flow.Match.finishTimes[1] == race.FinishTime(1), "result screen reads the race session's winner and times");
                        Check(race.Winner >= 0 && race.FinishTime(race.Winner) > 10f, "a team finished the course (winner " + race.Winner + ", " + race.FinishTime(race.Winner).ToString("0.0") + "s)");
                        Check(Stage.Boat(0).Progress > startProgress[0] + .2f && Stage.Boat(1).Progress > startProgress[1] + .2f, "both rafts moved through the course on fake strokes (progress " + Stage.Boat(0).Progress.ToString("0.00") + " / " + Stage.Boat(1).Progress.ToString("0.00") + ")");
                        Check(bowsSeen > 0, "low-log bow passages were requested and answered through the router (" + bowsSeen + ")");
                        Check(pickupsSeen > 0, "mystery boxes were collected into the real inventories (" + pickupsSeen + ")");
                        Check(Stage.Feed.Current ? flow.PhotoCount > 0 : flow.PhotoCount == 0,
                            "player photos require a shared webcam preview; no scene-camera fallback (" + flow.PhotoCount + ")");
                        var croc = Stage.Crocodile;
                        Check(croc != null, "stage root references the crocodile obstacle");
                        if (croc != null)
                        {
                            int rounds = round + 1;
                            Check(crocHoldsSeen >= 2 * rounds && crocEscapesSeen >= 2 * rounds, "both teams were caught by the crocodile and clapped free every round (holds " + crocHoldsSeen + ", escapes " + crocEscapesSeen + ")");
                            Check(crocClapsSeen >= 2 * croc.Required * rounds, "CrocClap requests were answered per seat through the router (" + crocClapsSeen + " accepted)");
                            Check(crocMaxHeldDrift < 1.5f, "held rafts stayed in the jaws while fake strokes kept coming (max drift " + crocMaxHeldDrift.ToString("0.00") + "m)");
                            Check(crocCrossInterference == 0, "one team's escape left the other team's hold untouched");
                            Check(crocHoldMismatches == 0, "the boat hold followed the challenge state exactly");
                            Check(crocHudMisses == 0, "the shared HUD kept the crocodile notice up for a held team");
                            Check(Object.FindObjectsByType<CrocodileEncounter>(FindObjectsSortMode.None).Length == 1 && Object.FindObjectsByType<CrocodilePresenter>(FindObjectsSortMode.None).Length == 1, "one shared crocodile model in the stage");
                            Check(!Stage.Boat(0).IsCrocodileHeld && !Stage.Boat(1).IsCrocodileHeld && croc.State(0) != CrocodileTeamState.Held && croc.State(1) != CrocodileTeamState.Held, "no raft is held once the race is over");
                        }
                        Check(itemUsesSeen > 0, "items were spent through the HUD slots and applied by the stage (" + itemUsesSeen + " uses, " + itemStrikesSeen + " hits)");
                        Check(itemConsumeMismatches == 0, "every accepted use removed exactly one item from that team's inventory");
                        Check(itemHintFrames > 0, "a pickup shows the use-motion (EAGLE) hint (" + itemHintFrames + " frames)");
                        Check(useGuideLeaks == 0, "the Eagle guide only appears as the pickup hint; the use motion is standing (" + useGuideLeaks + " leaks)");
                        Check(itemIconFrames > 0 && itemIconMisses == 0, "held items show their icons in the HUD slots (" + itemIconFrames + " frames, " + itemIconMisses + " misses)");
                        Check(itemLightningSeen == 0 || itemCountersSeen > 0, "lightning hits were defended through the router (" + itemCountersSeen + " of " + itemLightningSeen + ")");
                        Check(Stage.Items != null && !Stage.Items.IsLightningStruck(0) && !Stage.Items.IsLightningStruck(1), "no team stays struck once the race is over");
                        Check(!Stage.Boat(0).IsWingsGranted && !Stage.Boat(1).IsWingsGranted && !Stage.Boat(0).IsDazed && !Stage.Boat(1).IsDazed, "wings and item stuns are cleared at the finish");
                        var stageObj = Object.FindObjectsByType<NodleihiVictoryStage>(FindObjectsSortMode.None).FirstOrDefault(v => v.isActiveAndEnabled);
                        Check(race.Winner < 0 || (stageObj && stageObj.WinnerTeam == race.Winner && stageObj.DancerCount == 2), "victory presentation shows the winning pair");
                        Require(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(a => a.isActiveAndEnabled) == 1, "still one AudioListener at the result");
                        round++;
                        if (round < Rounds) { Click(NodleihiPage.Result, "Retry"); Next(); }
                        else { Click(NodleihiPage.Result, "Home"); state = 11; stateAt = now; }
                        break;
                    case 10:
                        if (flow.Current != NodleihiPage.Camera || !flow.StageReady) return;
                        Require(flow.Session.Count == 4, "retry keeps the four picks");
                        Require(Stage.Race.State == RaceState.Holding && Stage.Race.Elapsed == 0f && Stage.Race.FinishTime(0) < 0f, "retry starts a fresh race session");
                        Require(Stage.Inventory(0).Count == 0 && Stage.Inventory(1).Count == 0 && !Stage.Inventory(0).IsRouletteRolling, "inventories are empty after a retry");
                        Require(Object.FindObjectsByType<ItemPickupZone>(FindObjectsSortMode.None).All(z => !z.IsClaimed), "item gates are unclaimed after a retry");
                        Require(Stage.Crocodile != null && Stage.Crocodile.State(0) == CrocodileTeamState.Idle && Stage.Crocodile.State(1) == CrocodileTeamState.Idle && !Stage.Crocodile.IsSurfaced
                            && !Stage.Boat(0).IsCrocodileHeld && !Stage.Boat(1).IsCrocodileHeld, "crocodile is hidden and idle after a retry");
                        Require(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(a => a.isActiveAndEnabled) == 1 && Object.FindObjectsByType<RaceStageRoot>(FindObjectsSortMode.None).Length == 1, "retry reloads one stage without duplicates");
                        Click(NodleihiPage.Camera, "CheckPractice");
                        state = 6; stateAt = now; break;
                    case 11:
                        Require(flow.Current == NodleihiPage.Character && flow.Session.Count == 4, "'선택으로' returns to character select with the picks kept");
                        Require(flow.PhotoCount == 0, "leaving the result clears the temporary photos");
                        if (flow.river.IsLoaded || flow.river.IsLoading) return;
                        Require(Object.FindObjectsByType<RaceStageRoot>(FindObjectsSortMode.None).Length == 0, "stage unloaded after leaving the match");
                        Require(Vector4.Distance(RenderSettings.ambientSkyColor, expectedHomeAmbient) < .001f, "unloading the stage restores menu ambient light");
                        flow.Navigate(NodleihiPage.Title);
                        Require(flow.Current == NodleihiPage.Title, "back on the title");
                        Finish(null); break;
                }
            }
            catch (Exception e) { Finish(e.ToString()); }
        }

        /// <summary>Test-only autopilot: strokes go in through the fake source (slot by oar side), bows answer the passage requests.</summary>
        private static void DriveRace()
        {
            var fake = Fake; var router = Stage.Router; var passage = Stage.Passage;
            for (int team = 0; team < 2; team++)
            {
                var boat = Stage.Boat(team);
                if (boat.HasFinished) continue;
                var inventory = Stage.Inventory(team);
                if (inventory != null && inventory.LastAwardedAt > raceStartedAt && inventory.LastAwardedAt > lastLog) pickupsSeen++;
                ProbeItemHud(team, inventory);
                if (Stage.Crocodile != null && DriveCrocodile(Stage.Crocodile, team, boat)) continue; // in the jaws: claps answer the requests, rowing must be ignored
                if (DriveItems(team, boat, inventory)) continue; // struck by lightning: the defence answers the team request, rowing is refused
                if (passage != null && passage.IsPassing(team))
                {
                    for (int seat = 0; seat < 2; seat++)
                        if (!passage.BowConfirmed(team, seat) && fake.Input.DetectGesture(team * 2 + seat + 1, MotionCode.Bow) > 0) bowsSeen++;
                    continue; // the passage carries the raft; rowing is suppressed by the request
                }
                if (flow.Current == NodleihiPage.Race && Stage.Race.IsEscapePromptActive(team))
                {
                    fake.Input.DetectGesture(team * 2 + 1, MotionCode.EscapeX); fake.Input.DetectGesture(team * 2 + 2, MotionCode.EscapeX);
                    continue;
                }
                if (Time.time < nextStroke) continue;
                float distance = TropicalRiverCourse.Project(boat.Body.position).Distance;
                Vector3 direction = TropicalRiverCourse.CenterAtDistance(distance + 12f) - boat.Body.position; direction.y = 0;
                Vector3 forward = Vector3.ProjectOnPlane(boat.transform.forward, Vector3.up);
                float error = Vector3.SignedAngle(forward, direction, Vector3.up) - boat.Body.angularVelocity.y * Mathf.Rad2Deg * .7f;
                int side = Mathf.Abs(error) > 3 ? (error > 0 ? 0 : 1) : (strokeIndex & 1);
                fake.Input.Stroke(team * 2 + side + 1, StrokeDirection.Forward);
            }
            if (Time.time >= nextStroke) { nextStroke = Time.time + .26f; strokeIndex++; }
            lastLog = Time.time;
        }

        /// <summary>
        /// Crocodile autopilot and probe: while a team is held it keeps sending forward strokes (which must do nothing) and answers each
        /// seat's pending CrocClap request through the fake source with a human-ish cadence; it records holds, escapes, drift, HUD text
        /// and whether the other team's state changed in the frame a team escaped. Returns true while the team is held.
        /// </summary>
        private static bool DriveCrocodile(CrocodileEncounter croc, int team, KeyboardRowingBoat boat)
        {
            if (croc != trackedCrocodile)
            {
                trackedCrocodile = croc;
                for (int t = 0; t < 2; t++) { crocPrevState[t] = croc.State(t); crocHeldFrames[t] = 0; nextClap[t] = 0f; }
            }
            var current = croc.State(team);
            float distance = TropicalRiverCourse.Project(boat.Body.position).Distance;
            if (current != crocPrevState[team])
            {
                int other = 1 - team;
                if (current == CrocodileTeamState.Held) { crocHoldsSeen++; crocHeldAt[team] = distance; crocHeldFrames[team] = 0; }
                else if (crocPrevState[team] == CrocodileTeamState.Held)
                {
                    crocEscapesSeen++;
                    crocMaxHeldDrift = Mathf.Max(crocMaxHeldDrift, Mathf.Abs(distance - crocHeldAt[team]));
                    if (boat.IsCrocodileHeld) crocHoldMismatches++;
                    if (crocPrevState[other] == CrocodileTeamState.Held && croc.State(other) != CrocodileTeamState.Held) crocCrossInterference++;
                }
                crocPrevState[team] = current;
            }
            if (current != CrocodileTeamState.Held) return false;
            crocHeldFrames[team]++;
            if (!boat.IsCrocodileHeld) crocHoldMismatches++;
            if (crocHeldFrames[team] > 3 && flow.Current == NodleihiPage.Race && !flow.Find<TMPro.TMP_Text>(NodleihiPage.Race, "Callout" + team).text.Contains("악어")) crocHudMisses++;
            Fake.Input.Stroke(team * 2 + 1, StrokeDirection.Forward);
            if (Time.time >= nextClap[team])
                for (int seat = 0; seat < 2; seat++)
                    if (croc.PendingRequest(team, seat) > 0 && Fake.Input.DetectGesture(team * 2 + seat + 1, MotionCode.CrocClap) > 0) { crocClapsSeen++; nextClap[team] = Time.time + .45f; break; }
            return true;
        }

        /// <summary>Item HUD probe: the pickup hint of the guide overlay (the only Eagle guide since the use motion is standing), and the slot icon of a held item.</summary>
        private static void ProbeItemHud(int team, ItemInventory inventory)
        {
            if (inventory == null || flow.Current != NodleihiPage.Race) return;
            var guide = flow.raceMotionGuide && team < flow.raceMotionGuide.teams.Length ? flow.raceMotionGuide.teams[team] : null;
            bool eagle = guide && guide.HasPrompt && guide.Motion == MotionCode.Eagle;
            float sinceAward = Time.time - inventory.LastAwardedAt;
            var items = Stage.Items;
            bool hint = flow.raceMotionGuide && flow.raceMotionGuide.IsShowingItemHint(team);
            if (eagle && hint && inventory.LastAwardedAt > raceStartedAt) itemHintFrames++;
            if (eagle && !hint) useGuideLeaks++; // S15P31A206-250: nothing requests the use motion, so an Eagle guide is the pickup hint or a leak
            if (inventory.Count == 0) return;
            var icon = flow.Find<Button>(NodleihiPage.Race, "Item" + team + "_0").transform.Find("Icon");
            var image = icon ? icon.GetComponent<UnityEngine.UI.Image>() : null;
            if (image && image.enabled && image.sprite != null) itemIconFrames++;
            else if (sinceAward >= .2f) itemIconMisses++; // the HUD may refresh a frame after the award
        }

        /// <summary>Item autopilot: spends a held item through the real HUD slot, answers a lightning defence with the one team motion that hit asked for.</summary>
        private static bool DriveItems(int team, KeyboardRowingBoat boat, ItemInventory inventory)
        {
            var items = Stage.Items;
            if (items == null) return false;
            if (boat.IsWingsActive && boat.Speed > 3f) wingsMovingFrames++;
            if (items.IsLightningStruck(team))
            {
                if (items.LightningRequest(team) > 0 && Time.time >= nextItemUse[team])
                {
                    var code = items.LightningDefenceCode(team); // only the one motion this hit asked for defends
                    Fake.Input.DetectGesture(team * 2 + 1, code); Fake.Input.DetectGesture(team * 2 + 2, code);
                    nextItemUse[team] = Time.time + .45f;
                }
                Fake.Input.Stroke(team * 2 + 1, StrokeDirection.Forward); // must be refused while stunned
                return true;
            }
            if (inventory == null || inventory.Count == 0 || inventory.IsRouletteRolling || Time.time < nextItemUse[team] || flow.Current != NodleihiPage.Race) return false;
            var slot = flow.Find<Button>(NodleihiPage.Race, "Item" + team + "_0");
            if (!slot.gameObject.activeInHierarchy || !slot.interactable) return false;
            countBeforeUse[team] = inventory.Count;
            slot.onClick.Invoke();
            nextItemUse[team] = Time.time + 1.5f;
            return false;
        }

        private static void TrackItems(RaceItemEffects items)
        {
            if (trackedItems != null) { trackedItems.Used -= OnItemUsed; trackedItems.Struck -= OnItemStruck; trackedItems.Countered -= OnItemCountered; }
            trackedItems = items;
            if (trackedItems != null) { trackedItems.Used += OnItemUsed; trackedItems.Struck += OnItemStruck; trackedItems.Countered += OnItemCountered; }
        }
        private static void OnItemUsed(int team, RaceItemType item)
        {
            itemUsesSeen++;
            var inventory = Stage ? Stage.Inventory(team) : null;
            if (inventory == null || inventory.Count != countBeforeUse[team] - 1) itemConsumeMismatches++;
        }
        private static void OnItemStruck(int team, RaceItemType item) { itemStrikesSeen++; if (item == RaceItemType.LightningArrow) itemLightningSeen++; }
        private static void OnItemCountered(int team) => itemCountersSeen++;

        private static string Progress(double now) => "state=" + state + " round=" + (round + 1)
            + " gameSeconds=" + (state == 8 ? Time.time - raceStartedAt : 0f).ToString("F1")
            + " editorSeconds=" + (now - stateAt).ToString("F1")
            + (flow && Stage ? " progress=" + Stage.Boat(0).Progress.ToString("F2") + "/" + Stage.Boat(1).Progress.ToString("F2") : "")
            + (flow && Stage && Stage.Crocodile ? " croc=" + Stage.Crocodile.State(0) + "/" + Stage.Crocodile.State(1) + " claps=" + crocClapsSeen : "")
            + " items=" + itemUsesSeen + "/" + itemStrikesSeen + "/" + itemCountersSeen;

        private static void Finish(string error)
        {
            active = false; EditorApplication.update -= Tick;
            Application.logMessageReceived -= RecordRuntimeError;
            SceneManager.activeSceneChanged -= CaptureStageLighting;
            Directory.CreateDirectory(Path.GetDirectoryName(ActiveReport));
            var sb = new System.Text.StringBuilder();
            sb.AppendLine((error == null && failed.Count == 0 ? "PASS" : "FAIL") + (preparationOnly ? " frontend preparation smoke" : " frontend flow smoke") + " · rounds=" + round + " passed=" + passed.Count + " failed=" + failed.Count);
            foreach (var p in passed) sb.AppendLine("PASS " + p);
            foreach (var f in failed) sb.AppendLine("FAIL " + f);
            if (error != null) sb.AppendLine("ERROR " + error);
            File.WriteAllText(ActiveReport, sb.ToString());
            if (error == null && failed.Count == 0) Debug.Log("[FlowSmoke] passed: " + passed.Count + " checks over " + round + " rounds"); else Debug.LogError("[FlowSmoke] failed: " + (error ?? failed.Count + " checks"));
            TrackItems(null);
            bool exit = SessionState.GetBool(ExitKey, false);
            SessionState.EraseBool(ExitKey);
            if (exit) EditorApplication.Exit(error == null && failed.Count == 0 ? 0 : 1);
            else EditorApplication.isPlaying = false;
        }
    }
}
