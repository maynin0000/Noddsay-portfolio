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
    /// <summary>Editable 1280 x 720 character-versus composition, sharing the production page.</summary>
    public static class CharacterSelectionLayout
    {
        public static void Configure(GameObject page)
        {
            CharacterSelectionConcepts.Ensure();
            var root = page.transform;
            NodleihiUi.Font = root.Find("Slot0/State").GetComponent<TMP_Text>().font;
            NodleihiUi.Heading = root.Find("Header/Heading").GetComponent<TMP_Text>().font;
            var presentation = page.GetComponent<CharacterSelectionPresentation>() ?? page.AddComponent<CharacterSelectionPresentation>();
            var background = root.Find("Background");
            var oldImage = background.GetComponent<Image>(); if (oldImage) Object.DestroyImmediate(oldImage);
            var gradient = background.GetComponent<CharacterSelectionBackdrop>() ?? background.gameObject.AddComponent<CharacterSelectionBackdrop>();
            gradient.raycastTarget = false;
            gradient.backgroundTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/UI/Nodleihi/CharacterSelection/MapOverviewFallback.png");
            gradient.blurShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Project/Art/UI/MapSelection/Effects/MapNavigationBlur.shader");
            gradient.blurRadius = .35f;
            const string backdropMaterialPath = "Assets/_Project/Art/UI/Nodleihi/CharacterSelection/Backdrop.mat";
            var backdropMaterial = AssetDatabase.LoadAssetAtPath<Material>(backdropMaterialPath);
            if (!backdropMaterial)
            {
                backdropMaterial = new Material(Shader.Find("Nodleihi/UI/Character Backdrop"));
                AssetDatabase.CreateAsset(backdropMaterial, backdropMaterialPath);
            }
            gradient.material = backdropMaterial;
            gradient.RefreshBlur();
            var world = background.GetComponent<CharacterSelectionWorld>() ?? background.gameObject.AddComponent<CharacterSelectionWorld>();
            world.backdrop = gradient;
            world.worldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/Nodleihi/Screens/03_Map.prefab").GetComponent<MapSelectionPresentation>().worldPrefab;
            root.Find("Backdrop shade").gameObject.SetActive(false);
            for (int t = 0; t < 2; t++) presentation.teamHeaders[t] = TeamHeader(root.Find("Team" + t), t);
            root.Find("Header/Face").gameObject.SetActive(false);
            // Match the map page's title origin, type size and outlined white treatment.
            var overline = Caption(root, "Overline", "캐릭터 선택", 42, 30, 270, 20, 12, NodleihiUi.Hex("E4FFED"));
            overline.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Art/UI/MapSelection/Fonts/MapTitle.asset");
            overline.fontSharedMaterial = overline.font.material;
            overline.alignment = TextAlignmentOptions.MidlineLeft; overline.characterSpacing = 3;
            var overlineShadow = overline.GetComponent<Shadow>() ?? overline.gameObject.AddComponent<Shadow>();
            overlineShadow.effectColor = new Color(.03f,.17f,.22f,.42f); overlineShadow.effectDistance = new Vector2(1,-2);
            Place(root.Find("Header"), 40, 60, 460, 43);
            Text(root.Find("Header/Heading"), "누구와 함께할까요?", 0, 0, 460, 43, 31, Color.white);
            var heading = root.Find("Header/Heading").GetComponent<TMP_Text>();
            MapTitleTreatment(heading);
            heading.alignment = TextAlignmentOptions.MidlineLeft;
            heading.UpdateMeshPadding();
            Caption(root, "Selection subtitle", "", 390, 86, 500, 28, 17, NodleihiUi.Hex("637D8F")).gameObject.SetActive(false);
            var versus = Caption(root, "Versus", "VS", 586, 85, 108, 60, 44, NodleihiUi.Cream);
            versus.fontStyle = FontStyles.Italic;
            versus.gameObject.SetActive(false);
            Caption(root, "Left team", "TEAM 01", 25, 138, 385, 42, 25, NodleihiUi.Hex("B7E4FF"));
            Caption(root, "Right team", "TEAM 02", 870, 138, 385, 42, 25, NodleihiUi.Hex("FFD0C5"));
            Panel(root, "Left team line", 60, 184, 315, 3, NodleihiUi.Hex("86BDD6"), 1);
            Panel(root, "Right team line", 905, 184, 315, 3, NodleihiUi.Hex("E9B3A3"), 1);
            foreach(string name in new[]{"Left team","Right team","Left team line","Right team line"}) root.Find(name).gameObject.SetActive(false);
            Place(root.Find("TurnBadge"), 558, 610, 164, 34);
            var turnBadge = root.Find("TurnBadge").GetComponent<RoundedPanel>(); turnBadge.radius = 19;
            Place(root.Find("Turn"), 558, 610, 164, 34); root.Find("Turn").GetComponent<TMP_Text>().fontSize = 18;
            root.Find("TurnBadge").gameObject.SetActive(false); root.Find("Turn").gameObject.SetActive(false);

            var roster = root.Find("Roster"); Place(roster, 516, 137, 248, 476);
            var commonPanel = roster.Find("Face").GetComponent<Image>();
            commonPanel.gameObject.SetActive(true);
            commonPanel.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Hyper_Casual_UI/Sprites/Panel_Sprites/New Loot! box.png");
            commonPanel.color = new Color(.94f,.97f,1,1); commonPanel.material = null;
            Place(commonPanel.transform, 0, 0, 248, 476);
            commonPanel.raycastTarget = false;
            string[] colours = { "4F9BA7", "71B39E", "DA9C83", "9187B5", "DDBF7F", "BC8798", "74A1C4", "599AAC" };
            const string grayscalePath = "Assets/_Project/Art/UI/Nodleihi/CharacterSelection/SelectedThumbnail.mat";
            var grayscale = AssetDatabase.LoadAssetAtPath<Material>(grayscalePath);
            if (!grayscale)
            {
                grayscale = new Material(Shader.Find("Nodleihi/UI/Selected Character"));
                AssetDatabase.CreateAsset(grayscale, grayscalePath);
            }
            presentation.selectedThumbnailMaterial = grayscale;
            for (int c = 0; c < 8; c++)
            {
                var card = roster.Find("Card" + c); Place(card, 12 + c % 2 * 116, 10 + c / 2 * 116, 108, 108);
                var feedback = card.GetComponent<MapButtonFeedback>();
                presentation.thumbnailFeedback[c] = feedback;
                feedback.normalMaterial = feedback.disabledMaterial = null;
                var face = card.Find("Face").GetComponent<Image>();
                Place(face.transform, 0, 0, 108, 108); face.gameObject.SetActive(true);
                face.color = Color.white; face.material = null;
                var thumbnailGradient = face.GetComponent<CharacterThumbnailGradient>() ?? face.gameObject.AddComponent<CharacterThumbnailGradient>();
                Color accent = NodleihiUi.Hex(colours[c]);
                thumbnailGradient.topColor = Color.Lerp(accent, Color.white, .46f);
                thumbnailGradient.bottomColor = accent * new Color(.78f,.78f,.78f,1);
                face.SetVerticesDirty();
                feedback.normalFace = feedback.hoverFace = feedback.selectedFace = face.color;
                feedback.pressedFace = face.color * new Color(.9f,.9f,.9f,1);
                feedback.disabledFace = face.color; feedback.hoverScale = 1.035f; feedback.selectedScale = 1.035f;
                feedback.selectionPopAmount = .015f; feedback.selectedOffset = feedback.hoverOffset = Vector2.zero;
                var border = card.Find("Selection border"); Place(border, -3, -3, 114, 114);
                var portrait = (card.Find("Portrait") ?? card.Find("Portrait crop/Portrait")).GetComponent<Image>();
                portrait.sprite = CharacterSelectionConcepts.Portrait(c);
                portrait.material = null; presentation.portraits[c] = portrait;
                var crop = card.Find("Portrait crop") as RectTransform;
                if (!crop) crop = NodleihiUi.Node(card, "Portrait crop", 3, 3, 174, 96);
                Place(crop, 3, 3, 102, 102);
                // Keep the complete cutout visible as its hat and hair extend beyond the card.
                var mask = crop.GetComponent<RectMask2D>();
                if (mask) Object.DestroyImmediate(mask);
                portrait.transform.SetParent(crop, false);
                Place(portrait.transform, -10, -17, 122, 122);
                portrait.preserveAspect = true;
                portrait.raycastTarget = false;
                foreach (string name in new[] { "Owner", "Owner backing", "Number", "Label" })
                { var child = card.Find(name); if (child) child.gameObject.SetActive(false); }
                Text(card.Find("Owner"), "", 4, 82, 100, 22, 13, NodleihiUi.Navy);
                var token = Chip(card, "Player token", 22, 22, 64, 0);
                token.gameObject.SetActive(false); presentation.tokens[c] = token;
                token.transform.SetAsLastSibling();
            }
            for (int p = 0; p < 4; p++)
            {
                float x = new[] { 90f, 285f, 805f, 1000f }[p];
                float y = 214;
                float w = 190, h = 338;
                var slot = root.Find("Slot" + p); Place(slot, x, y, w, h);
                var feedback = slot.GetComponent<MapButtonFeedback>();
                var face = slot.Find("Face").GetComponent<Image>();
                Place(face.transform, 0, 0, w, h); face.color = Color.clear; face.sprite = null; face.material = null;
                feedback.normalSprite = feedback.disabledSprite = null; feedback.normalMaterial = null;
                feedback.normalFace = feedback.hoverFace = feedback.selectedFace = feedback.disabledFace = feedback.pressedFace = Color.clear;
                feedback.border = null; slot.Find("Selection border").gameObject.SetActive(false);
                feedback.hoverScale = 1.02f; feedback.selectedScale = 1; feedback.selectionPopAmount = 0;
                feedback.selectedOffset = feedback.hoverOffset = Vector2.zero;
                slot.Find("Player").gameObject.SetActive(true); slot.Find("Label").gameObject.SetActive(false);
                Text(slot.Find("Player"), (p + 1) + "P", 0, 0, w, 30, 23, Color.Lerp(CharacterPlayerToken.PlayerColor(p),Color.white,.6f));
                MapTitleTreatment(slot.Find("Player").GetComponent<TMP_Text>());
                float modelHeight = h - 73, modelWidth = 240;
                Place(slot.Find("Model"), (w - modelWidth) / 2, 30, modelWidth, modelHeight);
                Place(slot.Find("Portrait"), (w - modelWidth) / 2, 30, modelWidth, modelHeight);
                var model = slot.Find("Model").GetComponent<RawImage>(); model.color = Color.white;
                const string compositePath = "Assets/_Project/Art/UI/Nodleihi/CharacterSelection/CharacterPreview.mat";
                var composite = AssetDatabase.LoadAssetAtPath<Material>(compositePath);
                if (!composite)
                {
                    composite = new Material(Shader.Find("Nodleihi/UI/Character Preview"));
                    AssetDatabase.CreateAsset(composite, compositePath);
                }
                model.material = composite;
                var rimColor=new Color(1,.97f,.85f,.22f);
                if(composite.GetColor("_RimColor")!=rimColor)
                {
                    composite.SetColor("_RimColor",rimColor);
                    EditorUtility.SetDirty(composite);AssetDatabase.SaveAssetIfDirty(composite);
                }
                var effects=model.GetComponent<CharacterPreviewEffects>() ?? model.gameObject.AddComponent<CharacterPreviewEffects>();
                effects.blurShader=gradient.blurShader;
                var preview = model.GetComponent<NodleihiCharacterPreview>();
                presentation.models[p] = preview;
                preview.facingYaw = p < 2 ? 14 : -14; preview.revealSpinDegrees = 360;
                preview.revealSpinSeconds = .7f; preview.heightFill = .88f; preview.groundLine = .035f;
                preview.studioShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Project/Art/UI/Nodleihi/CharacterSelection/CharacterStudio.shader");
                model.gameObject.SetActive(false); slot.Find("Portrait").gameObject.SetActive(false);
                var pad = slot.Find("Foot light"); if (pad) Object.DestroyImmediate(pad.gameObject);
                var haloRect = slot.Find("Character halo") as RectTransform;
                if (!haloRect) haloRect = NodleihiUi.Node(slot, "Character halo", -30, 5, 250, 310);
                Place(haloRect, -15, -32, 220, 390);
                var halo = haloRect.GetComponent<CharacterSelectionHalo>() ?? haloRect.gameObject.AddComponent<CharacterSelectionHalo>();
                // The preview material now follows the actual model alpha for its rim and cast shadow.
                halo.color = Color.clear; halo.falloff = 3.5f; halo.raycastTarget = false;
                halo.gameObject.SetActive(false); halo.transform.SetSiblingIndex(1); presentation.halos[p] = halo;
                var shadowRect = slot.Find("Ground shadow") as RectTransform;
                if (!shadowRect) shadowRect = NodleihiUi.Node(slot,"Ground shadow",35,285,120,24);
                Place(shadowRect,30,285,130,30);
                var groundShadow=shadowRect.GetComponent<CharacterSelectionHalo>() ?? shadowRect.gameObject.AddComponent<CharacterSelectionHalo>();
                groundShadow.color=new Color(.025f,.045f,.075f,.70f);groundShadow.raycastTarget=false;
                groundShadow.falloff=2.1f;
                groundShadow.gameObject.SetActive(false);groundShadow.transform.SetSiblingIndex(1);presentation.groundShadows[p]=groundShadow;
                var oldChip = slot.Find("Seat player"); if (oldChip) Object.DestroyImmediate(oldChip.gameObject);
                presentation.names[p] = Caption(slot, "Character name", "", 0, h - 32, w, 32, 24, Color.white);
                MapTitleTreatment(presentation.names[p]);
                Text(slot.Find("State"), "썸네일에서 골라 주세요", 0, h - 12, w, 20, 11, NodleihiUi.Hex("E3E5E1"));
                slot.Find("State").gameObject.SetActive(false);
                var oldEmpty = slot.Find("Empty seat"); if (oldEmpty) oldEmpty.gameObject.SetActive(false);
                var silhouette = slot.Find("Empty silhouette") as RectTransform;
                if (!silhouette) silhouette = NodleihiUi.Node(slot, "Empty silhouette", 15, 40, 160, 240);
                Place(silhouette, 15, 40, 160, 240);
                var shape = silhouette.GetComponent<CharacterEmptySilhouette>() ?? silhouette.gameObject.AddComponent<CharacterEmptySilhouette>();
                shape.color = new Color(.95f,.98f,1,.26f);
                shape.raycastTarget = false; silhouette.gameObject.SetActive(true);
                presentation.emptySeats[p] = silhouette.gameObject;
                var confirm = slot.Find("Confirm" + p);
                if (confirm) Object.DestroyImmediate(confirm.gameObject);
            }
            // The centre list stays above the opposing figures. A single footer aligns all actions.
            roster.SetAsLastSibling();
            presentation.hint = Caption(root, "Selection hint", "썸네일을 다시 누르면 선택이 해제돼요", 400, 706, 480, 14, 11, NodleihiUi.Cream);
            presentation.hint.gameObject.SetActive(false);
            Action(root.Find("Back"), 40, 652, 148, 44, false, "처음으로", 17);
            Action(root.Find("Random"), 584, 645, 112, 51, false, "랜덤", 17);
            root.Find("Confirm").gameObject.SetActive(false);
            Action(root.Find("Map"), 988, 645, 252, 51, true, "맵 선택하기", 19);
            Place(root.Find("Random/Pack shuffle"), 12, 14, 22, 22);
            Place(root.Find("Random/Label"), 34, 9, 68, 33);
            root.Find("Random/Pack shuffle").SetAsLastSibling();
        }

        private static CharacterTeamHeader TeamHeader(Transform root, int team)
        {
            root.gameObject.SetActive(true); Place(root, team == 0 ? 90 : 805, 146, 385, 44);
            root.Find("Face").gameObject.SetActive(false);
            var label = root.Find("Name").GetComponent<TMP_Text>();
            Text(label.transform, "TEAM " + (team + 1), 0, 0, 290, 42, 23, Color.white);
            MapTitleTreatment(label); label.richText = false;
            label.enableAutoSizing = true; label.fontSizeMin = 18; label.fontSizeMax = 23;
            var edit = root.Find("Edit") as RectTransform;
            if (!edit) edit = NodleihiUi.Node(root, "Edit", 0, 0, 36, 36);
            Place(edit, 0, 0, 36, 36);
            var face = edit.GetComponent<RoundedPanel>() ?? edit.gameObject.AddComponent<RoundedPanel>();
            face.color = face.bottomColor = Color.clear; face.radius = 0; face.raycastTarget = true;
            var button = edit.GetComponent<Button>() ?? edit.gameObject.AddComponent<Button>(); button.targetGraphic = face;
            var icon = edit.Find("Pencil") as RectTransform;
            if (!icon) icon = NodleihiUi.Node(edit, "Pencil", 6, 5, 24, 26);
            Place(icon, 2, 2, 32, 32);
            var oldImage=icon.GetComponent<Image>();if(oldImage)Object.DestroyImmediate(oldImage);
            var pencil=icon.GetComponent<CharacterTeamEditIcon>() ?? icon.gameObject.AddComponent<CharacterTeamEditIcon>();
            pencil.color=Color.white;pencil.raycastTarget=false;
            button.targetGraphic=pencil; button.transition=Selectable.Transition.ColorTint;
            var input = root.Find("Team name input")?.GetComponent<TMP_InputField>();
            if (!input) input = NodleihiUi.Input(root, "Team name input", "TEAM " + (team + 1), 42, -2, 301);
            input.characterLimit = Noddsay.UI.Flow.MatchSession.TeamNameLimit;
            input.richText = false; input.textComponent.richText = false;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.textComponent.font = NodleihiUi.Font; input.fontAsset = NodleihiUi.Font;
            input.GetComponent<RoundedPanel>().color = input.GetComponent<RoundedPanel>().bottomColor = NodleihiUi.Hex("74CDE4");
            input.gameObject.SetActive(false);
            var header = root.GetComponent<CharacterTeamHeader>() ?? root.gameObject.AddComponent<CharacterTeamHeader>();
            header.team = team; header.label = label; header.editButton = button; header.input = input;
            header.LayoutTitle(); return header;
        }
        private static void MapTitleTreatment(TMP_Text text)
        {
            text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Art/UI/MapSelection/Fonts/MapTitle.asset");
            text.fontSharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/UI/MapSelection/Fonts/MapHeadingOutline.mat");
            text.UpdateMeshPadding();
        }
        private static void Action(Transform root, float x, float y, float w, float h, bool primary, string label, int size)
        {
            Place(root, x, y, w, h);
            var feedback = root.GetComponent<MapButtonFeedback>();
            MapSelectionButtonPalette.Apply(root.GetComponent<Button>(), primary);
            Place(root.Find("Label"), 10, 6, w - 20, h - 12);
            var text = root.Find("Label").GetComponent<TMP_Text>(); text.text = label; text.fontSize = size;
            feedback.normalFace = Color.white;
            feedback.disabledMaterial = MutedButtonMaterial();
            feedback.disabledForeground = NodleihiUi.Hex("7D8992");
            feedback.disabledFace = Color.white;
        }
        internal static Material MutedButtonMaterial()
        {
            const string path="Assets/_Project/Art/UI/Nodleihi/CharacterSelection/MutedButton.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material) return material;
            material=new Material(Shader.Find("Nodleihi/UI/Pack Button Palette"));
            material.SetColor("_ShadowColor",NodleihiUi.Hex("BAC3CA"));
            material.SetColor("_FaceColor",NodleihiUi.Hex("E4E6E4"));
            material.SetColor("_HighlightColor",NodleihiUi.Hex("F8FAF5"));
            material.SetVector("_LuminanceRange",new Vector4(0,.85f,0,0));
            AssetDatabase.CreateAsset(material,path);return material;
        }
        private static CharacterPlayerToken Chip(Transform parent, string name, float x, float y, float size, int player)
        {
            var rect = parent.Find(name) as RectTransform;
            if (!rect) rect = NodleihiUi.Node(parent, name, x, y, size, size);
            Place(rect, x, y, size, size);
            if (!rect.GetComponent<CanvasRenderer>()) rect.gameObject.AddComponent<CanvasRenderer>();
            var token = rect.GetComponent<CharacterPlayerToken>() ?? rect.gameObject.AddComponent<CharacterPlayerToken>();
            token.player = player; token.raycastTarget = false;
            token.label = Caption(rect, "Label", (player + 1) + "P", 0, 0, size, size, size * .34f, Color.white);
            token.label.alignment = TextAlignmentOptions.MidlineGeoAligned;
            token.label.margin = Vector4.zero;
            token.label.raycastTarget = false;
            var shadow = token.label.GetComponent<Shadow>() ?? token.label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(.03f, .16f, .27f, .6f); shadow.effectDistance = new Vector2(0, -1);
            return token;
        }
        private static RoundedPanel Panel(Transform parent, string name, float x, float y, float w, float h, Color color, float radius)
        {
            var rect = parent.Find(name) as RectTransform;
            if (!rect) rect = NodleihiUi.Node(parent, name, x, y, w, h);
            Place(rect, x, y, w, h);
            var panel = rect.GetComponent<RoundedPanel>() ?? rect.gameObject.AddComponent<RoundedPanel>();
            panel.color = panel.bottomColor = color; panel.radius = radius; panel.raycastTarget = false;
            return panel;
        }
        private static TMP_Text Caption(Transform parent, string name, string label, float x, float y, float w, float h, float size, Color color)
        {
            var t = parent.Find(name);
            if (!t) t = NodleihiUi.Text(parent, name, label, x, y, w, h, size, color, true).transform;
            Text(t, label, x, y, w, h, size, color); return t.GetComponent<TMP_Text>();
        }
        private static void Text(Transform t, string label, float x, float y, float w, float h, float size, Color color)
        {
            Place(t, x, y, w, h); var text = t.GetComponent<TMP_Text>();
            text.text = label; text.fontSize = size; text.color = color; text.raycastTarget = false;
            text.alignment = TextAlignmentOptions.Center; text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Truncate;
        }
        private static void Place(Transform t, float x, float y, float w, float h)
        {
            var r = (RectTransform)t; r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(.5f, .5f);
            r.localScale = Vector3.one; r.localRotation = Quaternion.identity;
            r.anchoredPosition = new Vector2(x + w / 2, -y - h / 2); r.sizeDelta = new Vector2(w, h);
        }
    }
}
