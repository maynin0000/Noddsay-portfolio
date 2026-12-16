using UnityEngine;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>Keeps the authored world visible in the editor and dormant until its product page opens.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(MapDioramaRig)), DefaultExecutionOrder(-200)]
    public sealed class MapSelectionSceneWorld : MonoBehaviour
    {
        public MapSelectionPresentation owner;

        private void Awake()
        {
            if (!Application.isPlaying || owner && owner.isActiveAndEnabled) return;
            // The map page starts inactive on the title, so its Awake cannot perform this cleanup.
            var rig = GetComponent<MapDioramaRig>();
            if (rig.lens)
            {
                rig.lens.enabled = false;
                rig.lens.targetTexture = null;
            }
            gameObject.SetActive(false);
        }
    }
}
