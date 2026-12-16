using UnityEngine;

namespace Noddsay.Gameplay
{
    [CreateAssetMenu(menuName = "noddsay/Vision Race Settings")]
    public sealed class VisionRaceSettings : ScriptableObject
    {
        public GameObject boatPrefab;
        public GameObject cameraPrefab;
        public GameObject inputPrefab;
        public RowerCharacterCatalog characters;
        public RaceTeamDefinition[] teams;
        [Tooltip("1P, 2P, 3P, 4P character IDs in the catalog.")]
        public string[] defaultCharacters = { "char-01", "char-02", "char-03", "char-04" };
        [Min(0)] public float startDistance = 7f;
        [Min(0)] public float teamSpacing = 8f;
        public RaceViewMode defaultView = RaceViewMode.Split;
    }
}
