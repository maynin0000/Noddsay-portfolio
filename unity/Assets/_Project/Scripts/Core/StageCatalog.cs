using UnityEngine;

namespace Noddsay.Core
{
    /// <summary>Ordered list of playable maps for the map-select screen. Adding a map is data, not flow code.</summary>
    [CreateAssetMenu(fileName = "StageCatalog", menuName = "noddsay/Stage Catalog")]
    public sealed class StageCatalog : ScriptableObject
    {
        [SerializeField] private StageDefinition[] stages = new StageDefinition[0];
        public StageDefinition[] Stages => stages;
        public int Count => stages != null ? stages.Length : 0;
        public StageDefinition At(int index) => stages != null && index >= 0 && index < stages.Length ? stages[index] : null;

        /// <summary>The local stage registered under a server sceneKey, or null when the server content is not mapped.</summary>
        public StageDefinition FindByServerSceneKey(string sceneKey)
        {
            if (string.IsNullOrWhiteSpace(sceneKey) || stages == null) return null;
            foreach (var stage in stages)
                if (stage != null && stage.IsRegisteredOnServer && stage.serverSceneKey == sceneKey) return stage;
            return null;
        }
    }
}
