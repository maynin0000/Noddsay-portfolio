using UnityEngine;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>Editor-only convenience for the dedicated sandbox. Product Frontend never contains this component.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class MapSelectionSandbox : MonoBehaviour
    {
        private void Start()
        {
#if UNITY_EDITOR
            var flow = GetComponent<NodleihiFlow>();
            if (!flow || !flow.IsOffline) return;
            flow.Navigate(NodleihiPage.Character);
            flow.RandomizeCharacters();
            flow.Navigate(NodleihiPage.Map);
#endif
        }
    }
}
