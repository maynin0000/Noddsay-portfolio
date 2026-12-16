using System;
using System.Linq;
using System.Text;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>
    /// Re-lays out the mystery boxes of every hand-placed desert item row (each an <see cref="ItemPickupZone"/>)
    /// around the row's existing centre and across direction, so the lane count and spacing match the river gates.
    /// </summary>
    public static class DesertItemRows
    {
        public const string ScenePath = "Assets/_Project/Scenes/Stage02_Desert.unity";
        private const string MysteryBoxPath = ItemAssetBuilder.PrefabFolder + "/MysteryItemBox.prefab";

        [MenuItem("noddsay/Items/Rebuild Desert Item Rows")]
        public static void RebuildMenu()
        {
            Debug.Log(RebuildOpenScene());
        }

        /// <summary>Rebuilds the rows of the open Stage02_Desert scene and saves it. Returns a one-line-per-row report.</summary>
        public static string RebuildOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before rebuilding desert item rows.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open the Stage02_Desert scene first.");
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(MysteryBoxPath);
            if (source == null) throw new InvalidOperationException("Missing mystery box prefab: " + MysteryBoxPath);
            var rows = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<ItemPickupZone>(true)).ToArray();
            if (rows.Length == 0) throw new InvalidOperationException("No item row (ItemPickupZone) exists in " + ScenePath);
            var report = new StringBuilder();
            foreach (ItemPickupZone row in rows.OrderBy(zone => zone.RouteDistance)) report.AppendLine(Rebuild(row, source));
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return report.ToString().TrimEnd();
        }

        private static string Rebuild(ItemPickupZone row, GameObject source)
        {
            ItemPickupBox[] existing = row.GetComponentsInChildren<ItemPickupBox>(true);
            if (existing.Length < 2) throw new InvalidOperationException(row.name + " needs at least two boxes to define its centre and direction.");
            // The row keeps its place on the road: the centre of the current boxes and the across direction from the
            // first to the last box (the course's right vector when the row was placed). Negative lanes stay on the first box's side.
            Vector3 centre = Vector3.zero;
            foreach (ItemPickupBox box in existing) centre += box.transform.position;
            centre /= existing.Length;
            Vector3 across = existing[existing.Length - 1].transform.position - existing[0].transform.position;
            if (across.sqrMagnitude < 1e-4f) throw new InvalidOperationException(row.name + " boxes share one position; cannot derive the across direction.");
            across.Normalize();
            Quaternion rotation = existing[0].transform.rotation;
            foreach (ItemPickupBox box in existing) Object.DestroyImmediate(box.gameObject);

            float[] lanes = ItemRaceSetup.WideLaneOffsets;
            foreach (float offset in lanes)
            {
                GameObject box = (GameObject)PrefabUtility.InstantiatePrefab(source);
                box.name = $"? Box | {row.RouteDistance:F0} m | lane {offset:+0.#;-0.#;0}";
                box.transform.SetParent(row.transform, false);
                box.transform.SetPositionAndRotation(centre + across * offset, rotation);
                ItemPickupBox pickup = box.GetComponent<ItemPickupBox>();
                if (pickup == null) throw new InvalidOperationException("Mystery box prefab is missing ItemPickupBox.");
                pickup.Configure(row.RouteDistance, 0f);
            }
            return $"{row.name}: {lanes.Length} boxes across {lanes[lanes.Length - 1] - lanes[0]:F0} m at {centre:F1}, refill {row.RefillSeconds:F0} s";
        }
    }
}
