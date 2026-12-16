using System;
using System.Collections.Generic;
using System.Linq;
using Noddsay.Core;
using Noddsay.Nodleihi.Editor;
using Noddsay.Nodleihi.MapSelection;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static partial class ChristmasMapBuilder
    {
        public const string IslandName = "03 - Santa cottage on the snowy inlet";
        public const string IslandGround = "Frost cove snowfield";
        private const string ConceptPath = "Assets/_Project/Art/UI/MapSelection/Concepts/ChristmasConcept.png";
        private const string DestinationPath = "Assets/_Project/Settings/UI/MapSelection/Christmas.asset";
        /// <summary>The mist-covered future region moves one slot further along the map's +X route.</summary>
        public const float FutureRegionX = 104f;
        /// <summary>Binds the authored island illustration and stage to the Christmas destination card.</summary>
        [MenuItem("noddsay/Christmas/5 Add map selection card")]
        public static void AddMapCard()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            MapSelectionWorkspace.StopPreview();
            var concept = AssetDatabase.LoadAssetAtPath<Sprite>(ConceptPath);
            if (!concept) throw new InvalidOperationException("The Christmas destination needs its island illustration.");
            var destination = Destination(concept);
            // The selectable diorama and camera pose are authored directly in the world prefab.
            AddCard(destination);
            AssetDatabase.SaveAssets();
            Debug.Log("CHRISTMAS_MAP_CARD_READY");
        }

        private static MapDestination Destination(Sprite concept)
        {
            var stage = AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/_Project/Settings/Stages/Stage03_Christmas.asset")
                ?? throw new InvalidOperationException("Run step 3 first: Stage03_Christmas definition is missing.");
            var data = AssetDatabase.LoadAssetAtPath<MapDestination>(DestinationPath);
            if (!data)
            {
                data = ScriptableObject.CreateInstance<MapDestination>();
                data.title = stage.displayName;
                data.description = stage.courseNote;
                data.region = stage.displayName;
                data.cardSubtitle = stage.courseNote;
                data.accent = new Color(.85f, .31f, .36f);
                AssetDatabase.CreateAsset(data, DestinationPath);
            }
            data.conceptImage = concept;
            data.stage = stage;
            EditorUtility.SetDirty(data);
            return data;
        }

        // ---------- destination card ----------

        private static void AddCard(MapDestination destination)
        {
            var page = PrefabUtility.LoadPrefabContents(MapSelectionBuilder.PagePath);
            try
            {
                var view = page.GetComponent<MapSelectionPresentation>();
                int index = Array.IndexOf(view.destinations, destination);
                Transform card;
                if (index >= 0) card = view.cards[index].transform;
                else
                {
                    index = view.cards.Length;
                    var source = view.cards[index - 1].transform;
                    card = Object.Instantiate(source.gameObject, source.parent).transform;
                    card.name = destination.name;
                    card.SetSiblingIndex(source.GetSiblingIndex() + 1);
                    view.destinations = view.destinations.Append(destination).ToArray();
                    view.cards = view.cards.Append(card.GetComponent<Button>()).ToArray();
                    view.cardBorders = view.cardBorders.Append(card.Find("Visual/Selection rim").GetComponent<Graphic>()).ToArray();
                    view.cardStates = view.cardStates.Append(card.Find("Visual/State").GetComponent<TMP_Text>()).ToArray();
                }
                card.Find("Visual/Concept mask/Concept").GetComponent<Image>().sprite = destination.conceptImage;
                string regionLabel = $"{index + 1:00}  {destination.region}";
                string futureLabel = $"{view.destinations.Length + 1:00}  미발견";
                card.Find("Visual/Region badge/Region").GetComponent<TMP_Text>().text = regionLabel;
                card.Find("Visual/Caption").GetComponent<TMP_Text>().text = destination.title;
                card.Find("Visual/State").GetComponent<TMP_Text>().text = destination.cardSubtitle;
                var future = page.GetComponentsInChildren<Transform>(true).First(t => t.name == "Uncharted");
                var futureBadge = future.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(t => t.name == "Region");
                if (futureBadge) futureBadge.text = futureLabel;
                string glyphs = destination.title + destination.description + regionLabel + futureLabel + destination.cardSubtitle;
                foreach (var font in page.GetComponentsInChildren<TMP_Text>(true).Select(t => t.font).Where(f => f).Distinct())
                {
                    font.TryAddCharacters(glyphs);
                    foreach (var fallback in font.fallbackFontAssetTable ?? new List<TMP_FontAsset>()) if (fallback) fallback.TryAddCharacters(glyphs);
                    EditorUtility.SetDirty(font);
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)card.parent);
                var scroll = page.GetComponentInChildren<MapDestinationScroll>(true);
                if (scroll) scroll.Refresh();
                EditorUtility.SetDirty(view);
                PrefabUtility.SaveAsPrefabAsset(page, MapSelectionBuilder.PagePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
        }
    }
}
