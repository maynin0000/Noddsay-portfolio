using System;
using System.Linq;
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
    /// <summary>Uses the same action hierarchy as the title and character pages: cream, gold and navy.</summary>
    public static class MapSelectionButtonPalette
    {
        [MenuItem("noddsay/Map Selection/Match frontend button colours")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            MapSelectionWorkspace.StopPreview();
            var page = PrefabUtility.LoadPrefabContents(MapSelectionBuilder.PagePath);
            try
            {
                var view = page.GetComponent<MapSelectionPresentation>();
                Apply(page.transform.Find("Back").GetComponent<Button>(),false);
                Apply(view.overviewButton,false);
                Apply(view.beginButton,true);
                PrefabUtility.SaveAsPrefabAsset(page,MapSelectionBuilder.PagePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
        }

        public static void Apply(Button button,bool primary,bool preserveFaceRect = false)
        {
            var feedback = button.GetComponent<MapButtonFeedback>();
            var visual = feedback.content;
            float width = ((RectTransform)button.transform).rect.width;
            float height = ((RectTransform)button.transform).rect.height;
            var faceRect = feedback.face.rectTransform;
            if (preserveFaceRect) { width = faceRect.rect.width; height = faceRect.rect.height; }
            if (feedback.face is RoundedPanel oldPanel) Object.DestroyImmediate(oldPanel);
            var face = faceRect.GetComponent<Image>();
            if (!face) face = faceRect.gameObject.AddComponent<Image>();
            feedback.face = face;
            if (!preserveFaceRect) SetRect(faceRect,0,0,width,height);

            // Preserve the pack's bevel, round end caps and shadow. Only the centre stretches.
            feedback.normalSprite = PackSprite("yellow.png",new Vector4(26,24,26,24));
            feedback.disabledSprite = PackSprite("GREY.png",new Vector4(26,24,26,24));
            feedback.normalMaterial = primary ? null : CreamMaterial();
            face.material = feedback.normalMaterial;
            face.sprite = feedback.normalSprite;
            face.type = Image.Type.Sliced;
            face.preserveAspect = false;
            face.pixelsPerUnitMultiplier = feedback.normalSprite.rect.height / height;
            feedback.normalFace = Color.white;
            feedback.hoverFace = Color.white;
            feedback.pressedFace = NodleihiUi.Hex("EFD8A7");
            feedback.disabledFace = new Color(.9f,.94f,.94f);
            feedback.disabledForeground = NodleihiUi.Cream;

            // Remove the previous hand-built backing when upgrading existing navigation buttons.
            foreach (string childName in new[] { "Palette shadow", "Wood edge", "Warm inset" })
            {
                var child = visual.Find(childName);
                if (child) Object.DestroyImmediate(child.gameObject);
            }
            feedback.shadow = null;
            feedback.face.color = feedback.normalFace;
            feedback.face.raycastTarget = true;
            button.targetGraphic = feedback.face;
            feedback.normalBorder = feedback.disabledBorder = new Color(1,1,1,0);
            feedback.hoverBorder = NodleihiUi.Hex("FFE3A0");
            if (!primary && feedback.border is RoundedPanel rim)
            {
                SetRect(rim.rectTransform,-2,-2,width+4,height+4);
                rim.radius = (height+4)*.5f;
            }
            feedback.foregrounds = visual.GetComponentsInChildren<Graphic>(true)
                .Where(graphic => graphic is TMP_Text || graphic is MapSelectionGlyph).ToArray();
            feedback.normalForeground = NodleihiUi.Navy;
            foreach (var foreground in feedback.foregrounds) foreground.color = feedback.normalForeground;
        }

        private static Material CreamMaterial()
        {
            const string path = "Assets/_Project/Art/UI/Nodleihi/PackButtonCream.mat";
            var shader = Shader.Find("Nodleihi/UI/Pack Button Palette");
            if (!shader) throw new InvalidOperationException("Pack button palette shader is missing.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(shader); AssetDatabase.CreateAsset(material,path); }
            material.shader = shader;
            material.SetColor("_ShadowColor",NodleihiUi.Hex("BAA579"));
            material.SetColor("_FaceColor",NodleihiUi.Cream);
            material.SetColor("_HighlightColor",NodleihiUi.Hex("FFFEF4"));
            material.SetVector("_LuminanceRange",new Vector4(.42f,.91f,0,0));
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Sprite PackSprite(string name,Vector4 border)
        {
            string path = "Assets/Hyper_Casual_UI/Sprites/Buttons/empty_buttons/" + name;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new InvalidOperationException("Import Hyper Casual UI Pack before styling buttons: " + path);
            if (importer.spriteBorder != border || importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.spriteBorder = border;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void SetRect(RectTransform rect,float x,float y,float width,float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
            rect.anchoredPosition = new Vector2(x,-y); rect.sizeDelta = new Vector2(width,height);
        }
    }
}
