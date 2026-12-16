using System;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>Two explicit seats, independent of hierarchy names and object search order.</summary>
    [DisallowMultipleComponent]
    public sealed class RaftCrew : MonoBehaviour
    {
        [SerializeField] private RaftRider[] seats = new RaftRider[2];
        [SerializeField] private GameObject[] characterPrefabs = new GameObject[2];
        [SerializeField] private GameObject[] instances = new GameObject[2];
        public RaftRider Seat(int side) => seats[side];
        public GameObject CharacterPrefab(int side) => characterPrefabs[side];
        public GameObject CharacterInstance(int side) => instances[side];

        public void BindSeat(int side, RaftRider seat, GameObject prefab, GameObject instance)
        {
            seats[side] = seat;
            characterPrefabs[side] = prefab;
            instances[side] = instance;
        }

        /// <summary>Call on Unity's main thread when applying a lobby selection.</summary>
        public void Select(int side, GameObject prefab)
        {
            if (side < 0 || side >= seats.Length || seats[side] == null || prefab == null)
                throw new ArgumentException("A character prefab and a configured seat are required.");
            var animator = prefab.GetComponent<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.isHuman)
                throw new ArgumentException("The character needs a valid Humanoid avatar.");
            if (characterPrefabs[side] == prefab && instances[side] != null) return;
            var next = Instantiate(prefab, seats[side].transform, false);
            if (instances[side] != null)
            {
                instances[side].SetActive(false);
                Destroy(instances[side]);
            }
            BindSeat(side, seats[side], prefab, next);
            seats[side].RefreshCharacter();
        }
    }
}
