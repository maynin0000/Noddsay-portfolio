using Noddsay.Core;
using UnityEngine;

namespace Noddsay.Nodleihi.MapSelection
{
    [CreateAssetMenu(menuName = "noddsay/Map destination")]
    public sealed class MapDestination : ScriptableObject
    {
        public string title;
        public string region;
        public string cardSubtitle;
        [TextArea(2, 4)] public string description;
        public Sprite conceptImage;
        [Tooltip("Optional sky and moonlight for the map selection camera.")]
        public Material selectionSky;
        public Color lightTint = Color.white;
        [Range(0, 1)] public float lightStrength = 1f;
        public Color accent = Color.cyan;
        [Tooltip("Number of difficulty stars shown in the selected-destination badge.")]
        [Range(1, 3)] public int difficulty = 1;
        [Tooltip("Assign only when this destination has a playable stage registered in StageCatalog.")]
        public StageDefinition stage;
    }
}
