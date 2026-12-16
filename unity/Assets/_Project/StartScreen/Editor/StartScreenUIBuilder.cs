using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using TMPro;
using UnityEngine.TextCore.LowLevel;
using System.IO;
using System.Linq;
using UnityEngine.SceneManagement;

namespace Noddsay.StartScreen.Editor
{
    public static class StartScreenUIBuilder
    {
        public const string LogoPath = "Assets/_Project/StartScreen/UI/Art/Logo-Final-Korean.png";
        private const string FontFolder = "Assets/_Project/StartScreen/UI/Fonts/";
        private const string IconFolder = "Assets/_Project/StartScreen/UI/Art/Icons/";
        private const string DisplayFontName = "Jalnan2TTF";
        internal static readonly Color Navy = new Color(.035f, .105f, .18f);
        internal static readonly Color Cream = new Color(1f, .965f, .835f);
        private static TMP_FontAsset normal;
        private static TMP_FontAsset bold;

        /// <summary>Creates editable UGUI over the supplied 3D scene camera.</summary>
        public static Canvas Build(Camera camera)
        {
            PrepareLogo();
            PrepareFonts();

            var canvasObject = new GameObject("StartScreen UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = Mathf.Max(1f, camera.nearClipPlane + .3f);
            canvas.sortingOrder = 20;
            canvas.pixelPerfect = true;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;

            RectTransform safe = FullRect("Safe Area", canvas.transform);
            safe.gameObject.AddComponent<StartScreenSafeArea>();
            var menu = canvasObject.AddComponent<StartScreenMenu>();
            RectTransform main = FullRect("Title and Main Menu", safe);
            menu.mainMenu = main.gameObject;

            var logo = Rect("NOddSAY Logo", main, new Vector2(0, 280), new Vector2(840, 426));
            Image logoImage = logo.gameObject.AddComponent<Image>();
            logoImage.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(LogoPath);
            logoImage.preserveAspect = true;
            logoImage.raycastTarget = false;
            Shadow logoShadow = logo.gameObject.AddComponent<Shadow>();
            logoShadow.effectColor = new Color(.015f, .04f, .1f, .2f);
            logoShadow.effectDistance = new Vector2(0, -6);

            TextMeshProUGUI tagline = Label("Tagline", main, "노는 둘, 모험은 하나.", new Vector2(0, 49), new Vector2(680, 67), 38, Navy, true);
            tagline.outlineColor = new Color(1f, .99f, .89f, .85f);
            tagline.outlineWidth = .10f;

            Button start = CreateButton("Adventure Start", main, "모험 시작  ▶", new Vector2(0, -48), new Vector2(430, 102),
                new Color(1f, .93f, .17f), new Color(1f, .67f, .025f), 38);
            menu.startButton = start;
            UnityEventTools.AddPersistentListener(start.onClick, menu.BeginAdventure);
            Button ranking = CreateButton("Ranking", main, "랭킹 보기", new Vector2(-119, -153), new Vector2(218, 62), Cream,
                new Color(.96f, .89f, .70f), 25);
            Button help = CreateButton("How To Play", main, "플레이 방법", new Vector2(119, -153), new Vector2(218, 62), Cream,
                new Color(.96f, .89f, .70f), 25);
            UnityEventTools.AddPersistentListener(ranking.onClick, menu.ShowRanking);
            UnityEventTools.AddPersistentListener(help.onClick, menu.ShowHelp);

            var footer = Label("Cooperative Adventure", main, "둘이서 함께하는 협동 모험", Vector2.zero, new Vector2(430, 45), 24,
                Cream, true);
            footer.alignment = TextAlignmentOptions.MidlineLeft;
            footer.rectTransform.anchorMin = footer.rectTransform.anchorMax = new Vector2(0, 0);
            footer.rectTransform.pivot = new Vector2(0, 0);
            footer.rectTransform.anchoredPosition = new Vector2(46, 26);
            footer.outlineColor = new Color(0, .04f, .06f, .7f);
            footer.outlineWidth = .12f;

            RectTransform utilities = FullRect("Utility Buttons", safe);
            menu.utilityBar = utilities.gameObject;
            Button settings = new GameObject("Settings", typeof(RectTransform), typeof(Button)).GetComponent<Button>();
            settings.transform.SetParent(utilities, false);
            Button sound = new GameObject("Sound", typeof(RectTransform), typeof(Button)).GetComponent<Button>();
            sound.transform.SetParent(utilities, false);
            ConfigureUtilityIcons(menu, settings, sound);
            UnityEventTools.AddPersistentListener(settings.onClick, menu.ShowSettings);
            UnityEventTools.AddPersistentListener(sound.onClick, menu.ToggleMute);

            RectTransform preview = FullRect("River Preview Navigation", safe);
            menu.previewBar = preview.gameObject;
            Button returnButton = CreateButton("Return To Start", preview, "‹  시작 화면으로", Vector2.zero, new Vector2(250, 62),
                Cream, new Color(.95f, .89f, .72f), 24);
            RectTransform returnRect = returnButton.GetComponent<RectTransform>();
            returnRect.anchorMin = returnRect.anchorMax = new Vector2(0, 1);
            returnRect.anchoredPosition = new Vector2(162, -54);
            menu.returnButton = returnButton;
            UnityEventTools.AddPersistentListener(returnButton.onClick, menu.ReturnToMenu);
            preview.gameObject.SetActive(false);

            BuildModal(menu, safe);
            EnsureEventSystem();
            return canvas;
        }

        private static void PrepareLogo()
        {
            AssetDatabase.ImportAsset(LogoPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(LogoPath) as TextureImporter;
            if (importer == null) throw new System.InvalidOperationException("Start screen Logo.png is missing.");
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.spritePixelsPerUnit = 100f;
            importer.filterMode = FilterMode.Bilinear;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        [MenuItem("noddsay/Start Screen/Apply Utility Icons")]
        public static void ApplyUtilityIcons()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new System.InvalidOperationException("Exit Play mode before updating saved icons.");
            Scene scene = SceneManager.GetSceneByPath(StartScreenSceneBuilder.ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(StartScreenSceneBuilder.ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            StartScreenMenu menu = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<StartScreenMenu>(true)).First();
            Button settings = menu.utilityBar.GetComponentsInChildren<Button>(true).First(b => b.name == "Settings");
            Button sound = menu.utilityBar.GetComponentsInChildren<Button>(true).First(b => b.name == "Sound");
            Undo.RecordObject(menu, "Apply Kenney utility icons");
            ConfigureUtilityIcons(menu, settings, sound);
            EditorUtility.SetDirty(menu);
            AssetDatabase.SaveAssets();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("NODDSAY_UTILITY_ICONS_APPLIED gear, audioOn, audioOff | " + scene.path);
        }

        private static void ConfigureUtilityIcons(StartScreenMenu menu, Button settings, Button sound)
        {
            Sprite gear = ImportIcon("gear");
            menu.audioOnSprite = ImportIcon("audioOn");
            menu.audioOffSprite = ImportIcon("audioOff");
            ConfigureIconButton(settings, gear, new Vector2(-139, -57));
            menu.muteButtonIcon = ConfigureIconButton(sound, AudioListener.volume <= .001f ? menu.audioOffSprite : menu.audioOnSprite, new Vector2(-61, -57));
            menu.muteButtonLabel = null;
        }

        private static Sprite ImportIcon(string name)
        {
            string path = IconFolder + name + ".png";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new System.InvalidOperationException("Missing utility icon " + path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 256;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.filterMode = FilterMode.Bilinear;
            var textureSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(textureSettings);
            textureSettings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(textureSettings);
            importer.SaveAndReimport();
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new System.InvalidOperationException("Could not import Sprite " + path);
            return sprite;
        }

        private static Image ConfigureIconButton(Button button, Sprite sprite, Vector2 position)
        {
            RectTransform rect = button.GetComponent<RectTransform>();
            Undo.RecordObject(rect, "Position utility icon");
            Undo.RecordObject(button, "Configure utility icon button");
            // Keep the existing Button and its persistent actions; replace only the visual treatment.
            foreach (Shadow effect in button.GetComponents<Shadow>()) Undo.DestroyObjectImmediate(effect);
            foreach (RoundedPanel oldFace in button.GetComponents<RoundedPanel>()) Undo.DestroyObjectImmediate(oldFace);
            foreach (Transform child in rect)
                if (child.name != "Icon") child.gameObject.SetActive(false);
            Image hitArea = button.GetComponent<Image>();
            if (!hitArea) hitArea = button.gameObject.AddComponent<Image>();
            hitArea.color = Color.clear;
            hitArea.raycastTarget = true;
            rect.sizeDelta = new Vector2(72, 72);
            rect.pivot = new Vector2(.5f, .5f);
            AnchorTopRight(rect, position);
            Transform existing = rect.Find("Icon");
            RectTransform iconRect = existing ? (RectTransform)existing : Rect("Icon", rect, Vector2.zero, new Vector2(48, 48));
            iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(.5f, .5f);
            iconRect.anchoredPosition = Vector2.zero;
            iconRect.sizeDelta = new Vector2(48, 48);
            Image icon = iconRect.GetComponent<Image>();
            if (!icon) icon = iconRect.gameObject.AddComponent<Image>();
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.color = Color.white;
            icon.raycastTarget = false;
            Shadow shadow = iconRect.GetComponent<Shadow>();
            if (!shadow) shadow = iconRect.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(.015f, .05f, .075f, .55f);
            shadow.effectDistance = new Vector2(0, -2);
            button.targetGraphic = icon;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1, .96f, .72f);
            colors.selectedColor = new Color(.75f, .96f, 1);
            colors.pressedColor = new Color(.65f, .8f, .85f);
            colors.fadeDuration = .1f;
            button.colors = colors;
            icon.SetAllDirty();
            EditorUtility.SetDirty(button);
            return icon;
        }

        private static void BuildModal(StartScreenMenu menu, RectTransform parent)
        {
            RectTransform overlay = FullRect("Menu Dialog", parent);
            menu.modalRoot = overlay.gameObject;
            Image dim = overlay.gameObject.AddComponent<Image>();
            dim.color = new Color(.015f, .045f, .09f, .65f);
            RectTransform card = Rect("Dialog Card", overlay, Vector2.zero, new Vector2(760, 560));
            Surface(card, Cream, new Color(.94f, .89f, .76f), 34, true);
            menu.modalTitle = Label("Dialog Title", card, "둘이 함께 떠나는 모험", new Vector2(0, 196), new Vector2(650, 65), 34, Navy, true);
            menu.modalBody = Label("Dialog Body", card, "", new Vector2(0, -15), new Vector2(610, 325), 25, Navy, false);
            menu.modalBody.lineSpacing = 10f;
            Button close = CreateButton("Close Dialog", card, "닫기", new Vector2(0, -216), new Vector2(190, 55),
                new Color(1, .89f, .2f), new Color(1, .72f, .1f), 24);
            menu.closeModalButton = close;
            UnityEventTools.AddPersistentListener(close.onClick, menu.CloseModal);
            RectTransform settings = FullRect("Audio and Display Settings", card);
            menu.settingsGroup = settings.gameObject;
            menu.volumeLabel = Label("Volume Value", settings, "소리 크기  100%", new Vector2(0, 45), new Vector2(550, 48), 25, Navy, true);

            RectTransform sliderRect = Rect("Master Volume", settings, new Vector2(0, -20), new Vector2(460, 40));
            Slider slider = sliderRect.gameObject.AddComponent<Slider>();
            slider.minValue = 0;
            slider.maxValue = 1;
            slider.value = 1;
            RectTransform track = Rect("Track", sliderRect, Vector2.zero, new Vector2(460, 12));
            Surface(track, new Color(.66f, .72f, .7f), new Color(.66f, .72f, .7f), 6, false);
            RectTransform fillArea = FullRect("Fill Area", sliderRect);
            fillArea.offsetMin = new Vector2(0, 14);
            fillArea.offsetMax = new Vector2(0, -14);
            RectTransform fill = FullRect("Fill", fillArea);
            Surface(fill, new Color(.05f, .7f, .78f), new Color(.05f, .7f, .78f), 6, false);
            slider.fillRect = fill;
            RectTransform handleArea = FullRect("Handle Area", sliderRect);
            RectTransform handle = Rect("Handle", handleArea, Vector2.zero, new Vector2(32, 32));
            RoundedPanel handleGraphic = Surface(handle, new Color(1, .9f, .2f), new Color(1, .7f, .04f), 16, false);
            slider.handleRect = handle;
            slider.targetGraphic = handleGraphic;
            menu.volumeSlider = slider;
            UnityEventTools.AddPersistentListener(slider.onValueChanged, menu.SetVolume);
            Button fullscreen = CreateButton("Toggle Fullscreen", settings, "전체 화면으로 전환", new Vector2(0, -114), new Vector2(370, 58),
                new Color(.9f, .97f, .95f), new Color(.76f, .9f, .88f), 24);
            menu.fullscreenLabel = fullscreen.GetComponentInChildren<TextMeshProUGUI>();
            UnityEventTools.AddPersistentListener(fullscreen.onClick, menu.ToggleFullscreen);
            settings.gameObject.SetActive(false);
            overlay.gameObject.SetActive(false);
        }

        internal static void EnsureEventSystem()
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                if (root.GetComponentInChildren<EventSystem>(true) != null) return;
            var go = new GameObject("StartScreen EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        internal static Button CreateButton(string name, Transform parent, string text, Vector2 pos, Vector2 size, Color top, Color bottom, int fontSize)
        {
            RectTransform rt = Rect(name, parent, pos, size);
            RoundedPanel edge = Surface(rt, new Color(.12f, .23f, .27f), new Color(.10f, .17f, .21f), size.y * .5f, true);
            RectTransform face = FullRect("Button Face", rt);
            face.offsetMin = new Vector2(2, 5);
            face.offsetMax = new Vector2(-2, -2);
            RoundedPanel faceGraphic = Surface(face, top, bottom, size.y * .5f, false);
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = faceGraphic;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 1f, .86f);
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(.82f, .87f, .89f);
            colors.fadeDuration = .12f;
            button.colors = colors;
            Label("Label", face, text, Vector2.zero, size - new Vector2(26, 7), fontSize, Navy, true);
            return button;
        }

        internal static RoundedPanel Surface(RectTransform rt, Color top, Color bottom, float radius, bool shadow)
        {
            RoundedPanel p = rt.gameObject.AddComponent<RoundedPanel>();
            p.color = top;
            p.bottomColor = bottom;
            p.radius = radius;
            p.material = Graphic.defaultGraphicMaterial;
            p.SetAllDirty();
            if (shadow)
            {
                Shadow s = rt.gameObject.AddComponent<Shadow>();
                s.effectColor = new Color(.01f, .055f, .09f, .27f);
                s.effectDistance = new Vector2(0, -5);
            }
            return p;
        }

        internal static TextMeshProUGUI Label(string name, Transform parent, string text, Vector2 pos, Vector2 size, int fontSize, Color color, bool heavy)
        {
            RectTransform rt = Rect(name, parent, pos, size);
            TextMeshProUGUI label = rt.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = heavy ? bold : normal;
            label.text = text;
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = TextAlignmentOptions.Midline;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            label.enableAutoSizing = false;
            label.extraPadding = true;
            label.raycastTarget = false;
            if (heavy) StyleDisplayLabel(label);
            return label;
        }

        [MenuItem("noddsay/Start Screen/Apply Rounded Typography")]
        public static void ApplyRoundedTypography()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new System.InvalidOperationException("Exit Play mode before updating saved typography.");
            AssetDatabase.ImportAsset(FontFolder + DisplayFontName + ".ttf", ImportAssetOptions.ForceSynchronousImport);
            PrepareFonts();
            Scene scene = SceneManager.GetSceneByPath(StartScreenSceneBuilder.ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(StartScreenSceneBuilder.ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            int updated = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (TextMeshProUGUI label in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (label.font == null || (label.font.name != "MalgunGothicBold SDF" && label.font.name != "Jua-Regular SDF" && label.font != bold)) continue;
                Undo.RecordObject(label, "Apply rounded NOddSAY typography");
                StyleDisplayLabel(label);
                label.ForceMeshUpdate(true, true);
                EditorUtility.SetDirty(label);
                updated++;
            }
            AssetDatabase.SaveAssets();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("NODDSAY_TYPOGRAPHY_APPLIED " + DisplayFontName + " SDF | " + updated + " headings and button labels | " + scene.path);
        }

        private static void StyleDisplayLabel(TextMeshProUGUI label)
        {
            label.font = bold;
            label.fontSharedMaterial = bold.material;
            label.fontStyle = FontStyles.Normal;
            label.fontWeight = FontWeight.Regular;
            label.characterSpacing = 0;
            if (label.name == "Tagline")
            {
                label.fontSize = 44;
                label.characterSpacing = 1;
                // An old outlined label can retain a material instance with the previous font atlas.
                Material taglineMaterial = label.fontMaterial;
                taglineMaterial.SetTexture(ShaderUtilities.ID_MainTex, bold.atlasTexture);
                label.outlineColor = new Color(1f, .99f, .89f, .85f);
                label.outlineWidth = .08f;
            }
            else if (label.name == "Dialog Title") label.fontSize = 36;
            else if (label.name == "Cooperative Adventure") label.fontSize = 25;
            Button button = label.GetComponentInParent<Button>();
            if (button != null)
            {
                if (button.name == "Adventure Start") label.fontSize = 42;
                else if (button.name == "Ranking" || button.name == "How To Play") label.fontSize = 28;
            }
        }

        internal static void PrepareFonts()
        {
            const string localSettingsPath = "Assets/_Project/StartScreen/UI/Resources/TMP Settings.asset";
            // Bootstrap only the resources required by this UI when the project has no TMP setup yet.
            // Existing project TMP settings are always left untouched.
            if (Resources.Load<TMP_Settings>("TMP Settings") == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(localSettingsPath));
                var settings = ScriptableObject.CreateInstance<TMP_Settings>();
                AssetDatabase.CreateAsset(settings, localSettingsPath);
                var so = new SerializedObject(settings);
                so.FindProperty("assetVersion").stringValue = "2";
                so.FindProperty("m_leadingCharacters").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(FontFolder + "Leading Characters.txt");
                so.FindProperty("m_followingCharacters").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(FontFolder + "Following Characters.txt");
                so.FindProperty("m_defaultFontSize").floatValue = 36f;
                so.FindProperty("m_defaultAutoSizeMinRatio").floatValue = .5f;
                so.FindProperty("m_defaultAutoSizeMaxRatio").floatValue = 2f;
                so.FindProperty("m_enableParseEscapeCharacters").boolValue = true;
                so.FindProperty("m_UseModernHangulLineBreakingRules").boolValue = true;
                so.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            normal = FontAsset("MalgunGothic");
            bold = FontAsset(DisplayFontName);
            if (bold.fallbackFontAssetTable == null)
                bold.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
            if (!bold.fallbackFontAssetTable.Contains(normal)) bold.fallbackFontAssetTable.Add(normal);
            EditorUtility.SetDirty(bold);
            var local = AssetDatabase.LoadAssetAtPath<TMP_Settings>(localSettingsPath);
            if (local)
            {
                var so = new SerializedObject(local);
                so.FindProperty("m_defaultFontAsset").objectReferenceValue = normal;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(local);
                AssetDatabase.SaveAssets();
            }
        }

        private static TMP_FontAsset FontAsset(string name)
        {
            string path = FontFolder + name + " SDF.asset";
            TMP_FontAsset asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (asset) return asset;
            Font source = AssetDatabase.LoadAssetAtPath<Font>(FontFolder + name + ".ttf");
            if (!source) throw new System.InvalidOperationException("Missing Korean font " + name);
            if (Shader.Find("TextMeshPro/Mobile/Distance Field") == null)
                throw new System.InvalidOperationException("Start screen TMP SDF shader has not imported yet.");
            asset = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            asset.name = name + " SDF";
            const string uiCharacters = "노는 둘, 모험은 하나.모험 시작 ▶랭킹 보기플레이 방법둘이서 함께하는 협동 모험설정소리 켜짐꺼짐‹ 시작 화면으로닫기소리 크기전체 화면으로 전환창 모드로 전환둘이 함께 떠나는 모험두 사람이 나란히 앉아 노를 저어요.서로의 박자를 맞추며 다섯 섬을 지나우리의 집으로 돌아가는 여정입니다.지금은 시작 화면의 3D 강을 둘러볼 수 있어요.모험 시작을 누른 뒤 ESC로 돌아오세요.우리의 항해 기록아직 완주 기록이 없어요.첫 번째 모험이 시작되면이곳에 두 사람의 기록이 쌓일 거예요.항해 설정편안한 모험을 위해 화면과 소리를 조절하세요.0123456789%ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_…";
            string chars = new string(uiCharacters.Distinct().ToArray());
            if (!asset.TryAddCharacters(chars, out string missing))
            {
                if (name == DisplayFontName && normal != null && missing.All(c => normal.HasCharacter(c, true, true)))
                    Debug.Log("Start screen display symbols use the configured fallback font: " + missing);
                else Debug.LogWarning("Start screen missing font glyphs: " + missing);
            }
            AssetDatabase.CreateAsset(asset, path);
            foreach (Texture2D atlas in asset.atlasTextures)
                if (atlas && !AssetDatabase.Contains(atlas)) AssetDatabase.AddObjectToAsset(atlas, asset);
            if (!AssetDatabase.Contains(asset.material)) AssetDatabase.AddObjectToAsset(asset.material, asset);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return asset;
        }

        internal static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, .5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        internal static RectTransform FullRect(string name, Transform parent)
        {
            var rt = Rect(name, parent, Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        private static void AnchorTopRight(RectTransform rt, Vector2 position)
        {
            rt.anchorMin = rt.anchorMax = Vector2.one;
            rt.anchoredPosition = position;
        }
    }
}
