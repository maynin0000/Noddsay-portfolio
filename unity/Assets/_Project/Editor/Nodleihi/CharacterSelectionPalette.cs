using System;
using System.Linq;
using Noddsay.Nodleihi.Characters;
using Noddsay.Nodleihi.MapSelection;
using Noddsay.Nodleihi.UI;
using Noddsay.StartScreen;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Applies the map screen's pack artwork without rebuilding character bindings or previews.</summary>
    public static class CharacterSelectionPalette
    {
        public const string PagePath = "Assets/_Project/Prefabs/UI/Nodleihi/Screens/02_Character.prefab";
        private const string Pack = "Assets/Hyper_Casual_UI/Sprites/";

        [MenuItem("noddsay/UI/Apply Character Hyper Casual UI")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            CharacterSelectionSkinning.Ensure();
            var page = PrefabUtility.LoadPrefabContents(PagePath);
            try
            {
                Configure(page);
                var texts=page.GetComponentsInChildren<TMP_Text>(true);
                string names=string.Concat(Enumerable.Range(1,8).Select(i=>AssetDatabase.LoadAssetAtPath<NodleihiCharacter>($"Assets/_Project/Settings/Characters/Nodleihi/Character{i:00}.asset").displayName));
                string characters=string.Concat(texts.Select(t=>t.text))+names+"0123456789P맵 선택하기명 선택완료변경";
                foreach(var font in texts.Select(t=>t.font).Where(f=>f).Distinct())
                {
                    string needed=new string(characters.Where(c=>!char.IsWhiteSpace(c)&&!font.HasCharacter(c)).Distinct().ToArray());
                    if(needed.Length>0) font.TryAddCharacters(needed,out _);
                    string missing=new string(needed.Where(c=>!font.HasCharacter(c)).ToArray());
                    if(!string.IsNullOrWhiteSpace(missing)) throw new InvalidOperationException("Character UI font is missing glyphs: "+font.name+" / "+missing);
                    AssetDatabase.SaveAssetIfDirty(font);
                }
                foreach(var text in texts) { text.isOrthographic=true; text.overflowMode=TextOverflowModes.Truncate; }
                PrefabUtility.SaveAsPrefabAsset(page, PagePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
        }

        public static void Configure(GameObject page)
        {
            var panel = Sprite("Panel_Sprites/Claim reward popup.png", 20);
            var card = Sprite("Panel_Sprites/New Loot! box.png", 15);
            var outline = Sprite("Panel_Sprites/Daily Reward pannel.png", 20);
            foreach (string name in new[] { "Header", "Team0", "Team1", "Roster" })
                Board(page.transform.Find(name), panel);

            for (int i = 0; i < 8; i++)
            {
                var root = page.transform.Find("Roster/Card" + i);
                SelectableBoard(root, card, outline);
                var owner = root.Find("Owner").GetComponent<TMP_Text>();
                var strip = root.Find("Owner backing") as RectTransform;
                if (!strip) strip = NodleihiUi.Node(root, "Owner backing", 8, 72, 164, 27);
                var backing = strip.GetComponent<Image>() ?? strip.gameObject.AddComponent<Image>();
                backing.sprite = card; backing.type = Image.Type.Sliced;
                backing.color = NodleihiUi.Hex("18BDA7"); backing.raycastTarget = false;
                strip.SetAsLastSibling();
                owner.transform.SetAsLastSibling();
                owner.rectTransform.anchoredPosition = new Vector2(10, -72);
                owner.rectTransform.sizeDelta = new Vector2(160, 27);
                owner.color = NodleihiUi.Navy;
                strip.gameObject.SetActive(false);
            }
            for (int i = 0; i < 4; i++) SelectableBoard(page.transform.Find("Slot" + i), card, outline);

            Action(page.transform.Find("Confirm"), true);
            Action(page.transform.Find("Map"), true);
            Action(page.transform.Find("Back"), false);
            var random = page.transform.Find("Random");
            var oldArrows = random.GetComponent<NodleihiRandomGraphic>();
            if (oldArrows) Object.DestroyImmediate(oldArrows);
            var label = random.Find("Label").GetComponent<TMP_Text>();
            label.text = "랜덤"; label.fontSize = 16;
            Action(random, false);
            var randomRect = (RectTransform)random;
            // Keep this action alongside confirm, with a full-height pack face and a matching hit area.
            randomRect.anchoredPosition = new Vector2(796, -624.5f);
            randomRect.sizeDelta = new Vector2(94, 51);
            var feedback = random.GetComponent<MapButtonFeedback>();
            MapSelectionButtonPalette.Apply(random.GetComponent<Button>(), false);
            SetRect(label.rectTransform, 36, 8, 50, 35);
            var iconRect = random.Find("Pack shuffle") as RectTransform;
            if (!iconRect) iconRect = NodleihiUi.Node(random, "Pack shuffle", 10, 13, 24, 24);
            var icon = iconRect.GetComponent<Image>() ?? iconRect.gameObject.AddComponent<Image>();
            icon.sprite = Sprite("Icons/codicon_debug-restart.png", 0); icon.color = Color.white;
            icon.preserveAspect = true; icon.raycastTarget = false;
            feedback.foregrounds = new Graphic[] { label };
            CharacterSelectionLayout.Configure(page);
        }

        private static Image Board(Transform root, Sprite sprite)
        {
            var oldRoot = root.GetComponent<RoundedPanel>();
            if (oldRoot) Object.DestroyImmediate(oldRoot);
            foreach (string name in new[] { "Wood", "Wood highlight", "Wood peg 0", "Wood peg 1", "Wood peg 2", "Wood peg 3", "Rope and grain" })
            {
                var old = root.Find(name);
                if (old) Object.DestroyImmediate(old.gameObject);
            }
            var rect = (RectTransform)root;
            var faceRect = root.Find("Face") as RectTransform;
            if (!faceRect) faceRect = NodleihiUi.Node(root, "Face", 0, 0, rect.rect.width, rect.rect.height);
            var oldFace = faceRect.GetComponent<RoundedPanel>();
            if (oldFace) Object.DestroyImmediate(oldFace);
            var face = faceRect.GetComponent<Image>() ?? faceRect.gameObject.AddComponent<Image>();
            face.sprite = sprite; face.type = Image.Type.Sliced; face.color = Color.white;
            face.pixelsPerUnitMultiplier = 1; face.raycastTarget = root.GetComponent<Button>() != null;
            SetRect(faceRect, 0, 0, rect.rect.width, rect.rect.height);
            faceRect.SetAsFirstSibling();
            return face;
        }

        private static void SelectableBoard(Transform root, Sprite card, Sprite outline)
        {
            var face = Board(root, card);
            var rect = (RectTransform)root;
            var borderRect = root.Find("Selection border") as RectTransform;
            if (!borderRect) borderRect = NodleihiUi.Node(root, "Selection border", -3, -3, rect.rect.width + 6, rect.rect.height + 6);
            var border = borderRect.GetComponent<Image>() ?? borderRect.gameObject.AddComponent<Image>();
            border.sprite = outline; border.type = Image.Type.Sliced; border.color = Color.clear; border.raycastTarget = false;
            borderRect.SetAsFirstSibling();
            var feedback = Feedback(root, face);
            feedback.border = border;
            feedback.normalBorder = feedback.disabledBorder = Color.clear;
            feedback.hoverBorder = new Color(1, 1, 1, .6f); feedback.selectedBorder = Color.white;
            feedback.normalFace = feedback.selectedFace = feedback.hoverFace = Color.white;
            feedback.disabledFace = new Color(.88f, .91f, .93f, 1);
            feedback.selectedScale = 1.015f; feedback.hoverScale = 1.01f;
            feedback.selectedOffset = feedback.hoverOffset = Vector2.zero;
            feedback.pressedOffset = new Vector2(0, -1);
            feedback.selectionPopAmount = .015f;
        }

        private static void Action(Transform root, bool primary)
        {
            var face = Board(root, null);
            var feedback = Feedback(root, face);
            feedback.hoverScale = 1.025f; feedback.hoverOffset = new Vector2(0, 1);
            feedback.pressedOffset = new Vector2(0, -1);
            MapSelectionButtonPalette.Apply(root.GetComponent<Button>(), primary);
        }

        private static MapButtonFeedback Feedback(Transform root, Image face)
        {
            var rect = (RectTransform)root;
            // Centre the pivot without moving the authored top-left corner or any child.
            if (rect.pivot != new Vector2(.5f, .5f))
            {
                var delta = new Vector2(.5f - rect.pivot.x, .5f - rect.pivot.y);
                rect.anchoredPosition += Vector2.Scale(Vector2.Scale(delta, rect.rect.size), rect.localScale);
                rect.pivot = new Vector2(.5f, .5f);
            }
            var button = root.GetComponent<Button>(); button.targetGraphic = face;
            var feedback = root.GetComponent<MapButtonFeedback>() ?? root.gameObject.AddComponent<MapButtonFeedback>();
            feedback.Configure(button, face, null, null, rect);
            return feedback;
        }

        private static Sprite Sprite(string relative, int border)
        {
            string path = Pack + relative;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new InvalidOperationException("Missing Hyper Casual UI asset: " + path);
            var slice = Vector4.one * border;
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteBorder != slice || importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.spriteBorder = slice; importer.mipmapEnabled = false; importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void SetRect(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height);
        }
    }
}
