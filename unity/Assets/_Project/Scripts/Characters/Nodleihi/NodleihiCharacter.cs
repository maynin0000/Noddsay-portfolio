using UnityEngine;

namespace Noddsay.Nodleihi.Characters
{
    /// <summary>
    /// One selectable character: the selection-screen model, the portrait and the riding model that boards the
    /// race raft. The server catalog is linked explicitly through <see cref="assetKey"/>; array order and display
    /// names are never used as identifiers.
    /// </summary>
    [CreateAssetMenu(menuName = "Noddsay/Nodleihi/Character")]
    public sealed class NodleihiCharacter : ScriptableObject
    {
        [Tooltip("Local id used offline (final-01 …). Not a server id.")]
        public string characterId;
        public string displayName;
        [Tooltip("assetKey of the server character catalog entry that this definition represents. " +
                 "Empty = not registered on the server: the card stays locked in server mode instead of guessing an id.")]
        public string assetKey = "";
        public Sprite portrait;
        [Tooltip("Whole-figure studio render that stands on the ranking podium.")]
        public Sprite standing;
        public GameObject modelPrefab;
        [Tooltip("Humanoid riding model (Prefabs/Characters/Nodleihi/Rowers, the approved fixed models) that RaftCrew seats on the race raft.")]
        public GameObject rowerPrefab;
        public Bounds previewBounds;
        public Vector3 previewEuler;
        public float previewScale = 1f;
        [Header("Result-only sad expression (original selection and race models are unchanged)")]
        public Mesh defeatExpressionMesh;
        [Tooltip("Authored mouth region in selection-model coordinates; used by the scoped expression mesh generator.")]
        public Bounds defeatMouthRegion;
        [Tooltip("Lower edge of each eye in selection-model coordinates, where the result screen's flowing tears start. " +
                 "A one-eyed character lists the two lower corners of its single eye.")]
        public Vector3[] defeatTearOrigins = new Vector3[0];

        public bool IsRegisteredOnServer => !string.IsNullOrWhiteSpace(assetKey);
    }
}
