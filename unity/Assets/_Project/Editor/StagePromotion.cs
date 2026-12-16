using System;
using System.IO;
using System.Linq;
using Noddsay.Core;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Nodleihi;
using Noddsay.Nodleihi.Editor;
using Noddsay.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>
    /// Product scene wiring that must stay explicit: the stage root of Stage01_River (boats, cameras, input rig,
    /// race session), the Frontend prefab's account/options controls and the build scenes (fixed three plus catalog stages). Every step is
    /// idempotent and only records what the saved scene already contains; nothing is found by name at runtime.
    /// </summary>
    public static class StagePromotion
    {
        public const string StageRootName = "Race | stage root";
        public const string FrontendScenePath = NodleihiSandboxBuilder.ScenePath;
        public const string StageScenePath = TropicalRiverSandboxBuilder.ScenePath;
        public const string BootstrapScenePath = ProjectSetup.BootstrapScene;
        private const string RulesPath = "Assets/_Project/Settings/GameRules.asset";
        public const string CrocodilePrefabPath = "Assets/_Project/Prefabs/Obstacles/CrocodileObstacle.prefab";

        [MenuItem("noddsay/Product/Wire Stage Root (open stage scene)")]
        public static void WireOpenStage()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != StageScenePath) throw new InvalidOperationException("Open " + StageScenePath + " in Edit mode first.");
            EnsureStageRoot(scene);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("noddsay/Product/Bake Frontend Controls (open Frontend)")]
        public static void BakeOpenFrontend()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != FrontendScenePath) throw new InvalidOperationException("Open " + FrontendScenePath + " in Edit mode first.");
            BakeFrontend(scene);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("noddsay/Product/Set Build Scenes (Bootstrap, Frontend, catalog stages)")]
        public static void EnsureBuildScenes()
        {
            // Every map in the stage catalog must stay loadable in a player build; the river keeps its place.
            var catalogScenes = AssetDatabase.FindAssets("t:StageCatalog")
                .Select(g => AssetDatabase.LoadAssetAtPath<StageCatalog>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(c => c && c.Stages != null).SelectMany(c => c.Stages)
                .Where(d => d && !string.IsNullOrEmpty(d.scenePath)).Select(d => d.scenePath);
            string[] paths = new[] { BootstrapScenePath, FrontendScenePath, StageScenePath }.Concat(catalogScenes).Distinct().ToArray();
            foreach (var path in paths) if (!File.Exists(path)) throw new FileNotFoundException(path);
            EditorBuildSettings.scenes = paths.Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("BUILD_SCENES_SET: " + string.Join(", ", paths));
        }

        /// <summary>Runs every wiring step on the saved scenes and reports; the automation runner calls this ("promote-scenes").</summary>
        public static string All()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new InvalidOperationException("Save or discard the open scene first.");
            var report = new System.Text.StringBuilder();
            var stage = EditorSceneManager.OpenScene(StageScenePath, OpenSceneMode.Single);
            report.AppendLine(EnsureStageRoot(stage));
            EditorSceneManager.SaveScene(stage);
            var frontend = EditorSceneManager.OpenScene(FrontendScenePath, OpenSceneMode.Single);
            report.AppendLine(BakeFrontend(frontend));
            EditorSceneManager.SaveScene(frontend);
            EnsureBuildScenes();
            report.AppendLine("build scenes: " + string.Join(", ", EditorBuildSettings.scenes.Select(s => Path.GetFileNameWithoutExtension(s.path))));
            EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);
            return report.ToString();
        }

        /// <summary>Creates or updates the explicit stage root from the saved active rig, rafts and cameras.</summary>
        public static string EnsureStageRoot(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            var driver = roots.SelectMany(o => o.GetComponentsInChildren<VisionTeamBoatDriver>(true)).Where(d => d.gameObject.activeInHierarchy).ToArray();
            if (driver.Length != 1) throw new InvalidOperationException("Expected one active VisionTeamBoatDriver in " + scene.path + ", found " + driver.Length);
            var rig = driver[0].gameObject;
            var router = rig.GetComponent<VisionInputRouter>() ?? throw new InvalidOperationException("Vision rig has no VisionInputRouter.");
            var view = rig.GetComponent<VisionRaceView>() ?? throw new InvalidOperationException("Vision rig has no VisionRaceView.");
            var boats = new[] { driver[0].BoatOf(0), driver[0].BoatOf(1) };
            if (boats.Any(b => b == null) || boats[0] == boats[1]) throw new InvalidOperationException("VisionTeamBoatDriver must reference two distinct team boats.");
            var cameras = new[] { view.CameraOf(0), view.CameraOf(1) };
            if (cameras.Any(c => c == null) || cameras[0] == cameras[1]) throw new InvalidOperationException("VisionRaceView must reference two distinct cameras.");
            var follows = cameras.Select(c => c.GetComponent<BoatFollowCamera>() ?? throw new InvalidOperationException(c.name + " has no BoatFollowCamera.")).ToArray();
            var rootGo = roots.Select(o => o.GetComponent<RaceStageRoot>()).FirstOrDefault(r => r != null)?.gameObject;
            if (rootGo == null)
            {
                rootGo = new GameObject(StageRootName);
                SceneManager.MoveGameObjectToScene(rootGo, scene);
                Undo.RegisterCreatedObjectUndo(rootGo, "Add stage root");
            }
            var root = rootGo.GetComponent<RaceStageRoot>() ?? Undo.AddComponent<RaceStageRoot>(rootGo);
            var race = rootGo.GetComponent<RaceSession>() ?? Undo.AddComponent<RaceSession>(rootGo);
            var items = rootGo.GetComponent<RaceItemEffects>() ?? Undo.AddComponent<RaceItemEffects>(rootGo);
            var crocodile = roots.SelectMany(o => o.GetComponentsInChildren<CrocodileEncounter>(true)).FirstOrDefault();
            root.Configure(boats, follows, router, driver[0], rig.GetComponent<VisionLowLogPassage>(), rig.GetComponent<VisionCameraFeed>(), view,
                rig.GetComponent<VisionInputHud>(), rig.GetComponent<FakeMotionSource>(), rig.GetComponent<CameraMotionSource>(), race, crocodile, items);
            var rules = AssetDatabase.LoadAssetAtPath<GameRules>(RulesPath);
            var so = new SerializedObject(race);
            so.FindProperty("stage").objectReferenceValue = root;
            so.FindProperty("rules").objectReferenceValue = rules;
            so.ApplyModifiedPropertiesWithoutUndo();
            var iso = new SerializedObject(items);
            iso.FindProperty("stage").objectReferenceValue = root;
            iso.FindProperty("rules").objectReferenceValue = rules;
            iso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(items);
            if (crocodile != null)
            {
                var cso = new SerializedObject(crocodile);
                cso.FindProperty("stage").objectReferenceValue = root;
                cso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(crocodile);
            }
            EditorUtility.SetDirty(root); EditorUtility.SetDirty(race);
            EditorSceneManager.MarkSceneDirty(scene);
            string camera = rig.GetComponent<CameraMotionSource>() ? "camera module present" : "no camera module component";
            string croc = crocodile ? "crocodile@" + crocodile.RouteDistance.ToString("0.0") + "m" : "no crocodile";
            return "STAGE_ROOT_READY " + scene.path + ": boats=" + boats[0].name + " | " + boats[1].name + "; cameras=" + cameras[0].name + " | " + cameras[1].name + "; " + camera + "; " + croc + "; items=" + (root.Items != null) + "; complete=" + root.IsComplete;
        }

        /// <summary>
        /// Puts the crocodile of the stage at a travelled course distance (river centre, on the water, facing the approaching rafts)
        /// and wires it into the stage root; instantiates the prefab when the scene has none. The automation runner calls this
        /// ("place-crocodile &lt;metres&gt;"). The placement lives in the saved scene; runtime code never moves it.
        /// </summary>
        public static string PlaceCrocodile(float distance)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new InvalidOperationException("Save or discard the open scene first.");
            var stage = EditorSceneManager.OpenScene(StageScenePath, OpenSceneMode.Single);
            var encounter = stage.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<CrocodileEncounter>(true)).FirstOrDefault();
            if (encounter == null)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrocodilePrefabPath) ?? throw new InvalidOperationException("Missing " + CrocodilePrefabPath);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, stage);
                Undo.RegisterCreatedObjectUndo(instance, "Add crocodile");
                encounter = instance.GetComponent<CrocodileEncounter>() ?? throw new InvalidOperationException("Crocodile prefab has no CrocodileEncounter.");
            }
            Vector3 centre = TropicalRiverCourse.CenterAtDistance(distance);
            centre.y = TropicalRiverCourse.SurfaceHeightAtDistance(distance);
            Vector3 upstream = -Vector3.ProjectOnPlane(TropicalRiverCourse.Project(centre).Tangent, Vector3.up).normalized;
            Undo.RecordObject(encounter.transform, "Place crocodile");
            encounter.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(upstream, Vector3.up));
            var so = new SerializedObject(encounter);
            so.FindProperty("routeDistance").floatValue = distance;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(encounter);
            string report = "CROCODILE_PLACED " + distance.ToString("0.0") + "m at " + centre.ToString("0.00") + "\n" + EnsureStageRoot(stage) + "\n" + HazardReport(stage);
            EditorSceneManager.SaveScene(stage);
            EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);
            return report;
        }

        /// <summary>Travelled course distance of every placed hazard of the saved stage, so the crocodile can be put clear of them.</summary>
        public static string HazardReport()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new InvalidOperationException("Save or discard the open scene first.");
            string report = HazardReport(EditorSceneManager.OpenScene(StageScenePath, OpenSceneMode.Single));
            EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);
            return report;
        }

        public static string HazardReport(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            var lines = new System.Collections.Generic.List<(float distance, string text)>();
            void Add<T>(string label) where T : Component
            {
                foreach (var hazard in roots.SelectMany(o => o.GetComponentsInChildren<T>(true)))
                {
                    float d = TropicalRiverCourse.Project(hazard.transform.position).Distance;
                    lines.Add((d, label + " " + hazard.name + " @ " + d.ToString("0.0") + "m"));
                }
            }
            Add<LowLogObstacle>("low-log"); Add<ItemPickupZone>("item"); Add<CheckpointGate>("checkpoint"); Add<RiverBoostPad>("boost"); Add<CrocodileEncounter>("crocodile");
            return "HAZARDS " + scene.path + " (course metres)\n" + string.Join("\n", lines.OrderBy(l => l.distance).Select(l => "  " + l.text));
        }

        /// <summary>Applies the account-free options layout to the Frontend prefab instance and its prefab asset.</summary>
        public static string BakeFrontend(Scene scene)
        {
            var flow = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<NodleihiFlow>(true)).FirstOrDefault();
            if (flow == null) throw new InvalidOperationException("Frontend scene has no NodleihiFlow.");
            if (!flow.stages) flow.stages = AssetDatabase.LoadAssetAtPath<StageCatalog>(NodleihiSandboxBuilder.StageCatalogPath);
            if (!flow.rules) flow.rules = AssetDatabase.LoadAssetAtPath<GameRules>(RulesPath);
            if (flow.river && !flow.river.Stage && flow.stages) flow.river.Stage = flow.stages.At(0);
            NodleihiFlow.DisableLegacyAccountPage(flow.pages[(int)NodleihiPage.Login]);
            NodleihiFlow.EnsureOptionsControls(flow.optionsPanel);
            foreach (var c in flow.GetComponentsInChildren<Component>(true)) EditorUtility.SetDirty(c);
            var instanceRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(flow.gameObject);
            if (instanceRoot != null) PrefabUtility.ApplyPrefabInstance(instanceRoot, InteractionMode.AutomatedAction);
            EditorSceneManager.MarkSceneDirty(scene);
            return "FRONTEND_READY " + scene.path + ": stages=" + (flow.stages ? flow.stages.Count : 0) + " account-free";
        }

        /// <summary>Batch entry: -executeMethod Noddsay.Editor.StagePromotion.Verify (exit 0/1).</summary>
        public static void Verify()
        {
            try
            {
                var stage = EditorSceneManager.OpenScene(StageScenePath, OpenSceneMode.Single);
                var root = stage.GetRootGameObjects().Select(o => o.GetComponent<RaceStageRoot>()).FirstOrDefault(r => r != null);
                if (root == null || !root.IsComplete) throw new Exception("Stage root missing or incomplete in " + StageScenePath);
                var listeners = Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if (listeners.Length != 1) throw new Exception("Stage must have exactly one active AudioListener, found " + listeners.Length);
                Debug.Log("STAGE_VERIFY_PASS");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); if (Application.isBatchMode) EditorApplication.Exit(1); }
        }
    }
}
