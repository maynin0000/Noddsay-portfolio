using System;
using Noddsay.Gameplay;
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
    /// <summary>Lightweight shared chrome for camera preparation and the race HUD.</summary>
    public static class RaceHudPackInstaller
    {
        public const string PagePath = "Assets/_Project/Prefabs/UI/Nodleihi/Screens/06_Race.prefab";
        public const string CameraPagePath = "Assets/_Project/Prefabs/UI/Nodleihi/Screens/05_Camera.prefab";
        public const string SettingsPath = "Assets/_Project/Settings/UI/RaceCameraUi.asset";
        private const string Pack = "Assets/Hyper_Casual_UI/Sprites/";

        [MenuItem("noddsay/UI/Apply Race Hyper Casual UI")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play before editing the HUD.");
            ApplyPage(PagePath, Configure);
            ApplyPage(CameraPagePath, ConfigureCameraPage);
            var root = PrefabUtility.LoadPrefabContents(RaceActionHudInstaller.RootPath);
            try
            {
                var flow = root.GetComponent<NodleihiFlow>();
                Configure(flow.pages[(int)NodleihiPage.Race]);
                ConfigureCameraPage(flow.pages[(int)NodleihiPage.Camera]);
                FrontendSettingsInstaller.Configure(flow);
                LayoutPreviews(flow.pages[(int)NodleihiPage.Camera], flow.cameraUiSettings, 0);
                LayoutPreviews(flow.pages[(int)NodleihiPage.Race], flow.cameraUiSettings, 1);
                PrefabUtility.SaveAsPrefabAsset(root, RaceActionHudInstaller.RootPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>Re-bakes only the preview geometry from the camera UI asset; chrome and bindings stay as authored.</summary>
        [MenuItem("noddsay/UI/Apply Race Camera Layout")]
        public static void ApplyCameraLayout()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play before editing the HUD.");
            var settings = AssetDatabase.LoadAssetAtPath<RaceCameraUiSettings>(SettingsPath);
            if (!settings) throw new InvalidOperationException("Camera UI settings are missing: " + SettingsPath);
            foreach (string path in new[] { PagePath, CameraPagePath })
            {
                var page = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    LayoutPreviews(page, settings, path == CameraPagePath ? 0 : 1);
                    PrefabUtility.SaveAsPrefabAsset(page, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(page); }
            }
            var root = PrefabUtility.LoadPrefabContents(RaceActionHudInstaller.RootPath);
            try
            {
                var flow = root.GetComponent<NodleihiFlow>();
                var shared = flow.cameraUiSettings ? flow.cameraUiSettings : settings;
                LayoutPreviews(flow.pages[(int)NodleihiPage.Camera], shared, 0);
                LayoutPreviews(flow.pages[(int)NodleihiPage.Race], shared, 1);
                PrefabUtility.SaveAsPrefabAsset(root, RaceActionHudInstaller.RootPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            Debug.Log("[Nodleihi] Race camera previews re-laid out from " + SettingsPath);
        }

        private static void ApplyPage(string path, Action<GameObject> configure)
        {
            var page = PrefabUtility.LoadPrefabContents(path);
            try
            {
                configure(page);
                LayoutPreviews(page, AssetDatabase.LoadAssetAtPath<RaceCameraUiSettings>(SettingsPath), path == CameraPagePath ? 0 : 1);
                PrefabUtility.SaveAsPrefabAsset(page, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
        }

        public static void Configure(GameObject page)
        {
            var race = page.transform;
            var calloutMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Settings/UI/RaceCalloutUnderlay.mat");
            HideChrome(race.Find("Progress"));
            Surface(race.Find("Progress"), "Face", .3f, 24);
            ConfigureProgressEndpoints(page);
            HideChrome(race.Find("PhotoNotice"));
            Readable(race.Find("PhotoNotice/Text").GetComponent<TMP_Text>());
            var teamSprites = new[] { PackSprite("cyan.png"), PackSprite("orange.png") };
            for (int team = 0; team < 2; team++)
            {
                var callout = race.Find("Callout" + team).GetComponent<TMP_Text>();
                callout.fontSharedMaterial = calloutMaterial;
                callout.UpdateMeshPadding();
                var marker = race.Find("Progress/Marker" + team);
                var markerFace = marker.GetComponent<Image>();
                if (!markerFace)
                {
                    var old = marker.GetComponent<Graphic>();
                    if (old) Object.DestroyImmediate(old);
                    markerFace = marker.gameObject.AddComponent<Image>();
                }
                markerFace.sprite = teamSprites[team];
                markerFace.type = Image.Type.Sliced;
                markerFace.color = Color.white;
                markerFace.pixelsPerUnitMultiplier = teamSprites[team].rect.height / 25f;
                markerFace.raycastTarget = false;
                ConfigureCamera(race.Find("RaceCamera" + team));

                for (int index = 0; index < RaceItems.MaximumHeld; index++)
                {
                    var slot = race.Find("Item" + team + "_" + index);
                    ((RectTransform)slot).sizeDelta = new Vector2(60, 60);
                    HideChrome(slot);
                    var face = Surface(slot, "Face", .38f, 30);
                    face.cornerSegments = 20;
                    ConfigureButton(slot.GetComponent<Button>(), face);
                    var label = slot.Find("Label").GetComponent<TMP_Text>();
                    Stretch(label.rectTransform, 4);
                    label.fontSize = 15;
                    Readable(label);
                    var icon = slot.Find("Icon") as RectTransform;
                    if (!icon)
                    {
                        icon = NodleihiUi.Node(slot, "Icon", 0, 0, 1, 1);
                        var image = icon.gameObject.AddComponent<Image>();
                        image.preserveAspect = true; image.raycastTarget = false; image.enabled = false;
                    }
                    // A 52px icon sits inside a 60px circular hit area, with no opaque square backing.
                    Stretch(icon, 4);
                }

                var gauge = (RectTransform)race.Find("Gauge" + team);
                HideChrome(gauge);
                gauge.sizeDelta = new Vector2(125, 117);
                Hide(gauge, "Caption"); Hide(gauge, "CaptionPlate");
                var value = gauge.Find("Value").GetComponent<TMP_Text>();
                value.text = "SYNC"; value.fontSize = 22;
                SetRect(value.rectTransform, 15, 36, 95, 45);
                var combo = gauge.GetComponent<RaceComboView>();
                if (combo) combo.Present(0, 10, false);
            }
            for (int i = 1; i < 8; i++)
                race.Find("Progress/Tick" + i).GetComponent<Graphic>().color = new Color(1, 1, 1, .3f);

            NodleihiFlow.EnsureRaceTimer(page);
            var timer = race.Find("Timer");
            HideChrome(timer); Hide(timer, "Pack timer");
            Readable(timer.Find("Value").GetComponent<TMP_Text>());
            timer.Find("Value").SetAsLastSibling();
            var rank = (RectTransform)race.Find("Rank1");
            rank.anchorMin = rank.anchorMax = rank.pivot = Vector2.one;
            rank.anchoredPosition = new Vector2(-20, -14);
        }

        public static void ConfigureProgressEndpoints(GameObject page)
        {
            var progress = page.transform.Find("Progress");
            ProgressEndpoint(progress, "StartFlag", MapSelectionGlyph.Shape.StartFlag, 12);
            ProgressEndpoint(progress, "FinishHome", MapSelectionGlyph.Shape.Home, 544);
            for (int team = 0; team < 2; team++)
            {
                var marker = (RectTransform)progress.Find("Marker" + team);
                var position = marker.anchoredPosition;
                position.x = NodleihiUi.RaceProgressMarkerStartX;
                marker.anchoredPosition = position;
            }
            for (int tick = 1; tick < 8; tick++)
                SetRect((RectTransform)progress.Find("Tick" + tick),
                    Mathf.Lerp(NodleihiUi.RaceProgressMarkerStartX, NodleihiUi.RaceProgressMarkerEndX, tick / 8f) + 15, 16, 2, 21);
        }

        private static void ProgressEndpoint(Transform parent, string name, MapSelectionGlyph.Shape shape, float x)
        {
            var rect = parent.Find(name) as RectTransform;
            if (!rect) rect = NodleihiUi.Node(parent, name, x, 9, 34, 34);
            SetRect(rect, x, 9, 34, 34);
            var icon = Ensure<MapSelectionGlyph>(rect);
            icon.shape = shape;
            icon.color = NodleihiUi.Cream;
            icon.raycastTarget = false;
            icon.SetVerticesDirty();
            rect.SetAsLastSibling();
        }

        public static void ConfigureCameraPage(GameObject page)
        {
            var root = page.transform;
            foreach (string name in new[] { "Header", "Instruction", "Overview" })
            {
                var panel = root.Find(name);
                if (!panel) continue;
                HideChrome(panel);
                foreach (var text in panel.GetComponentsInChildren<TMP_Text>(true)) Readable(text);
            }
            for (int team = 0; team < 2; team++) ConfigureCamera(root.Find("TeamCamera" + team));
            foreach (string name in new[] { "Ready0", "Ready1", "Ready2", "Ready3", "Back", "CheckPractice", "StartRace" })
            {
                var button = root.Find(name);
                HideChrome(button);
                ConfigureButton(button.GetComponent<Button>(), Surface(button, "Face", .28f, 24));
                Readable(button.Find("Label").GetComponent<TMP_Text>());
            }
            Hide(root, "Overview"); Hide(root, "Back"); Hide(root, "InputMode");
            SetRect((RectTransform)root.Find("LoadState"), 310, 602, 660, 36);
            foreach (string name in new[] { "Header", "Instruction" })
                Hide(root.Find(name), "Contrast");
            var heading = root.Find("Header/Heading").GetComponent<TMP_Text>();
            heading.text = "머리 위로 큰 원을 그려주세요";
            heading.fontSharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Settings/UI/RaceCalloutUnderlay.mat");
            heading.UpdateMeshPadding();
            SetRect((RectTransform)root.Find("Instruction"), 265, 94, 750, 48);
            var hint = root.Find("Instruction/Hint").GetComponent<TMP_Text>();
            hint.text = "손·팔꿈치·어깨가 화면 안에 들어오게 해주세요";
            hint.fontStyle = FontStyles.Bold;
            SetRect(hint.rectTransform, 15, 0, 720, 48);
            Hide(root, "Status backing");
            var shade = Surface(root, "Recognition shade", .62f, 0);
            shade.color = shade.bottomColor = new Color(0, 0, 0, .62f);
            Readable(root.Find("LoadState").GetComponent<TMP_Text>());
            SetRect((RectTransform)root.Find("CheckPractice"), 525, 650, 230, 50);
            for (int player = 0; player < 4; player++) ConfigureReadyToken(root.Find("Ready" + player));
            var left = root.Find("TeamCamera0");
            var oldSeam = left.Find("Center seam");
            if (oldSeam) Object.DestroyImmediate(oldSeam.gameObject);
            var seam = root.Find("Center seam") as RectTransform;
            if (!seam) seam = NodleihiUi.Node(root, "Center seam", 639, 189, 2, 400);
            seam.SetAsLastSibling();
            var line = Ensure<Image>(seam);
            line.color = new Color(1, 1, 1, .55f); line.raycastTarget = false;
        }

        private static void LayoutPreviews(GameObject page, RaceCameraUiSettings settings, float progress)
        {
            if (!settings) return;
            for (int team = 0; team < 2; team++)
                CameraPreviewLayout.Place((RectTransform)page.transform.Find((progress == 0 ? "TeamCamera" : "RaceCamera") + team),
                    ((RectTransform)page.transform).rect.size, settings, settings.fallbackAspect, team, progress == 1);
        }

        private static void ConfigureReadyToken(Transform button)
        {
            Hide(button, "Face"); Hide(button, "Label");
            var group = Ensure<CanvasGroup>(button);
            group.blocksRaycasts = false;
            var token = button.Find("Token") as RectTransform;
            if (!token) token = NodleihiUi.Node(button, "Token", 0, 0, 64, 64);
            Stretch(token);
            var circle = Ensure<RoundedPanel>(token);
            circle.color = circle.bottomColor = new Color(.4f, .85f, .15f, 1);
            circle.radius = 32; circle.cornerSegments = 20; circle.raycastTarget = false;
            var mask = Ensure<Mask>(token);
            mask.showMaskGraphic = true;
            var icon = token.Find("Check") as RectTransform;
            if (!icon) icon = NodleihiUi.Node(token, "Check", 0, 0, 64, 64);
            Stretch(icon);
            var image = Ensure<Image>(icon);
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Pack + "Icons/correct.png");
            image.color = Color.white; image.raycastTarget = false;
            token.gameObject.SetActive(false);
        }

        private static void ConfigureCamera(Transform camera)
        {
            HideChrome(camera); Hide(camera, "Team ribbon");
            var well = Surface(camera, "Camera well", 1, 0);
            Ensure<CanvasGroup>(camera).alpha = 1;
            var feed = (RectTransform)camera.Find("Feed");
            feed.GetComponent<RawImage>().color = Color.white;
            var rect = well.rectTransform;
            rect.anchorMin = feed.anchorMin; rect.anchorMax = feed.anchorMax; rect.pivot = feed.pivot;
            rect.anchoredPosition = feed.anchoredPosition; rect.sizeDelta = feed.sizeDelta;
            foreach (var label in camera.GetComponentsInChildren<TMP_Text>(true))
            {
                label.fontSize = 17;
                Readable(label);
            }
            int team = camera.name.EndsWith("1") ? 1 : 0;
            bool preparing = camera.name.StartsWith("Team");
            // The race HUD carries no team caption; the coloured team border identifies the team.
            if (!preparing) Hide(camera, "Caption");
            var oldFrame = camera.GetComponent<Graphic>();
            if (oldFrame && !(oldFrame is CameraPreviewShape)) Object.DestroyImmediate(oldFrame);
            var shape = Ensure<CameraPreviewShape>(camera);
            shape.roundLeft = !preparing || team == 0; shape.roundRight = !preparing || team == 1;
            shape.color = Color.white; shape.radius = 18; shape.borderWidth = 0;
            shape.enabled = true; shape.raycastTarget = false; shape.SetVerticesDirty();
            Ensure<Mask>(camera).showMaskGraphic = false;
            NodleihiUi.LayoutTeamCamera((RectTransform)camera, team * 2);
            var border = camera.Find("Team border") as RectTransform;
            if (!border) border = NodleihiUi.Node(camera, "Team border", 0, 0, 1, 1);
            Stretch(border);
            var group = Ensure<CanvasGroup>(border);
            group.alpha = camera.name.StartsWith("Race") ? 1 : 0; group.blocksRaycasts = false;
            Color tint = team == 0 ? new Color(.16f, .62f, 1, .85f) : new Color(1, .24f, .3f, .85f);
            for (int edge = border.childCount - 1; edge >= 0; edge--) Object.DestroyImmediate(border.GetChild(edge).gameObject);
            var outline = Ensure<CameraPreviewShape>(border);
            outline.roundLeft = shape.roundLeft; outline.roundRight = shape.roundRight;
            outline.radius = shape.radius; outline.borderWidth = 3;
            outline.color = tint; outline.raycastTarget = false; outline.SetVerticesDirty();
            border.SetAsLastSibling();
        }

        private static T Ensure<T>(Transform node) where T : Component
        {
            var component = node.GetComponent<T>();
            return component ? component : node.gameObject.AddComponent<T>();
        }

        private static void ConfigureButton(Button button, Graphic face)
        {
            face.raycastTarget = true;
            button.targetGraphic = face;
            button.transition = Selectable.Transition.ColorTint;
            var colors = ColorBlock.defaultColorBlock;
            colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f, 1);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(.7f, .85f, 1, 1);
            colors.disabledColor = new Color(1, 1, 1, .55f);
            colors.fadeDuration = .1f;
            button.colors = colors;
        }

        private static void HideChrome(Transform root)
        {
            var outer = root.GetComponent<Graphic>();
            if (outer) outer.enabled = false;
            foreach (Transform child in root)
                if (child.name == "Face" || child.name == "Wood" || child.name == "Wood highlight"
                    || child.name.StartsWith("Wood peg") || child.name == "Rope and grain")
                {
                    var image = child.GetComponent<Image>();
                    if (image) image.sprite = null;
                    child.gameObject.SetActive(false);
                }
        }

        private static void Hide(Transform root, string name)
        {
            var child = root.Find(name);
            if (!child) return;
            var image = child.GetComponent<Image>();
            if (image) image.sprite = null;
            child.gameObject.SetActive(false);
        }

        private static RoundedPanel Surface(Transform root, string name, float opacity, float radius)
        {
            var node = root.Find(name) as RectTransform;
            if (!node) node = NodleihiUi.Node(root, name, 0, 0, 1, 1);
            var old = node.GetComponent<Image>();
            if (old) Object.DestroyImmediate(old);
            var panel = Ensure<RoundedPanel>(node);
            panel.color = panel.bottomColor = new Color(.035f, .12f, .22f, opacity);
            panel.radius = radius; panel.raycastTarget = false; panel.enabled = true;
            node.gameObject.SetActive(true); Stretch(node); node.SetAsFirstSibling();
            return panel;
        }

        private static void Readable(TMP_Text text)
        {
            // A shared SDF outline keeps floating labels legible over bright water and dark scenery.
            string path = "Assets/_Project/Art/UI/Nodleihi/Fonts/Hud_" + text.font.name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(text.font.material) { name = "Hud " + text.font.name };
                material.SetColor(ShaderUtilities.ID_OutlineColor, NodleihiUi.Navy);
                material.SetFloat(ShaderUtilities.ID_OutlineWidth, .18f);
                AssetDatabase.CreateAsset(material, path);
            }
            text.fontSharedMaterial = material;
            text.color = NodleihiUi.Cream;
            text.extraPadding = true;
            text.overflowMode = TextOverflowModes.Truncate;
        }

        private static Sprite PackSprite(string name)
        {
            string path = Pack + "Buttons/empty_buttons/" + name;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new InvalidOperationException("Missing Hyper Casual UI sprite: " + path);
            var border = new Vector4(26, 24, 26, 24);
            if (importer.spriteBorder != border || importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.spriteBorder = border;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void Stretch(RectTransform rect, float inset = 0)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * inset; rect.offsetMax = Vector2.one * -inset;
        }

        private static void SetRect(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height);
        }
    }
}
