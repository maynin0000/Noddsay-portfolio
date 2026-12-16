using System;
using System.Linq;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.UI;
using Noddsay.UI.Flow.Screens;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Editor migration/setup only. Play uses saved prefab instances and explicit references.</summary>
    public static class VisionRaceSetup
    {
        public const string Team1RaftName = "Team 1 Raft | vision 1P·2P";
        public const string Team2RaftName = "Team 2 Raft | vision 3P·4P";
        public const string Team2CameraName = "Team 2 Camera | follows Team 2 Raft";
        public const string VisionObjectName = "Vision Input | camera module -> boats";
        private const string UiFlowScenePath = "Assets/_Project/Scenes/Sandbox/Sandbox_UIFlow.unity";

        [MenuItem("noddsay/Sandbox/Setup Vision Race (2 Rafts + Camera Panels)")]
        public static void SetupRiverSandbox()
        {
            RequireScene(TropicalRiverSandboxBuilder.ScenePath);
            var settings = AssetDatabase.LoadAssetAtPath<VisionRaceSettings>(RowerCatalogBuilder.SettingsPath);
            if (!settings) { RowerCatalogBuilder.Prepare(); settings = AssetDatabase.LoadAssetAtPath<VisionRaceSettings>(RowerCatalogBuilder.SettingsPath); }
            if (!settings.boatPrefab || !settings.cameraPrefab || !settings.inputPrefab || !settings.characters || settings.defaultCharacters.Length != 4)
                throw new InvalidOperationException("Configure VisionRace.asset: boat, camera, input rig, catalog and four characters.");
            var lineup = settings.defaultCharacters.Select(id => settings.characters.Find(id)).ToArray();
            foreach (var prefab in lineup) RowerCatalogBuilder.ValidatePrefab(prefab);
            if (settings.teams == null || settings.teams.Length != VisionPlayerState.TeamCount || settings.teams.Any(team => team == null)
                || settings.teams.Distinct().Count() != settings.teams.Length)
                throw new InvalidOperationException("Assign distinct participating teams in VisionRace settings.");
            Scene scene = SceneManager.GetActiveScene();
            var input = Find<VisionTeamBoatDriver>(scene, VisionObjectName);
            var activeBoats = InScene<KeyboardRowingBoat>(scene).Where(b => b.gameObject.activeInHierarchy).ToArray();
            var team1 = input ? input.BoatOf(0) : null;
            var team2 = input ? input.BoatOf(1) : null;
            if (!team1) team1 = activeBoats.FirstOrDefault(b => b.name == Team1RaftName);
            if (!team2) team2 = activeBoats.FirstOrDefault(b => b.name == Team2RaftName);
            // Migration from the single-boat prototype must be unambiguous.
            if (!team1 && activeBoats.Length == 1 && activeBoats[0] != team2) team1 = activeBoats[0];
            if (!team1 && activeBoats.Any(b => b != team2)) throw new InvalidOperationException("Assign team boats on VisionTeamBoatDriver before setup.");
            Vector3 start = TropicalRiverCourse.CenterAtDistance(settings.startDistance) + Vector3.up * .03f;
            float t = TropicalRiverCourse.ParameterAtDistance(settings.startDistance);
            Vector3 halfSpacing = TropicalRiverCourse.Right(t) * (settings.teamSpacing * .5f);
            Quaternion heading = Quaternion.LookRotation(TropicalRiverCourse.Tangent(t));
            team1 = EnsureRaft(team1, Team1RaftName, settings.boatPrefab, scene, start - halfSpacing, heading);
            team2 = EnsureRaft(team2, Team2RaftName, settings.boatPrefab, scene,
                start + halfSpacing, heading);
            ApplyCrew(team1, lineup[0], lineup[1]);
            ApplyCrew(team2, lineup[2], lineup[3]);
            team2.KeyboardControl = false;

            Camera previousMain = InScene<Camera>(scene).SingleOrDefault(c => c.CompareTag("MainCamera") && c.gameObject.activeInHierarchy);
            Camera camera1 = EnsureCamera(previousMain, "Team 1 Camera | follows Team 1 Raft", settings.cameraPrefab, scene);
            Camera camera2 = EnsureCamera(Find<Camera>(scene, Team2CameraName), Team2CameraName, settings.cameraPrefab, scene);
            camera1.tag = "MainCamera";
            camera2.tag = "Untagged";
            Ensure<AudioListener>(camera1.gameObject);
            Follow(camera1, team1); Follow(camera2, team2);
            // The legacy IMGUI HUD and roulette are single-boat tools. They conflict with fake keys and draw across both views.
            foreach (var camera in new[] { camera1, camera2 })
            {
                var oldHud = camera.GetComponent<RowingPrototypeHud>(); if (oldHud) oldHud.enabled = false;
                var roulette = camera.GetComponent<ItemRouletteHud>(); if (roulette) roulette.enabled = false;
            }
            ItemRaceSetup.EnsureBoatBindings(team1, null);
            ItemRaceSetup.EnsureBoatBindings(team2, null);
            Ensure<RaceTeamCamera>(camera1.gameObject).Configure(team1.GetComponent<ItemInventory>());
            Ensure<RaceTeamCamera>(camera2.gameObject).Configure(team2.GetComponent<ItemInventory>());
            foreach (var gate in InScene<CheckpointGate>(scene))
            {
                gate.SetFocusBoat(team1);
                EditorUtility.SetDirty(gate);
                if (PrefabUtility.IsPartOfPrefabInstance(gate)) PrefabUtility.RecordPrefabInstancePropertyModifications(gate);
            }

            GameObject vision = input ? input.gameObject : Find<VisionInputRouter>(scene, VisionObjectName)?.gameObject;
            if (vision && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(vision) != AssetDatabase.GetAssetPath(settings.inputPrefab)
                && vision.GetComponent<VisionInputRouter>().MotionSourceComponent is FakeMotionSource)
            {
                Preserve(vision, scene);
                vision = null;
            }
            if (!vision)
            {
                vision = (GameObject)PrefabUtility.InstantiatePrefab(settings.inputPrefab, scene);
                Undo.RegisterCreatedObjectUndo(vision, "Add motion rig");
                vision.name = VisionObjectName;
            }
            var router = Ensure<VisionInputRouter>(vision);
            if (!router.MotionSourceComponent) router.MotionSourceComponent = Ensure<FakeMotionSource>(vision);
            if (router.MotionSourceComponent is FakeMotionSource fake) fake.KeyboardBindings = MotionKeyboardBindingsAsset.Load();
            var feed = Ensure<VisionCameraFeed>(vision);
            input = Ensure<VisionTeamBoatDriver>(vision);
            input.Router = router; input.SetBoat(0, team1); input.SetBoat(1, team2);
            input.SetTeamDefinitions(settings.teams);
            Ensure<VisionLowLogPassage>(vision).Driver = input;
            var hud = Ensure<VisionInputHud>(vision);
            hud.Router = router; hud.Feed = feed; hud.Driver = input;
            Ensure<VisionRaceView>(vision).Configure(camera1, camera2, settings.defaultView);
            foreach (var host in new[] { team1.gameObject, team2.gameObject, camera1.gameObject, camera2.gameObject, vision }) Record(host);
            // The product loader connects through this explicit root; keep it in step with the rig.
            Debug.Log(StagePromotion.EnsureStageRoot(scene));
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = vision;
            Debug.Log("VISION_RACE_READY: saved 4-player lineup, two cameras, two boats. Fake input: 1–4 strokes, Q/W/E/R back, A/S/D/F held, Z/X/C/V tracking.");
        }

        private static void ApplyCrew(KeyboardRowingBoat boat, GameObject left, GameObject right)
        {
            var crew = Ensure<RaftCrew>(boat.gameObject);
            var riders = boat.GetComponentsInChildren<RaftRider>();
            for (int side = 0; side < 2; side++)
            {
                var seat = riders.Single(r => (int)r.Side == side);
                var prefab = side == 0 ? left : right;
                var old = seat.GetComponentsInChildren<Animator>(true);
                GameObject character = old.Length == 1 && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(old[0].gameObject) == AssetDatabase.GetAssetPath(prefab)
                    ? old[0].gameObject : null;
                if (!character)
                {
                    // Remove only generated model instances from this seat, never modify source character assets.
                    foreach (var previous in old) Undo.DestroyObjectImmediate(previous.gameObject);
                    character = (GameObject)PrefabUtility.InstantiatePrefab(prefab, seat.transform);
                    Undo.RegisterCreatedObjectUndo(character, "Apply selected rower");
                }
                crew.BindSeat(side, seat, prefab, character);
                seat.PreviewPaddleGrip();
            }
        }

        private static KeyboardRowingBoat EnsureRaft(KeyboardRowingBoat current, string name, GameObject prefab, Scene scene, Vector3 position, Quaternion rotation)
        {
            if (current && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(current.gameObject) == AssetDatabase.GetAssetPath(prefab))
            { current.name = name; return current; }
            if (current) { position = current.transform.position; rotation = current.transform.rotation; Preserve(current.gameObject, scene); }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Undo.RegisterCreatedObjectUndo(instance, "Add team raft");
            instance.name = name;
            instance.transform.SetPositionAndRotation(position, rotation);
            return instance.GetComponent<KeyboardRowingBoat>() ?? throw new InvalidOperationException("Boat prefab needs KeyboardRowingBoat.");
        }

        private static Camera EnsureCamera(Camera current, string name, GameObject prefab, Scene scene)
        {
            if (current && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(current.gameObject) == AssetDatabase.GetAssetPath(prefab)) return current;
            if (current) Preserve(current.gameObject, scene);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Undo.RegisterCreatedObjectUndo(instance, "Add team camera");
            instance.name = name;
            return instance.GetComponent<Camera>() ?? throw new InvalidOperationException("Camera prefab needs Camera.");
        }

        private static void Preserve(GameObject previous, Scene scene)
        {
            const string name = "Previous prototype objects (inactive)";
            var root = scene.GetRootGameObjects().FirstOrDefault(o => o.name == name);
            if (!root) { root = new GameObject(name); SceneManager.MoveGameObjectToScene(root, scene); Undo.RegisterCreatedObjectUndo(root, "Keep prior prototype"); }
            Undo.SetTransformParent(previous.transform, root.transform, "Preserve prior prototype");
            Undo.RecordObject(previous, "Deactivate prior prototype");
            previous.SetActive(false); previous.tag = "Untagged"; previous.name = "Previous " + previous.name;
        }

        private static void Follow(Camera camera, KeyboardRowingBoat boat)
        {
            var follow = Ensure<BoatFollowCamera>(camera.gameObject);
            follow.Target = boat.transform;
            follow.enabled = true;
            Ensure<BoostCameraEffect>(camera.gameObject).Configure(boat, RiverBoostSetup.GetSettings());
            Physics.SyncTransforms();
            follow.Snap();
        }

        [MenuItem("noddsay/UI Flow (3차)/Add Vision Input (Sandbox_UIFlow)")]
        public static void SetupUiFlowSandbox()
        {
            RequireScene(UiFlowScenePath);
            Scene scene = SceneManager.GetActiveScene();
            var race = InScene<RaceScreen>(scene).Single();
            var router = Find<VisionInputRouter>(scene, VisionObjectName);
            var host = router ? router.gameObject : new GameObject(VisionObjectName);
            if (!router) Undo.RegisterCreatedObjectUndo(host, "Add UI motion input");
            router = Ensure<VisionInputRouter>(host);
            if (!router.MotionSourceComponent) router.MotionSourceComponent = Ensure<FakeMotionSource>(host);
            if (router.MotionSourceComponent is FakeMotionSource fake) fake.KeyboardBindings = MotionKeyboardBindingsAsset.Load();
            var feed = Ensure<VisionCameraFeed>(host);
            var input = Ensure<VisionRaceInput>(host);
            input.race = race; input.router = router; input.feed = feed;
            var hud = Ensure<VisionInputHud>(host); hud.Router = router; hud.Feed = feed; hud.Driver = null;
            Record(host);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log("VISION_UIFLOW_READY: motion events drive the simulation only. Real 3D game uses GameStartRequested/GameStopped.");
        }

        private static void RequireScene(string path)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().path != path)
                throw new InvalidOperationException("Open " + path + " in Edit mode first.");
        }
        private static T Ensure<T>(GameObject host) where T : Component
        {
            var component = host.GetComponent<T>();
            return component != null ? component : Undo.AddComponent<T>(host);
        }
        private static T[] InScene<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();
        private static T Find<T>(Scene scene, string name) where T : Component => InScene<T>(scene).SingleOrDefault(c => c.name == name && c.gameObject.activeInHierarchy);
        private static void Record(GameObject host)
        {
            foreach (var component in host.GetComponentsInChildren<Component>(true))
            {
                EditorUtility.SetDirty(component);
                if (PrefabUtility.IsPartOfPrefabInstance(component)) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            }
        }
    }
}
