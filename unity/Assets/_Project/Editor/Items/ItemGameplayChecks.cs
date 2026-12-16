using System;
using System.Reflection;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Checks pickup rejection, one-per-zone locking, roulette completion and inventory ordering.</summary>
    public static class ItemGameplayChecks
    {
        [MenuItem("noddsay/Items/Validate Pickup and Inventory")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before running item checks.");
            var root = new GameObject("Item validation fixture") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var inventory = root.AddComponent<ItemInventory>();
                var zone = Child(root.transform, "Zone").AddComponent<ItemPickupZone>();
                var first = Child(zone.transform, "First lane").AddComponent<ItemPickupBox>();
                var second = Child(zone.transform, "Second lane").AddComponent<ItemPickupBox>();
                var otherZone = Child(root.transform, "Other zone").AddComponent<ItemPickupZone>();
                var other = Child(otherZone.transform, "Other pickup").AddComponent<ItemPickupBox>();

                Check(!zone.TryClaim(other, inventory), "A pickup cannot claim a different zone.");
                Check(zone.TryClaim(first, inventory), "The first pickup starts the roulette.");
                Check(inventory.IsRouletteRolling && !first.IsAvailable && second.IsAvailable,
                    "Claiming a zone takes only the chosen box; the other lanes stay for other teams.");
                Check(!zone.TryClaim(second, inventory), "A zone cannot award a second item.");
                Refill(first);
                Check(first.IsAvailable, "A taken box comes back after the zone's refill delay.");
                Check(!zone.TryClaim(first, inventory) && first.IsAvailable,
                    "A refilled box is not offered again to the team that claimed the zone.");
                Check(!otherZone.TryClaim(other, inventory) && !otherZone.IsClaimed && other.IsAvailable,
                    "A rejected pickup must not consume another zone.");
                FinishRoulette(inventory);
                Check(inventory.Count == 1 && !inventory.IsRouletteRolling, "Roulette completion awards one item.");
                RaceItemType oldest = inventory.ItemAt(0);
                for (int i = 1; i < inventory.Capacity; i++)
                {
                    Check(inventory.TryCollectRandom(), "An empty slot accepts a pickup.");
                    FinishRoulette(inventory);
                }
                Check(inventory.Count == RaceItems.MaximumHeld && !inventory.TryCollectRandom(), "Inventory cannot exceed three items.");
                Check(!otherZone.TryClaim(other, inventory) && other.IsAvailable, "A full inventory must not consume a box.");
                Check(inventory.TryTakeOldest(out RaceItemType taken) && taken == oldest, "Stored items are removed in pickup order.");
                Check(otherZone.TryClaim(other, inventory), "Freeing a slot makes the untouched zone collectable.");
                FinishRoulette(inventory);
                Check(inventory.ItemAt(-1) == RaceItemType.None && inventory.ItemAt(inventory.Count) == RaceItemType.None,
                    "Out-of-range slots are empty.");
                foreach (RaceItemType item in new[] { RaceItemType.Wings, RaceItemType.Siren, RaceItemType.LightningArrow })
                    Check(RaceItems.Offset(item, RaceItems.Count) == item && RaceItems.Offset(item, -RaceItems.Count) == item,
                        "Roulette wraps in both directions.");
                Debug.Log("ITEM_GAMEPLAY_CHECKS_PASSED: capacity, rejection, zone lock, completion and FIFO.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject Child(Transform parent, string name)
        {
            var child = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            child.transform.SetParent(parent, false);
            return child;
        }

        private static void Refill(ItemPickupBox box)
        {
            // Move the gate's refill time into the past and run the box update, without waiting in the editor.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(ItemPickupBox).GetField("respawnAt", flags).SetValue(box, -1f);
            typeof(ItemPickupBox).GetMethod("Update", flags).Invoke(box, null);
        }

        private static void FinishRoulette(ItemInventory inventory)
        {
            // Advance the existing timer without waiting in the editor or exposing test-only runtime APIs.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(ItemInventory).GetField("rouletteStartedAt", flags).SetValue(inventory, Time.time - 100f);
            typeof(ItemInventory).GetMethod("Update", flags).Invoke(inventory, null);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Item check failed: " + message);
        }
    }
}
