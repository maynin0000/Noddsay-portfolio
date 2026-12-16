using System;
using System.Linq;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Places fair multi-lane mystery-box gates on the 90-second river and wires the prototype boat HUD.</summary>
    public static class ItemRaceSetup
    {
        private const string MarkersName = "09 Signs and future gameplay markers";
        private const string BoxesName = "Item boxes | roulette pickups";
        private const string MysteryBoxPath = ItemAssetBuilder.PrefabFolder + "/MysteryItemBox.prefab";
        private const string WingsIconPath = ItemAssetBuilder.SpriteFolder + "/item-wings.png";
        private const string SirenIconPath = ItemAssetBuilder.SpriteFolder + "/item-siren.png";
        private const string LightningIconPath = ItemAssetBuilder.SpriteFolder + "/item-lightning-arrow.png";

        /// <summary>
        /// Five boxes 3 m apart on full-width water (18–26 m): the 1.5 m trigger spheres touch, so a hull crossing the
        /// gate anywhere within ±7.5 m collects, and the spinning 2.1 m boxes clear each other. Shared with the desert rows.
        /// </summary>
        public static readonly float[] WideLaneOffsets = { -6f, -3f, 0f, 3f, 6f };
        /// <summary>Four boxes for the 17 m uphill rapids, whose bank boulders sit 6.4 m from the centreline.</summary>
        public static readonly float[] NarrowLaneOffsets = { -4.5f, -1.5f, 1.5f, 4.5f };

        private static readonly Gate[] Gates =
        {
            // Six gates offer more opportunities, but every gate can yield at most one item per team.
            new Gate(28f, WideLaneOffsets),     // open starting water
            new Gate(145f, WideLaneOffsets),    // broad island loop, after the log slalom
            new Gate(224f, WideLaneOffsets),    // island exit, before the rapids
            new Gate(274f, NarrowLaneOffsets),  // uphill rapids: narrow, four lanes between the boulders
            new Gate(370f, WideLaneOffsets),    // cave approach, after plunge recovery
            new Gate(410f, WideLaneOffsets)     // cave exit, well before the final log
        };

        [MenuItem("noddsay/Items/Rebuild Route Item Boxes")]
        public static void RebuildRouteItemBoxes()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before rebuilding item boxes.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != TropicalRiverSandboxBuilder.ScenePath)
                throw new InvalidOperationException("Open the Stage01_River scene first.");
            Transform markers = FindMarkers(scene);
            if (markers == null) throw new InvalidOperationException("No course marker group exists; rebuild the tropical river first.");
            BuildRouteItemBoxes(markers);
            var vision = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<VisionTeamBoatDriver>()).SingleOrDefault();
            if (vision != null)
            {
                // Item tools must not reattach a full-screen, single-team HUD to a split camera.
                for (int team = 0; team < 2; team++) EnsureBoatBindings(vision.BoatOf(team), null);
            }
            else
            {
                var boat = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<KeyboardRowingBoat>()).SingleOrDefault();
                if (boat != null) EnsureBoatBindings(boat, Camera.main);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("ROUTE_ITEM_BOXES_READY count=" + CountBoxes(markers));
        }

        /// <summary>Called by the full river rebuild after its route-marker parent has been constructed.</summary>
        public static void BuildRouteItemBoxes(Transform markers)
        {
            Transform existing = markers.Find(BoxesName);
            if (existing != null) Object.DestroyImmediate(existing.gameObject);
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(MysteryBoxPath);
            if (source == null) throw new InvalidOperationException("Missing mystery box prefab: " + MysteryBoxPath);

            Transform group = new GameObject(BoxesName).transform;
            group.SetParent(markers, false);
            foreach (Gate gate in Gates)
            {
                Transform gateGroup = new GameObject($"Item gate | {gate.distance:F0} m | choose one").transform;
                gateGroup.SetParent(group, false);
                ItemPickupZone zone = gateGroup.gameObject.AddComponent<ItemPickupZone>();
                zone.Configure(gate.distance);
                float t = TropicalRiverCourse.ParameterAtDistance(gate.distance);
                Vector3 centre = TropicalRiverCourse.CenterAtDistance(gate.distance);
                Vector3 right = TropicalRiverCourse.Right(t);
                Quaternion rotation = Quaternion.LookRotation(TropicalRiverCourse.Tangent(t));
                foreach (float offset in gate.laneOffsets)
                {
                    GameObject box = (GameObject)PrefabUtility.InstantiatePrefab(source);
                    box.name = $"? Box | {gate.distance:F0} m | lane {offset:+0.#;-0.#;0}";
                    box.transform.SetParent(gateGroup, false);
                    box.transform.SetPositionAndRotation(centre + right * offset + Vector3.up * 1.25f, rotation);
                    ItemPickupBox pickup = box.GetComponent<ItemPickupBox>();
                    if (pickup == null) throw new InvalidOperationException("Mystery box prefab is missing ItemPickupBox.");
                    pickup.Configure(gate.distance, 0f);
                }
            }
        }

        /// <summary>Adds the shared inventory and its HUD to an existing or newly-created keyboard boat.</summary>
        public static void EnsureBoatBindings(KeyboardRowingBoat boat, Camera camera)
        {
            if (boat == null) return;
            ItemInventory inventory = boat.GetComponent<ItemInventory>();
            if (inventory == null) inventory = Undo.AddComponent<ItemInventory>(boat.gameObject);
            if (camera == null) return;
            ItemRouletteHud roulette = camera.GetComponent<ItemRouletteHud>();
            if (roulette == null) roulette = Undo.AddComponent<ItemRouletteHud>(camera.gameObject);
            roulette.Configure(inventory,
                AssetDatabase.LoadAssetAtPath<Sprite>(WingsIconPath),
                AssetDatabase.LoadAssetAtPath<Sprite>(SirenIconPath),
                AssetDatabase.LoadAssetAtPath<Sprite>(LightningIconPath));
            EditorUtility.SetDirty(inventory);
            EditorUtility.SetDirty(roulette);
        }

        private static Transform FindMarkers(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (!root.name.StartsWith("JUNGLE RIVER", StringComparison.Ordinal)) continue;
                foreach (Transform child in root.transform)
                    if (child.name.StartsWith("09 ", StringComparison.Ordinal) || child.name == MarkersName) return child;
            }
            return null;
        }

        private static int CountBoxes(Transform markers)
        {
            Transform group = markers.Find(BoxesName);
            return group == null ? 0 : group.GetComponentsInChildren<ItemPickupBox>(true).Length;
        }

        /// <summary>Gate and box counts of the open river scene, for unattended reports.</summary>
        public static string DescribeOpenSceneBoxes()
        {
            Transform markers = FindMarkers(SceneManager.GetActiveScene());
            if (markers == null) return "no course marker group";
            Transform group = markers.Find(BoxesName);
            if (group == null) return "no item box group";
            var lines = new System.Text.StringBuilder();
            foreach (ItemPickupZone zone in group.GetComponentsInChildren<ItemPickupZone>(true))
                lines.AppendLine($"{zone.name}: {zone.GetComponentsInChildren<ItemPickupBox>(true).Length} boxes, refill {zone.RefillSeconds:F0} s");
            return lines.ToString().TrimEnd();
        }

        private readonly struct Gate
        {
            public readonly float distance;
            public readonly float[] laneOffsets;
            public Gate(float routeDistance, params float[] offsets)
            {
                distance = routeDistance;
                laneOffsets = offsets;
            }
        }
    }
}
