using System;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Saves authored scene offsets as-is; does not run the automatic fitting/setup routine.</summary>
    public static class SaveCurrentCharacterPair
    {
        public const string BoatPrefab = "Assets/_Project/Prefabs/Boats/CharacterPairRaft.prefab";

        [MenuItem("noddsay/Characters/Save Current Pair and Paddle Heights %#F2")]
        public static void Save()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != CharacterPairRowingSetup.ScenePath)
                throw new InvalidOperationException("Open CharacterPairRowingTest in Edit mode.");
            var boat = Object.FindObjectsByType<KeyboardRowingBoat>().Single();
            var riders = boat.GetComponentsInChildren<RaftRider>();
            foreach (var rider in riders)
            {
                var animator = rider.GetComponentInChildren<Animator>();
                var settings = new SerializedObject(rider);
                var profile = animator.GetComponent<RowerCharacterPose>();
                if (!profile) profile = animator.gameObject.AddComponent<RowerCharacterPose>();
                profile.Configure(settings.FindProperty("straightLegSeat").boolValue,
                    settings.FindProperty("headScale").floatValue,
                    settings.FindProperty("legFloorCorrection").vector2Value + Vector2.one * settings.FindProperty("straightLegDownAngle").floatValue);
                Transform paddle = boat.GetOar(rider.Side);
                var visual = paddle.GetComponentInChildren<MeshFilter>().transform;
                if (!visual.GetComponent<PaddleGripAnchor>()) visual.gameObject.AddComponent<PaddleGripAnchor>();
                Vector3 modelPosition = animator.transform.localPosition;
                Vector3 paddlePosition = paddle.localPosition;
                rider.PreviewPaddleGrip();
                if (Vector3.Distance(modelPosition,animator.transform.localPosition) > .0001f || Vector3.Distance(paddlePosition,paddle.localPosition) > .0001f)
                    throw new InvalidOperationException("Authored height changed while refreshing the pose.");
                foreach (var component in animator.GetComponentsInChildren<Component>(true))
                {
                    EditorUtility.SetDirty(component);
                    if (PrefabUtility.IsPartOfPrefabInstance(component)) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                }
                EditorUtility.SetDirty(rider);
                PrefabUtility.RecordPrefabInstancePropertyModifications(rider);
                SceneVisibilityManager.instance.Show(animator.gameObject,true);
                string name = rider.Side == KeyboardRowingBoat.OarSide.Left ? "Char01Rower" : "Char02Rower";
                PrefabUtility.SaveAsPrefabAsset(animator.gameObject, "Assets/_Project/Prefabs/Characters/" + name + ".prefab");
            }
            // Assemble with the two saved character prefabs. Earlier inactive comparison
            // models stay in the test scene, but are not dependencies of this reusable asset.
            var assembly = Object.Instantiate(boat.gameObject);
            try
            {
                assembly.name = "CharacterPairRaft";
                assembly.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var seat in assembly.GetComponentsInChildren<RaftRider>())
                {
                    foreach (var previous in seat.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(previous.gameObject);
                    string name = seat.Side == KeyboardRowingBoat.OarSide.Left ? "Char01Rower" : "Char02Rower";
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Characters/" + name + ".prefab");
                    var character = (GameObject)PrefabUtility.InstantiatePrefab(prefab, seat.transform);
                    character.transform.localPosition = prefab.transform.localPosition;
                    character.transform.localRotation = prefab.transform.localRotation;
                    character.transform.localScale = prefab.transform.localScale;
                }
                PrefabUtility.SaveAsPrefabAsset(assembly, BoatPrefab);
            }
            finally { Object.DestroyImmediate(assembly); }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Artifacts/CharacterPair");
            File.WriteAllText("Artifacts/CharacterPair/authored-heights.txt", string.Join("\n", riders.Select(r =>
                r.Side + " model=" + r.GetComponentInChildren<Animator>().transform.localPosition + " paddle=" + boat.GetOar(r.Side).localPosition)));
            Debug.Log("AUTHORED_PAIR_SAVED: character prefabs and assembled raft; user offsets preserved.");
        }
    }
}
