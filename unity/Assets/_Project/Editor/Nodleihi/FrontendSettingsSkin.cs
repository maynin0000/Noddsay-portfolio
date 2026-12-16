using System.Linq;
using Noddsay.Nodleihi.MapSelection;
using Noddsay.Nodleihi.UI;
using Noddsay.StartScreen;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>The settings dialog shares the character/map pack panels and button feedback.</summary>
    public static class FrontendSettingsSkin
    {
        private const string Pack = "Assets/Hyper_Casual_UI/Sprites/";

        public static void Apply(FrontendSettingsView view)
        {
            var board = view.modal.transform.Find("SettingsBoard");
            RemoveWood(board);
            var face = Face(board, "Face");
            face.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Pack + "Panel_Sprites/Claim reward popup.png");
            face.type = Image.Type.Sliced;
            face.pixelsPerUnitMultiplier = 1;
            face.transform.SetAsFirstSibling();
            board.Find("SoundRow").gameObject.SetActive(false);

            var device = view.cameraName.transform.parent;
            var oldWell = device.GetComponent<RoundedPanel>();
            if (oldWell) Object.DestroyImmediate(oldWell);
            var well = device.GetComponent<Image>();
            if (!well) well = device.gameObject.AddComponent<Image>();
            well.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Pack + "Panel_Sprites/New Loot! box.png");
            well.type = Image.Type.Sliced; well.color = Color.white; well.raycastTarget = false;

            foreach (var label in board.GetComponentsInChildren<TMP_Text>(true))
            {
                label.color = NodleihiUi.Navy;
                label.fontSharedMaterial = label.font.material;
            }
            board.GetComponentsInChildren<TMP_Text>(true).First(text => text.name == "Subtitle").color = new Color(.27f, .36f, .4f, 1);
            view.cameraHint.color = new Color(.27f, .36f, .4f, 1);
            view.cameraName.enableAutoSizing = true;
            view.cameraName.fontSizeMin = 14; view.cameraName.fontSizeMax = 21;

            foreach (var button in new[] { view.soundOn, view.soundOff, view.previousCamera, view.nextCamera, view.quit, view.home, view.tutorial, view.close })
                Action(button, button == view.tutorial);

            // The selected sound option is disabled by the existing sound logic: render it in gold.
            foreach (var button in new[] { view.soundOn, view.soundOff })
            {
                var feedback = button.GetComponent<MapButtonFeedback>();
                feedback.disabledSprite = feedback.normalSprite;
                feedback.disabledFace = Color.white;
                feedback.disabledForeground = NodleihiUi.Navy;
            }
            var quitFeedback = view.quit.GetComponent<MapButtonFeedback>();
            quitFeedback.normalForeground = NodleihiUi.Hex("A62D37");
            foreach (var text in view.quit.GetComponentsInChildren<TMP_Text>(true)) text.color = quitFeedback.normalForeground;

            Arrow(view.previousCamera, true); Arrow(view.nextCamera, false);
            var closeFeedback = view.close.GetComponent<MapButtonFeedback>();
            closeFeedback.normalSprite = closeFeedback.disabledSprite = AssetDatabase.LoadAssetAtPath<Sprite>(Pack + "Icons/Cross.png");
            closeFeedback.normalMaterial = closeFeedback.disabledMaterial = null;
            var closeFace = (Image)closeFeedback.face;
            closeFace.sprite = closeFeedback.normalSprite; closeFace.material = null;
            closeFace.type = Image.Type.Simple; closeFace.preserveAspect = true;
            view.close.GetComponentInChildren<TMP_Text>(true).gameObject.SetActive(false);
            closeFeedback.foregrounds = new Graphic[0];
            EditorUtility.SetDirty(view);
        }

        internal static void Action(Button button, bool primary)
        {
            RemoveWood(button.transform);
            var visual = button.transform.Find("Visual") as RectTransform;
            if (!visual) visual = NodleihiUi.Node(button.transform, "Visual", 0, 0, 1, 1);
            Stretch(visual);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.transform.SetParent(visual, false);
            Stretch(label.rectTransform, 12, 5);
            label.fontSize = 21;
            var oldFace = button.transform.Find("Face");
            if (oldFace) Object.DestroyImmediate(oldFace.gameObject);
            var face = Face(visual, "Face");
            face.transform.SetAsFirstSibling();
            var feedback = button.GetComponent<MapButtonFeedback>();
            if (!feedback) feedback = button.gameObject.AddComponent<MapButtonFeedback>();
            feedback.Configure(button, face, null, null, visual);
            feedback.hoverScale = 1.025f; feedback.hoverOffset = new Vector2(0, 1);
            feedback.pressedOffset = new Vector2(0, -1); feedback.selectedScale = 1;
            feedback.selectedOffset = Vector2.zero;
            MapSelectionButtonPalette.Apply(button, primary);
            Stretch(face.rectTransform);
            face.raycastTarget = true;
        }

        internal static void Arrow(Button button, bool left)
        {
            button.GetComponentInChildren<TMP_Text>(true).gameObject.SetActive(false);
            var feedback = button.GetComponent<MapButtonFeedback>();
            var node = feedback.content.Find("Arrow") as RectTransform;
            if (!node) node = NodleihiUi.Node(feedback.content, "Arrow", 0, 0, 24, 24);
            node.anchorMin = node.anchorMax = node.pivot = new Vector2(.5f, .5f);
            node.anchoredPosition = Vector2.zero;
            var glyph = node.GetComponent<MapSelectionGlyph>();
            if (!glyph) glyph = node.gameObject.AddComponent<MapSelectionGlyph>();
            glyph.shape = MapSelectionGlyph.Shape.Back;
            glyph.raycastTarget = false; glyph.color = NodleihiUi.Navy;
            node.localScale = new Vector3(left ? 1 : -1, 1, 1);
            feedback.foregrounds = new Graphic[] { glyph };
        }

        private static Image Face(Transform parent, string name)
        {
            var rect = parent.Find(name) as RectTransform;
            if (!rect) rect = NodleihiUi.Node(parent, name, 0, 0, 1, 1);
            var old = rect.GetComponent<RoundedPanel>();
            if (old) Object.DestroyImmediate(old);
            var image = rect.GetComponent<Image>();
            if (!image) image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white; image.raycastTarget = false;
            image.gameObject.SetActive(true); Stretch(rect);
            return image;
        }

        private static void RemoveWood(Transform root)
        {
            var panel = root.GetComponent<RoundedPanel>();
            if (panel) Object.DestroyImmediate(panel);
            foreach (string name in new[] { "Wood", "Wood highlight", "Wood peg 0", "Wood peg 1", "Wood peg 2", "Wood peg 3", "Rope and grain" })
            {
                var child = root.Find(name);
                if (child) Object.DestroyImmediate(child.gameObject);
            }
        }

        private static void Stretch(RectTransform rect, float x = 0, float y = 0)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = new Vector2(x, y); rect.offsetMax = new Vector2(-x, -y);
            rect.localScale = Vector3.one;
        }
    }
}
