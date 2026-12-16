using Noddsay.Gameplay;
using UnityEngine;

namespace Noddsay.Nodleihi.Characters
{
    /// <summary>Seats the selected riding models on a race raft through its explicit <see cref="RaftCrew"/> seats; physics and side input stay untouched.</summary>
    public static class NodleihiRaftCharacters
    {
        /// <summary>Applies picks[team*2 + side] to the raft's left/right seat. Returns false when a seat could not be filled.</summary>
        public static bool Apply(KeyboardRowingBoat boat, NodleihiCharacter[] catalog, int[] picks, int team)
        {
            if (boat == null || catalog == null || picks == null) return false;
            var crew = boat.GetComponent<RaftCrew>();
            bool complete = true;
            for (int side = 0; side < 2; side++)
            {
                int player = team * 2 + side;
                int choice = player < picks.Length ? picks[player] : -1;
                var definition = choice >= 0 && choice < catalog.Length ? catalog[choice] : null;
                if (definition == null || !definition.rowerPrefab) { complete = false; continue; }
                if (crew != null && crew.Seat(side) != null)
                {
                    try { crew.Select(side, definition.rowerPrefab); }
                    catch (System.ArgumentException e) { Debug.LogWarning("[Nodleihi] " + definition.displayName + ": " + e.Message, boat); complete = false; continue; }
                    var instance = crew.CharacterInstance(side);
                    if (instance) instance.name = (player + 1) + "P · " + definition.displayName;
                    continue;
                }
                // Rafts without a RaftCrew (older prefabs): replace the figure under the matching RaftRider seat.
                complete &= SeatWithoutCrew(boat, side, definition, player);
            }
            return complete;
        }

        private static bool SeatWithoutCrew(KeyboardRowingBoat boat, int side, NodleihiCharacter definition, int player)
        {
            foreach (var seat in boat.GetComponentsInChildren<RaftRider>(true))
            {
                if ((int)seat.Side != side) continue;
                foreach (var old in seat.GetComponentsInChildren<Animator>(true)) { old.gameObject.SetActive(false); Object.Destroy(old.gameObject); }
                var figure = Object.Instantiate(definition.rowerPrefab, seat.transform, false);
                figure.name = (player + 1) + "P · " + definition.displayName;
                foreach (var collider in figure.GetComponentsInChildren<Collider>()) collider.enabled = false;
                seat.RefreshCharacter();
                return true;
            }
            return false;
        }
    }
}
