using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>Plays the saved glass-and-gold burst; the prefab owns its meshes, materials and motion.</summary>
    [DisallowMultipleComponent]
    public sealed class ItemBoxBreakBurst : MonoBehaviour
    {
        [SerializeField, Min(.1f)] private float lifetime = 1.2f;

        public static ItemBoxBreakBurst Spawn(ItemBoxBreakBurst prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab == null) return null;
            var burst = Instantiate(prefab, position, rotation);
            foreach (var particles in burst.GetComponentsInChildren<ParticleSystem>()) particles.Play();
            Destroy(burst.gameObject, burst.lifetime);
            return burst;
        }
    }
}
