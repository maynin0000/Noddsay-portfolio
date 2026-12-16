using System;
using System.Linq;
using Noddsay.Core;
using Noddsay.Desert;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.UI;
using Noddsay.Nodleihi.MapSelection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static class DesertRaceSetup
    {
        public const string ScenePath = "Assets/_Project/Scenes/Stage02_Desert.unity";
        public static void Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play first.");
            if (System.IO.File.Exists(ScenePath)) throw new InvalidOperationException("Stage already exists; edit the existing scene.");
            var river = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Stage01_River.unity");
            var source = RaceStageRoot.FindIn(river);
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Sandbox/DesertCarpetSandbox.unity", OpenSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var carpets = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<DesertCarpetController>()).OrderBy(c => c.playerNumber).ToArray();
            if (carpets.Length != 2) throw new InvalidOperationException("Two authored carpets required.");
            var rig = Object.Instantiate(source.Driver.transform.root.gameObject);
            rig.name = "Desert input | shared race controls";
            var stageObject = Object.Instantiate(source.gameObject);
            var stage = stageObject.GetComponent<RaceStageRoot>();
            stageObject.name = "Race | desert stage root";
            var boats = new KeyboardRowingBoat[2];
            var cameras = new BoatFollowCamera[2];
            for (int team = 0; team < 2; team++)
            {
                var carpet = carpets[team];
                carpet.name = "Team " + (team + 1) + " Carpet";
                carpet.followCamera.gameObject.SetActive(false);
                boats[team] = carpet.gameObject.AddComponent<KeyboardRowingBoat>();
                EditorUtility.CopySerialized(source.Boat(team), boats[team]);
                var data = new SerializedObject(boats[team]);
                data.FindProperty("leftOar").objectReferenceValue = carpet.leftPaddle;
                data.FindProperty("rightOar").objectReferenceValue = carpet.rightPaddle;
                data.FindProperty("keyboardControl").boolValue = false;
                data.ApplyModifiedPropertiesWithoutUndo();
                var body = carpet.GetComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
                var inventory = carpet.gameObject.AddComponent<ItemInventory>();
                EditorUtility.CopySerialized(source.Inventory(team), inventory);
                var crew = carpet.gameObject.AddComponent<RaftCrew>();
                foreach (var old in carpet.GetComponentsInChildren<DesertCarpetRider>().ToArray())
                {
                    int side = old.left ? 0 : 1;
                    var seatObject = new GameObject(side == 0 ? "Left crew seat" : "Right crew seat");
                    seatObject.transform.SetParent(carpet.transform, false);
                    seatObject.transform.localPosition = old.transform.localPosition;
                    seatObject.transform.localRotation = old.transform.localRotation;
                    var seat = seatObject.AddComponent<RaftRider>();
                    var sourceCrew = source.Boat(team).GetComponent<RaftCrew>();
                    EditorUtility.CopySerialized(sourceCrew.Seat(side), seat);
                    var settings = new SerializedObject(seat);
                    settings.FindProperty("boat").objectReferenceValue = boats[team];
                    settings.FindProperty("straightLegSeat").boolValue = true;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                    var prefab = sourceCrew.CharacterPrefab(side);
                    var figure = (GameObject)PrefabUtility.InstantiatePrefab(prefab, seatObject.transform);
                    crew.BindSeat(side, seat, prefab, figure);
                    old.gameObject.SetActive(false);
                }
                var cameraObject = Object.Instantiate(source.Follow(team).gameObject);
                cameraObject.name = "Team " + (team + 1) + " Desert Camera";
                cameras[team] = cameraObject.GetComponent<BoatFollowCamera>();
                cameras[team].Target = carpet.transform;
                carpet.followCamera = cameraObject.GetComponent<Camera>();
                var mini = carpet.GetComponent<DesertMiniMap>(); if (mini) mini.enabled = false;
                var zones = carpet.GetComponent<DesertAdventureZones>(); if (zones) zones.enabled = false;
                foreach (var component in cameraObject.GetComponents<Component>())
                {
                    var cameraData = new SerializedObject(component);
                    var property = cameraData.GetIterator();
                    while (property.NextVisible(true))
                        if (property.propertyType == SerializedPropertyType.ObjectReference)
                        {
                            if (property.objectReferenceValue == source.Inventory(team)) property.objectReferenceValue = inventory;
                            else if (property.objectReferenceValue == source.Boat(team)) property.objectReferenceValue = boats[team];
                        }
                    cameraData.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            var driver = rig.GetComponent<VisionTeamBoatDriver>();
            driver.SetBoat(0, boats[0]); driver.SetBoat(1, boats[1]);
            foreach (var boat in boats)
            {
                boat.gameObject.AddComponent<SphinxRaceInput>().router = rig.GetComponent<VisionInputRouter>();
                var keyboard = boat.GetComponent<SphinxQuizKeyboardInput>();
                if (keyboard) keyboard.enabled = false;
            }
            var view = rig.GetComponent<VisionRaceView>();
            view.Configure(cameras[0].GetComponent<Camera>(), cameras[1].GetComponent<Camera>(), RaceViewMode.Split);
            var passage = rig.GetComponent<VisionLowLogPassage>(); passage.enabled = false;
            stage.Configure(boats, cameras, rig.GetComponent<VisionInputRouter>(), driver, null,
                rig.GetComponent<VisionCameraFeed>(), view, rig.GetComponent<VisionInputHud>(),
                rig.GetComponent<FakeMotionSource>(), rig.GetComponent<CameraMotionSource>(), stage.GetComponent<RaceSession>());
            if (!stage.IsComplete) throw new InvalidOperationException("Incomplete desert race stage.");
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorSceneManager.CloseScene(river, true);
            var definition = ScriptableObject.CreateInstance<StageDefinition>();
            definition.displayName = "사막"; definition.sceneName = "Stage02_Desert"; definition.scenePath = ScenePath;
            definition.serverSceneKey = ""; definition.courseNote = "궁전과 오아시스를 지나는 양탄자 레이스";
            definition.sphinxQuiz = true;
            AssetDatabase.CreateAsset(definition, "Assets/_Project/Settings/Stages/Stage02_Desert.asset");
            var catalog = AssetDatabase.LoadAssetAtPath<StageCatalog>("Assets/_Project/Settings/Stages/StageCatalog.asset");
            var catalogData = new SerializedObject(catalog); var entries = catalogData.FindProperty("stages");
            int index = entries.arraySize++; entries.GetArrayElementAtIndex(index).objectReferenceValue = definition;
            catalogData.ApplyModifiedPropertiesWithoutUndo();
            var destination = AssetDatabase.LoadAssetAtPath<MapDestination>("Assets/_Project/Settings/UI/MapSelection/Desert.asset");
            destination.stage = definition; EditorUtility.SetDirty(destination);
            EditorBuildSettings.scenes = EditorBuildSettings.scenes.Concat(new[] { new EditorBuildSettingsScene(ScenePath, true) }).ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("Desert race registered: " + ScenePath);
        }
    }
}
