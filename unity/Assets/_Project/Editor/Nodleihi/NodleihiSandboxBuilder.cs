using System;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using Noddsay.Nodleihi.Characters;
using Noddsay.Nodleihi.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Noddsay.UI.Flow;

namespace Noddsay.Nodleihi.Editor
{
    public static class NodleihiSandboxBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Frontend.unity";
        public const string StageCatalogPath = "Assets/_Project/Settings/Stages/StageCatalog.asset";
        public const string Prefabs = "Assets/_Project/Prefabs/UI/Nodleihi";
        private const string Art = "Assets/_Project/Art/UI/Nodleihi";
        public const string RankStylePath = "Assets/_Project/Settings/UI/RaceRank.asset";
        [MenuItem("noddsay/Nodleihi/Build New Frontend (only when missing)")]
        public static void BuildMenu()
        {
            if (File.Exists(ScenePath)) { Debug.LogWarning("[Nodleihi] Frontend 씬이 이미 있습니다. Open Frontend로 열어 편집하세요."); return; }
            Build();
        }
        public static void Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play Mode before building.");
            for (int i = 0; i < SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save the current dirty scene before building.");
            Directory.CreateDirectory(Prefabs + "/Screens"); Directory.CreateDirectory(Prefabs + "/Widgets");
            Directory.CreateDirectory("Assets/_Project/Settings/Characters/Nodleihi");
            Directory.CreateDirectory("Assets/_Project/Prefabs/Characters/Nodleihi");
            Directory.CreateDirectory("Assets/_Project/Prefabs/Boats/Nodleihi");
            Directory.CreateDirectory(Art + "/Fonts"); AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Nodleihi Sandbox");
            var cameraGo = new GameObject("Menu Camera", typeof(Camera), typeof(AudioListener)); cameraGo.transform.SetParent(root.transform);
            cameraGo.tag = "MainCamera"; cameraGo.GetComponent<Camera>().backgroundColor = new Color(.04f, .15f, .2f);
            cameraGo.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor;
            var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)); events.transform.SetParent(root.transform);
            var canvas = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); canvas.transform.SetParent(root.transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scale = canvas.GetComponent<CanvasScaler>(); scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scale.referenceResolution = new Vector2(1280, 720); scale.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var flow = root.AddComponent<NodleihiFlow>();
            flow.canvasRoot = (RectTransform)canvas.transform;
            flow.bodyFont = FontAsset("MalgunGothic", "MalgunGothic.ttf");
            flow.titleFont = FontAsset("Jalnan2", "Jalnan2TTF.ttf");
            flow.rankStyle = EnsureRankStyle();
            flow.titleFont.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { flow.bodyFont };
            flow.menuBackground = Sprite(Art + "/Backgrounds/MenuRiver.png");
            flow.titleBackground = Sprite(Art + "/Backgrounds/TitleKeyArt.png");
            flow.titleVideoClip = AssetDatabase.LoadAssetAtPath<UnityEngine.Video.VideoClip>(NodleihiTitleVideoInstaller.CleanClipPath);
            flow.titleVideoPoster = AssetDatabase.LoadAssetAtPath<Texture2D>(NodleihiTitleVideoInstaller.CleanPosterPath);
            flow.gameLogo = Sprite(Art + "/Brand/GameLogo.png"); flow.teamLogo = Sprite(Art + "/Brand/TeamLogo.png");
            string icons = "Assets/_Project/StartScreen/UI/Art/Icons/";
            flow.soundOnIcon = Sprite(icons + "audioOn.png"); flow.soundOffIcon = Sprite(icons + "audioOff.png"); flow.settingsIcon = Sprite(icons + "gear.png");
            flow.characters = CharacterCatalog();
            flow.sharedVictoryTrophy = NodleihiVictoryTrophyBuilder.EnsurePrefab();
            flow.river = root.AddComponent<RiverStage>();
            flow.stages = AssetDatabase.LoadAssetAtPath<Noddsay.Core.StageCatalog>(StageCatalogPath);
            flow.rules = AssetDatabase.LoadAssetAtPath<Noddsay.Core.GameRules>("Assets/_Project/Settings/GameRules.asset");
            flow.raceIntroSettings = AssetDatabase.LoadAssetAtPath<Noddsay.Gameplay.RaceIntroSettings>("Assets/_Project/Settings/UI/RaceIntro.asset");
            flow.cameraUiSettings = AssetDatabase.LoadAssetAtPath<RaceCameraUiSettings>("Assets/_Project/Settings/UI/RaceCameraUi.asset");
            if (!flow.stages || flow.stages.Count == 0) throw new IOException("Stage catalog missing: " + StageCatalogPath);
            flow.river.Stage = flow.stages.At(0);
            flow.celebrationRaftPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Motion/VisionRaft.prefab");
            flow.editorInputMode = Noddsay.Core.MotionInputMode.Keyboard;
            flow.BuildScreens();
            TutorialPresentationInstaller.Configure(flow);
            CharacterSelectionPalette.Configure(flow.pages[(int)NodleihiPage.Character]);
            FrontendSettingsInstaller.Configure(flow);
            NodleihiOpeningVideoInstaller.Configure(flow);
            NodleihiTitleMenuInstaller.Configure(flow.pages[0], flow.titleFont);
            RankingScreenInstaller.Configure(flow);
            RacePhotoInstaller.Configure(flow);
            NodleihiResultInstaller.ConfigureSmileShutter(flow);
            ResultScreenPalette.Configure(flow);
            RaceStartSignalInstaller.Configure(flow);
            RaceWrongWayInstaller.Configure(flow);
            NodleihiFlow.DisableLegacyAccountPage(flow.pages[(int)NodleihiPage.Login]);
            NodleihiFlow.EnsureOptionsControls(flow.optionsPanel);
            RaceActionHudInstaller.Configure(flow);
            RaceMotionGuideInstaller.Configure(flow);
            var allText = string.Concat(root.GetComponentsInChildren<TMP_Text>(true).Select(t => t.text));
            flow.bodyFont.TryAddCharacters(allText); flow.titleFont.TryAddCharacters(allText);
            foreach (var page in flow.pages)
            {
                PrefabUtility.SaveAsPrefabAssetAndConnect(page, Prefabs + "/Screens/" + Array.IndexOf(flow.pages, page).ToString("00") + "_" + page.name + ".prefab", InteractionMode.AutomatedAction);
            }
            CompleteCurrent();
        }
        public static void CompleteCurrent()
        {
            var flow = UnityEngine.Object.FindFirstObjectByType<NodleihiFlow>();
            if (!flow) throw new InvalidOperationException("New sandbox root missing.");
            var root = flow.gameObject;
            SaveWidget(flow.Find<UnityEngine.UI.Button>(NodleihiPage.Character, "Slot0").gameObject, "Assets/_Project/Prefabs/Characters/Nodleihi/CharacterPreviewSlot.prefab");
            SaveWidget(flow.Find<RectTransform>(NodleihiPage.Race, "RaceCamera0").gameObject, Prefabs + "/Widgets/TeamCamera.prefab");
            SaveWidget(flow.Find<RectTransform>(NodleihiPage.Race, "Gauge0").gameObject, Prefabs + "/Widgets/BoosterGauge.prefab");
            Directory.CreateDirectory(Prefabs + "/Tutorial");
            for (int s = 0; s < NodleihiFlow.MotionCodes.Length; s++) SaveWidget(flow.Find<RectTransform>(NodleihiPage.Tutorial, "TutorialStep" + s).gameObject, Prefabs + "/Tutorial/0" + (s + 1) + "_" + NodleihiFlow.MotionCodes[s] + ".prefab");
            PrefabUtility.SaveAsPrefabAssetAndConnect(root, Prefabs + "/NodleihiUIRoot.prefab", InteractionMode.AutomatedAction);
            EditorSceneManager.SaveScene(root.scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            foreach (string path in new[] { ScenePath, flow.river.Stage ? flow.river.Stage.scenePath : null }) if (path != null && !scenes.Any(s => s.path == path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets(); Selection.activeGameObject = root;
            Debug.Log("[Nodleihi] Frontend 생성 완료: " + ScenePath);
        }
        private static void SaveWidget(GameObject source, string path)
        {
            var copy = UnityEngine.Object.Instantiate(source);
            copy.name = source.name;
            if (PrefabUtility.IsPartOfPrefabInstance(copy))
                PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(copy), PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            PrefabUtility.SaveAsPrefabAsset(copy, path);
            UnityEngine.Object.DestroyImmediate(copy);
        }
        private static TMP_FontAsset FontAsset(string name, string source)
        {
            string path = Art + "/Fonts/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path); if (existing) return existing;
            var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/StartScreen/UI/Fonts/" + source);
            if (!font) throw new IOException("Font source missing: " + source);
            var asset = TMP_FontAsset.CreateFontAsset(font, 48, 6, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            asset.name = "Nodleihi " + name;
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            foreach (var texture in asset.atlasTextures) AssetDatabase.AddObjectToAsset(texture, asset);
            return asset;
        }
        private static Sprite Sprite(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new IOException("Missing artwork: " + path);
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single; importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.maxTextureSize = 2048; importer.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        private static NodleihiCharacter[] CharacterCatalog()
        {
            var result = new NodleihiCharacter[8];
            string sheetPath = "Assets/_Project/Art/Characters/Nodleihi/FinalRoster.png";
            var importer = AssetImporter.GetAtPath(sheetPath) as TextureImporter;
            importer.maxTextureSize = 2048; importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var sheet = AssetDatabase.LoadAssetAtPath<Texture2D>(sheetPath);
            string[] names = { "아론", "오키", "폴리", "트리티", "페피", "포돈", "피기", "헤미" };
            for (int i = 0; i < 8; i++)
            {
                string path = "Assets/_Project/Settings/Characters/Nodleihi/Character" + (i + 1).ToString("00") + ".asset";
                var d = AssetDatabase.LoadAssetAtPath<NodleihiCharacter>(path);
                if (!d)
                {
                    d = ScriptableObject.CreateInstance<NodleihiCharacter>(); d.characterId = "final-" + (i + 1).ToString("00"); d.displayName = names[i];
                    AssetDatabase.CreateAsset(d, path);
                }
                float w = sheet.width / 4f, h = sheet.height / 2f;
                Rect rect = new Rect(i % 4 * w, i < 4 ? h : 0, w, h);
                var rendered = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/Characters/Nodleihi/Portraits/Char" + (i + 1).ToString("00") + ".png");
                if (rendered)
                {
                    d.portrait = rendered; EditorUtility.SetDirty(d);
                }
                else if (!d.portrait || d.portrait.rect != rect)
                {
                    if (d.portrait && AssetDatabase.IsSubAsset(d.portrait) && AssetDatabase.GetAssetPath(d.portrait) == path)
                        UnityEngine.Object.DestroyImmediate(d.portrait, true);
                    d.portrait = UnityEngine.Sprite.Create(sheet, rect, new Vector2(.5f, .5f), 100);
                    d.portrait.name = d.characterId + " portrait";
                    AssetDatabase.AddObjectToAsset(d.portrait, d); EditorUtility.SetDirty(d);
                }
                result[i] = d;
            }
            return result;
        }
        /// <summary>Updates the shared screen asset without rebuilding unrelated screens or map scenes.</summary>
        [MenuItem("noddsay/Nodleihi/Update Race Rank Presentation")]
        public static void UpdateRaceRanks()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            var style = EnsureRankStyle();
            string screenPath = Prefabs + "/Screens/06_Race.prefab";
            var screen = PrefabUtility.LoadPrefabContents(screenPath);
            try
            {
                for (int team = 0; team < MatchSession.TeamCount; team++)
                {
                    var rank = screen.transform.Find("Rank" + team) as RectTransform;
                    if (!rank) throw new InvalidOperationException("Missing rank anchor for team " + team);
                    var label = rank.Find("Value").GetComponent<TMP_Text>();
                    var effectRoot = rank.Find("Sparkles") as RectTransform;
                    for (int i = rank.childCount - 1; i >= 0; i--)
                        if (rank.GetChild(i) != label.transform && rank.GetChild(i) != effectRoot) UnityEngine.Object.DestroyImmediate(rank.GetChild(i).gameObject);
                    foreach (var graphic in rank.GetComponents<Graphic>()) UnityEngine.Object.DestroyImmediate(graphic);
                    var renderer = rank.GetComponent<CanvasRenderer>();
                    if (renderer) UnityEngine.Object.DestroyImmediate(renderer);
                    rank.anchoredPosition = new Vector2(rank.anchoredPosition.x, -14);
                    rank.sizeDelta = new Vector2(rank.sizeDelta.x, 100);
                    var rect = label.rectTransform;
                    rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                    rect.offsetMin = new Vector2(6, 0); rect.offsetMax = new Vector2(-12, 0);
                    if (!effectRoot) effectRoot = new GameObject("Sparkles", typeof(RectTransform)).GetComponent<RectTransform>();
                    effectRoot.SetParent(rank, false);
                    effectRoot.gameObject.layer = rank.gameObject.layer;
                    effectRoot.anchorMin = rect.anchorMin; effectRoot.anchorMax = rect.anchorMax;
                    effectRoot.pivot = rect.pivot; effectRoot.offsetMin = rect.offsetMin; effectRoot.offsetMax = rect.offsetMax;
                    var effect = effectRoot.GetComponent<RaceRankSparkles>();
                    if (!effect) effect = effectRoot.gameObject.AddComponent<RaceRankSparkles>();
                    var view = rank.GetComponent<RaceRankView>();
                    if (!view) view = rank.gameObject.AddComponent<RaceRankView>();
                    view.Configure(label, style, team != 0, team + 1, effect);
                }
                PrefabUtility.SaveAsPrefabAsset(screen, screenPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(screen); }

            string rootPath = Prefabs + "/NodleihiUIRoot.prefab";
            var root = PrefabUtility.LoadPrefabContents(rootPath);
            try
            {
                var flow = root.GetComponent<NodleihiFlow>();
                flow.rankStyle = style;
                var bindings = new SerializedObject(flow);
                var ranks = bindings.FindProperty("raceRanks");
                ranks.arraySize = MatchSession.TeamCount;
                for (int team = 0; team < ranks.arraySize; team++)
                    ranks.GetArrayElementAtIndex(team).objectReferenceValue = flow.pages[(int)NodleihiPage.Race]
                        .transform.Find("Rank" + team).GetComponent<RaceRankView>();
                var slots = bindings.FindProperty("raceItemSlots");
                slots.arraySize = MatchSession.TeamCount * RaceItems.MaximumHeld;
                for (int team = 0; team < MatchSession.TeamCount; team++)
                    for (int slot = 0; slot < RaceItems.MaximumHeld; slot++)
                        slots.GetArrayElementAtIndex(team * RaceItems.MaximumHeld + slot).objectReferenceValue = flow.pages[(int)NodleihiPage.Race]
                            .transform.Find("Item" + team + "_" + slot).GetComponent<Button>();
                bindings.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, rootPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            Debug.Log("[Nodleihi] Shared race ranks updated; tune " + RankStylePath);
        }

        private static RaceRankStyle EnsureRankStyle()
        {
            var existing = AssetDatabase.LoadAssetAtPath<RaceRankStyle>(RankStylePath);
            if (existing) return existing;
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Settings/UI")) AssetDatabase.CreateFolder("Assets/_Project/Settings", "UI");
            var style = ScriptableObject.CreateInstance<RaceRankStyle>();
            style.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Art + "/Fonts/Jalnan2.asset");
            if (!style.font) throw new InvalidOperationException("Rank font is missing.");
            string materialPath = Art + "/Fonts/RaceRank.mat";
            style.material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!style.material)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(Art + "/Shaders/RaceRankText.shader");
                if (!shader) throw new InvalidOperationException("Rank text shader is missing.");
                var fontMaterial = style.font.material;
                style.material = new Material(shader) { name = "RaceRank", mainTexture = fontMaterial.mainTexture };
                foreach (string property in new[] { "_GradientScale", "_TextureWidth", "_TextureHeight", "_WeightNormal", "_WeightBold" })
                    style.material.SetFloat(property, fontMaterial.GetFloat(property));
                style.material.SetColor("_FaceColor", Color.white);
                style.material.SetColor("_OutlineColor", new Color(.08f, .055f, .025f, 1f));
                style.material.SetFloat("_OutlineWidth", 0f);
                style.material.SetFloat("_OutlineSoftness", 0f);
                style.material.SetFloat("_FaceDilate", .04f);
                AssetDatabase.CreateAsset(style.material, materialPath);
            }
            style.iridescence.SetKeys(new[]
            {
                new GradientColorKey(new Color(1f, .78f, .16f), 0f),
                new GradientColorKey(new Color(.6f, 1f, .48f), .2f),
                new GradientColorKey(new Color(.46f, .94f, 1f), .4f),
                new GradientColorKey(new Color(1f, .58f, .95f), .6f),
                new GradientColorKey(new Color(1f, .97f, .72f), .8f),
                new GradientColorKey(new Color(1f, .78f, .16f), 1f)
            }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            AssetDatabase.CreateAsset(style, RankStylePath);
            return style;
        }

        [MenuItem("noddsay/Nodleihi/Open Frontend")]
        public static void Open()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }
    }
}
