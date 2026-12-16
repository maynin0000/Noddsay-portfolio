using System;
using System.Linq;
using Noddsay.Christmas;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static partial class ChristmasMapBuilder
    {
        private const string ItemGatesRoot = "CHRISTMAS | item gates";
        /// <summary>
        /// Three mystery-box gates, each a row across the ice like the river's: the start straight, between the trees in the bend
        /// and at the start of the finish straight. Each team claims one box per gate.
        /// </summary>
        public static readonly float[] ItemGateDistances = { 28f, 197f, 286f };

        [MenuItem("noddsay/Christmas/7 Item gates")]
        public static void InstallItemGates()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
                throw new InvalidOperationException("Stop Play and open " + ScenePath + " as the active scene.");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(ItemAssetBuilder.PrefabFolder + "/MysteryItemBox.prefab")
                ?? throw new InvalidOperationException("Missing mystery box prefab.");
            foreach (var old in scene.GetRootGameObjects().Where(g => g.name == ItemGatesRoot).ToArray()) Object.DestroyImmediate(old);
            var root = new GameObject(ItemGatesRoot);
            SceneManager.MoveGameObjectToScene(root, scene);
            foreach (float d in ItemGateDistances)
            {
                var gate = new GameObject($"Item gate | {d:F0} m | choose one").transform;
                gate.SetParent(root.transform, false);
                gate.gameObject.AddComponent<ItemPickupZone>().Configure(d);
                var rotation = Quaternion.LookRotation(ChristmasCourse.Forward(d));
                foreach (float lane in ItemRaceSetup.WideLaneOffsets)
                {
                    var box = (GameObject)PrefabUtility.InstantiatePrefab(source, gate);
                    box.name = $"? Box | {d:F0} m | lane {lane:+0.#;-0.#;0}";
                    box.transform.SetPositionAndRotation(ChristmasCourse.At(d) + ChristmasCourse.Right(d) * lane + Vector3.up * 1.25f, rotation);
                    box.GetComponent<ItemPickupBox>().Configure(d, 0f);
                }
            }
            // Gates must not stand on an obstacle's patch of ice.
            foreach (var obstacle in Object.FindObjectsByType<ChristmasObstacle>(FindObjectsInactive.Include))
                foreach (var box in root.GetComponentsInChildren<ItemPickupBox>())
                    if (Vector3.ProjectOnPlane(box.transform.position - obstacle.transform.position, Vector3.up).magnitude < 8f)
                        throw new InvalidOperationException(box.name + " is too close to " + obstacle.name);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log("CHRISTMAS_ITEM_GATES " + ItemGateDistances.Length + " gates x " + ItemRaceSetup.WideLaneOffsets.Length);
        }
    }
}
