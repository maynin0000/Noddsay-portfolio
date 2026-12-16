using System;
using UnityEngine;

namespace Noddsay.Gameplay
{
    [CreateAssetMenu(menuName = "noddsay/Rower Character Catalog")]
    public sealed class RowerCharacterCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string id;
            public GameObject prefab;
        }

        [SerializeField] private Entry[] characters = Array.Empty<Entry>();
        public Entry[] Characters => characters;
        public GameObject Find(string id)
        {
            foreach (var entry in characters)
                if (entry != null && entry.id == id) return entry.prefab;
            return null;
        }
        public void Configure(Entry[] entries) => characters = entries;
    }
}
