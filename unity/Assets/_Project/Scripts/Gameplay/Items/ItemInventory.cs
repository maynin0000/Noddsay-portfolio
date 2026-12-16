using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// Holds up to three race items and resolves a deterministic-looking roulette after a mystery box is collected.
    /// Effect activation is deliberately separate: this component is only the shared pickup and inventory state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ItemInventory : MonoBehaviour
    {
        [SerializeField] private RaceTeamDefinition team;
        public RaceTeamDefinition Team { get => team; set => team = value; }
        [SerializeField, Min(0.2f)] private float rouletteSeconds = 1.45f;
        [SerializeField, Range(1, RaceItems.MaximumHeld)] private int maximumItems = RaceItems.MaximumHeld;

        private RaceItemType pendingItem = RaceItemType.None;
        private float rouletteStartedAt = -100f;
        private bool rouletteRolling;
        private readonly List<RaceItemType> heldItems = new List<RaceItemType>(RaceItems.MaximumHeld);

        public RaceItemType LastAwardedItem { get; private set; } = RaceItemType.None;
        public float LastAwardedAt { get; private set; } = -100f;
        public bool IsRouletteRolling => rouletteRolling;
        public float RouletteProgress => rouletteRolling ? Mathf.Clamp01((Time.time - rouletteStartedAt) / rouletteSeconds) : 1f;
        public int Capacity => maximumItems;
        public int Count => heldItems.Count;
        public bool HasCapacity => heldItems.Count < maximumItems;
        public RaceItemType ItemAt(int index) => index >= 0 && index < heldItems.Count ? heldItems[index] : RaceItemType.None;

        /// <summary>The item currently centered in the moving roulette strip. It always lands on <see cref="pendingItem"/>.</summary>
        public RaceItemType RoulettePreviewItem
        {
            get
            {
                if (!rouletteRolling) return heldItems.Count > 0 ? heldItems[heldItems.Count - 1] : RaceItemType.None;
                const int turns = 18;
                int elapsedSteps = Mathf.FloorToInt(Mathf.SmoothStep(0f, turns, RouletteProgress));
                int remaining = turns - elapsedSteps;
                return RaceItems.Offset(pendingItem, -remaining);
            }
        }

        /// <summary>Starts the roulette only while at least one of the three inventory slots is free.</summary>
        public bool TryCollectRandom()
        {
            if (!isActiveAndEnabled || rouletteRolling || !HasCapacity) return false;
            pendingItem = RaceItems.Pick(Random.value); // wings 20% · siren 20% · lightning arrow 60%
            rouletteStartedAt = Time.time;
            rouletteRolling = true;
            return true;
        }

        /// <summary>Reserved for the later item-effect system; returns and removes the oldest stored item.</summary>
        public bool TryTakeOldest(out RaceItemType item)
        {
            if (heldItems.Count == 0)
            {
                item = RaceItemType.None;
                return false;
            }
            item = heldItems[0];
            heldItems.RemoveAt(0);
            return true;
        }

        private void Update()
        {
            if (!rouletteRolling || RouletteProgress < 1f) return;
            rouletteRolling = false;
            heldItems.Add(pendingItem);
            LastAwardedItem = pendingItem;
            LastAwardedAt = Time.time;
            pendingItem = RaceItemType.None;
        }

        private void OnValidate()
        {
            maximumItems = Mathf.Clamp(maximumItems, 1, RaceItems.MaximumHeld);
            rouletteSeconds = Mathf.Max(.2f, rouletteSeconds);
        }
    }
}
