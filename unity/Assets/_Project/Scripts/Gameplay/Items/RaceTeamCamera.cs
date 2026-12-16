using UnityEngine;

namespace Noddsay.Gameplay
{
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class RaceTeamCamera : MonoBehaviour
    {
        [SerializeField] private ItemInventory inventory;
        public RaceTeamDefinition Team => inventory != null ? inventory.Team : null;
        public void Configure(ItemInventory value) => inventory = value;
    }
}
