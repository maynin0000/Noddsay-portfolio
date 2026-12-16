using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// Each team claims a gate once. A box one team takes vanishes for everybody, then refills after
    /// <see cref="RefillSeconds"/> for the teams that have not claimed the gate yet; the claiming team never sees it again.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ItemPickupZone : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float routeDistance;
        [SerializeField, Min(0f), Tooltip("Seconds after one team takes a box before it reappears for the teams that have not claimed this gate yet. 0 keeps a taken box gone for the race.")]
        private float refillSeconds = 5f;
        private readonly HashSet<RaceTeamDefinition> claimedTeams = new HashSet<RaceTeamDefinition>();
        private ItemPickupBox[] boxes;
        public float RouteDistance => routeDistance;
        public float RefillSeconds => refillSeconds;
        public bool IsClaimed => claimedTeams.Count > 0;
        public bool IsClaimedBy(RaceTeamDefinition team) => claimedTeams.Contains(team);

        public void Configure(float distance)
        {
            routeDistance = Mathf.Max(0f, distance);
            claimedTeams.Clear();
        }

        public bool TryClaim(ItemPickupBox source, ItemInventory inventory)
        {
            if (source == null || !source.IsAvailable || inventory == null || claimedTeams.Contains(inventory.Team)
                || source.GetComponentInParent<ItemPickupZone>() != this || !inventory.TryCollectRandom()) return false;
            claimedTeams.Add(inventory.Team);
            // The chosen box is gone for everybody until it refills; the other boxes stay collectable by other teams.
            source.TakeFromZone(refillSeconds);
            return true;
        }

        internal void RenderFor(RaceTeamDefinition team)
        {
            if (boxes == null) boxes = GetComponentsInChildren<ItemPickupBox>(true);
            bool claimed = IsClaimedBy(team);
            foreach (var box in boxes) if (box != null) box.SetVisibleForView(!claimed && box.IsAvailable);
        }

        internal void RestoreSharedView()
        {
            RenderFor(null);
        }
        private void OnEnable() => ItemPickupVisibility.Register(this);
        private void OnDisable() { ItemPickupVisibility.Unregister(this); RestoreSharedView(); }
    }
}
