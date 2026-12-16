using System;
using System.Collections;
using System.IO;
using System.Linq;
using Noddsay.Core;
using Noddsay.Gameplay;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Editor Play routing for registered maps, shared product HUD and explicit stand-alone inspections.</summary>
    [InitializeOnLoad]
    public static class StagePlaytestLauncher
    {
        private const string Menu = "noddsay/Playtest/Play Current Stage + HUD (Keyboard)";
        private const string PendingKey = "Noddsay.StagePlaytest.Pending";
        private const string RestoreKey = "Noddsay.StagePlaytest.Restore";
        private const string PreviousStartKey = "Noddsay.StagePlaytest.PreviousStart";
        private const string StageKey = "Noddsay.StagePlaytest.StageGuid";
        private const string StandaloneKey = "Noddsay.StagePlaytest.Standalone";
        public const string Report = "Artifacts/Frontend195/stage-playtest.txt";
        private static double startedAt;
        private static bool preparing;
        private static NodleihiFlow flow;

        static StagePlaytestLauncher()
        {
            EditorApplication.playModeStateChanged += PlayModeChanged;
            EditorApplication.quitting += Restore;
        }

        [MenuItem(Menu)]
        public static void Run() => RunScene(SceneManager.GetActiveScene().path);

        [MenuItem(Menu, true)]
        private static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode
            && !EditorApplication.isCompiling && RaceStageRoot.FindIn(SceneManager.GetActiveScene()) != null;

        /// <summary>Also used by editor automation; the scene must have an explicit StageDefinition.</summary>
        public static void RunScene(string scenePath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            var definitions = RegisteredStages(scenePath);
            if (definitions.Length != 1) throw new InvalidOperationException("카탈로그에 등록된 맵 정의가 하나여야 합니다: " + scenePath);
            string definitionPath = AssetDatabase.GetAssetPath(definitions[0]);
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("맵의 변경 내용을 저장한 후 다시 실행하세요.");
            if (SceneManager.GetActiveScene().path != scenePath) EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // Opening another scene can unload the catalog's previously loaded definition asset.
            var definition = AssetDatabase.LoadAssetAtPath<StageDefinition>(definitionPath);
            if (!definition) throw new InvalidOperationException("맵 정의를 다시 불러올 수 없습니다: " + definitionPath);
            PrepareLaunch(definition);
            try { EditorApplication.EnterPlaymode(); }
            catch { Restore(); throw; }
        }

        private static StageDefinition[] RegisteredStages(string scenePath)
        {
            if (string.IsNullOrEmpty(scenePath)) return Array.Empty<StageDefinition>();
            return AssetDatabase.FindAssets("t:StageCatalog")
                .Select(g => AssetDatabase.LoadAssetAtPath<StageCatalog>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(c => c && c.Stages != null).SelectMany(c => c.Stages)
                .Where(d => d && d.scenePath == scenePath).Distinct().ToArray();
        }

        private static SceneAsset EntryScene()
        {
            var entry = EditorBuildSettings.scenes.FirstOrDefault(s => s.enabled);
            var asset = entry != null ? AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.path) : null;
            if (!asset) throw new InvalidOperationException("Build Settings의 첫 활성 씬에 앱 진입 씬을 등록하세요.");
            return asset;
        }

        private static void PrepareLaunch(StageDefinition definition)
        {
            var entry = EntryScene();
            if (definition.scenePath == AssetDatabase.GetAssetPath(entry))
                throw new InvalidOperationException("앱 진입 씬을 맵 카탈로그에 등록할 수 없습니다.");
            SessionState.SetString(PreviousStartKey, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetString(StageKey, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(definition)));
            SessionState.SetBool(RestoreKey, true);
            SessionState.SetBool(PendingKey, true);
            EditorSceneManager.playModeStartScene = entry;
            WriteReport("STARTING " + definition.scenePath);
        }

        private static void PrepareNativePlay()
        {
            if (SessionState.GetBool(StandaloneKey, false))
            { SessionState.EraseBool(StandaloneKey); return; } // explicit physics/visual test owns this run
            if (SessionState.GetBool(PendingKey, false)) return; // explicit playtest menu already prepared it
            string path = SceneManager.GetActiveScene().path;
            var entry = EditorBuildSettings.scenes.FirstOrDefault(s => s.enabled);
            if (entry != null && path == entry.path) return; // normal Bootstrap flow
            var definitions = RegisteredStages(path);
            if (definitions.Length == 0) return; // UI and stand-alone sandbox scenes retain normal Play
            try
            {
                if (definitions.Length != 1) throw new InvalidOperationException("동일한 맵 씬을 가리키는 정의가 여러 개입니다: " + path);
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) { EditorApplication.isPlaying = false; return; }
                for (int i = 0; i < SceneManager.sceneCount; i++)
                    if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("맵 변경 내용을 저장한 후 Play를 누르세요.");
                PrepareLaunch(definitions[0]);
            }
            catch (Exception e)
            {
                EditorApplication.isPlaying = false;
                Restore();
                Debug.LogError("[Playtest] " + e.Message);
            }
        }

        private static void PlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) PrepareNativePlay();
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PendingKey, false))
            {
                preparing = false; flow = null; startedAt = EditorApplication.timeSinceStartup;
                EditorApplication.update -= Tick;
                EditorApplication.update += Tick;
            }
            if (change == PlayModeStateChange.EnteredEditMode) Restore();
        }

        private static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup - startedAt > 90) throw new TimeoutException("Stage playtest preparation timed out.");
                if (!AppBootstrap.Instance) return;
                AppBootstrap.Instance.InputMode = MotionInputMode.Keyboard;
                if (!flow) flow = Object.FindFirstObjectByType<NodleihiFlow>();
                if (!flow || flow.Service == null) return;
                if (!preparing)
                {
                    var stage = AssetDatabase.LoadAssetAtPath<StageDefinition>(AssetDatabase.GUIDToAssetPath(SessionState.GetString(StageKey, "")));
                    if (!stage) throw new InvalidOperationException("Stage definition was removed.");
                    preparing = true;
                    flow.StartCoroutine(flow.EnterEditorPlaytest(stage));
                }
                if (!string.IsNullOrEmpty(flow.EditorPlaytestError)) throw new InvalidOperationException(flow.EditorPlaytestError);
                if (!flow.RaceRunning || flow.Current != NodleihiPage.Race) return;
                SessionState.SetBool(PendingKey, false);
                EditorApplication.update -= Tick;
                WriteReport("READY " + flow.SelectedStage.scenePath + "\n" + flow.Stage.KeyboardSource.KeyboardSummary);
                Debug.Log("[Playtest] 실제 경기 + 공통 HUD 준비 완료. " + flow.Stage.KeyboardSource.KeyboardSummary);
                EditorApplication.ExecuteMenuItem("Window/General/Game");
            }
            catch (Exception e)
            {
                WriteReport("FAIL " + e);
                Debug.LogError("[Playtest] " + e.Message);
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
            }
        }

        private static void Restore()
        {
            EditorApplication.update -= Tick;
            SessionState.EraseBool(StandaloneKey);
            if (!SessionState.GetBool(RestoreKey, false)) return;
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SessionState.GetString(PreviousStartKey, ""));
            if (File.Exists(Report)) File.AppendAllText(Report, "RESTORED editor scene=" + SceneManager.GetActiveScene().path
                + " start scene=" + AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) + "\n");
            SessionState.EraseBool(PendingKey); SessionState.EraseBool(RestoreKey);
            SessionState.EraseString(PreviousStartKey); SessionState.EraseString(StageKey);
            flow = null;
        }

        [MenuItem("noddsay/Playtest/Play Current Scene Standalone")]
        public static void EnterStandalonePlaymode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            SessionState.SetBool(StandaloneKey, true);
            try { EditorApplication.EnterPlaymode(); }
            catch { SessionState.EraseBool(StandaloneKey); throw; }
        }

        [MenuItem("noddsay/Playtest/Play Current Scene Standalone", true)]
        private static bool CanRunStandalone() => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;

        private static void WriteReport(string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, text + "\n");
        }

        /// <summary>Checks that the editor hook leaves a normal app launch on its authored title page.</summary>
        public static string VerifyNormalEntry()
        {
            var frontend = Object.FindFirstObjectByType<NodleihiFlow>();
            if (!EditorApplication.isPlaying || !AppBootstrap.Instance || !frontend
                || frontend.Current != NodleihiPage.Title || frontend.RaceRunning
                || Object.FindObjectsByType<RaceStageRoot>(FindObjectsSortMode.None).Length != 0
                || SessionState.GetBool(PendingKey, false) || SessionState.GetBool(RestoreKey, false))
                throw new InvalidOperationException("Normal entry was redirected into a stage playtest.");
            return "PASS normal entry: authored title page, no stage, no playtest override";
        }

        /// <summary>Checks the other branch of the editor hook using a stand-alone, unregistered scene.</summary>
        public static string VerifyStandalone()
        {
            if (!EditorApplication.isPlaying || RegisteredStages(SceneManager.GetActiveScene().path).Length != 0
                || AppBootstrap.Instance || SceneManager.sceneCount != 1
                || SessionState.GetBool(PendingKey, false) || SessionState.GetBool(RestoreKey, false))
                throw new InvalidOperationException("Stand-alone scene was redirected into the product flow.");
            return "PASS stand-alone Play: " + SceneManager.GetActiveScene().path;
        }

        /// <summary>Focused integration check: the shortcut reaches real HUD/gameplay and fake strokes move both boats.</summary>
        public static void Verify()
        {
            if (!EditorApplication.isPlaying || !flow || !flow.RaceRunning) throw new InvalidOperationException("Start the stage playtest first.");
            flow.StartCoroutine(VerifyRoutine());
        }

        private static IEnumerator VerifyRoutine()
        {
            string error = null;
            Vector3[] positions = new Vector3[Noddsay.UI.Flow.MatchSession.TeamCount];
            try
            {
                if (!flow.IsOffline || !flow.Service.IsSimulation || !flow.KeyboardInput) throw new Exception("Playtest must use offline simulated input.");
                if (flow.Stage.gameObject.scene.path != flow.SelectedStage.scenePath) throw new Exception("Loaded map differs from the selected stage.");
                if (SceneManager.sceneCount != 3 || Object.FindObjectsByType<RaceStageRoot>(FindObjectsSortMode.None).Length != 1) throw new Exception("Duplicate or missing stage scenes.");
                if (Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(a => a.isActiveAndEnabled) != 1
                    || Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length != 1
                    || Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.isActiveAndEnabled && c.targetTexture == null) != 2) throw new Exception("Camera, listener or EventSystem ownership is invalid.");
                if (!flow.pages[(int)NodleihiPage.Race].activeInHierarchy || (flow.Stage.CameraSource && flow.Stage.CameraSource.enabled)) throw new Exception("HUD missing or webcam enabled.");
                for (int team = 0; team < positions.Length; team++)
                {
                    var boat = flow.Stage.Boat(team);
                    positions[team] = boat.Body.position;
                    int before = boat.LeftStrokes + boat.RightStrokes;
                    flow.Stage.KeyboardSource.Input.Stroke(team * 2 + 1);
                    flow.Stage.KeyboardSource.Input.Stroke(team * 2 + 2);
                    if (boat.LeftStrokes + boat.RightStrokes <= before) throw new Exception("Fake strokes did not reach team " + team);
                }
            }
            catch (Exception e) { error = e.Message; }
            if (error != null) { WriteReport("FAIL " + error); yield break; }
            yield return new WaitForSeconds(.5f);
            for (int team = 0; team < positions.Length; team++)
                if (Vector3.Distance(positions[team], flow.Stage.Boat(team).Body.position) < .01f) error = "Boat did not move: " + team;
            var timer = flow.pages[(int)NodleihiPage.Race].transform.Find("Timer/Value").GetComponent<TMP_Text>();
            if (timer.text != NodleihiSession.TimeText(flow.Race.Elapsed)) error = "HUD timer differs from race state.";
            WriteReport(error == null ? "PASS stage playtest: offline, shared HUD, selected map, one input path, two moving boats, one listener, one EventSystem.\n" + flow.SelectedStage.scenePath : "FAIL " + error);
            ScreenCapture.CaptureScreenshot("Artifacts/Frontend195/stage-playtest.png");
        }
    }
}
