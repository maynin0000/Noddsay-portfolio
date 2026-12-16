using System;
using System.IO;
using System.Linq;
using Noddsay.StartScreen;
using Noddsay.StartScreen.Editor;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using StartUI = Noddsay.StartScreen.Editor.StartScreenUIBuilder;

namespace Noddsay.Character.Editor
{
    // Creates (or rebuilds the UI of) scene 02: six character cards over a four-seat boat preview.
    public static class CharacterSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox/02_Character.unity";
        private const string ArtFolder = "Assets/_Project/Art/Textures/Characters/";
        private const string RootName = "Character Select UI";
        private static readonly (string id, string file, string name)[] Characters =
        {
            ("wing_band", "01_WingBand", "날개 머리띠"),
            ("ribbon", "02_Ribbon", "리본"),
            ("rope_knot", "03_RopeKnot", "밧줄 매듭"),
            ("shell_band", "04_ShellBand", "조개 머리띠"),
            ("wave_band", "05_WaveBand", "물결 머리띠"),
            ("sun_medallion", "06_SunMedallion", "태양 메달"),
        };
        private static readonly Color Yellow = new Color(1f, .93f, .17f);
        private static readonly Color Amber = new Color(1f, .67f, .025f);
        private static readonly Color Muted = new Color(.25f, .31f, .36f);
        private static readonly Color Wood = new Color(.62f, .37f, .17f);
        private static readonly Color WoodDark = new Color(.42f, .23f, .1f);
        private static readonly Color Water = new Color(.16f, .62f, .78f);
        private static readonly Color Error = new Color(.72f, .15f, .08f);

        [MenuItem("noddsay/02 Character/Build Character Scene")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play mode before building the character scene.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = File.Exists(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                : CreateScene();
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == RootName) UnityEngine.Object.DestroyImmediate(root);

            StartUI.PrepareFonts();
            Sprite[] art = Characters.Select(c => ImportSprite(ArtFolder + c.file + ".png")).ToArray();
            BuildUI(art);
            StartUI.EnsureEventSystem();
            AddToBuildSettings();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("NODDSAY_CHARACTER_SCENE_BUILT " + Characters.Length + " characters | " + ScenePath);
        }

        private static Scene CreateScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.55f, .82f, .93f);
            EditorSceneManager.SaveScene(scene, ScenePath);
            return scene;
        }

        private static void BuildUI(Sprite[] art)
        {
            var canvasObject = new GameObject(RootName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            RectTransform canvas = (RectTransform)canvasObject.transform;
            StartUI.Surface(StartUI.FullRect("Sky", canvas), new Color(.62f, .86f, .96f), new Color(.93f, .96f, .86f), 0, false);
            RectTransform safe = StartUI.FullRect("Safe Area", canvas);
            safe.gameObject.AddComponent<StartScreenSafeArea>();

            var view = canvasObject.AddComponent<CharacterSelectView>();
            view.options = Characters.Select((c, i) => new CharacterOption { id = c.id, displayName = c.name, front = art[i], back = art[i] }).ToArray();

            StartUI.Label("Title", safe, "캐릭터를 골라 주세요", new Vector2(0, 455), new Vector2(900, 64), 46, StartUI.Navy, true);
            StartUI.Label("Subtitle", safe, "1P부터 4P까지 차례대로 골라 주세요", new Vector2(0, 405), new Vector2(900, 40), 24, Muted, false);
            Button back = StartUI.CreateButton("Back", safe, "‹  뒤로", Vector2.zero, new Vector2(220, 62), StartUI.Cream, new Color(.95f, .89f, .72f), 24);
            Corner((RectTransform)back.transform, new Vector2(0, 1), new Vector2(147, -54));
            RectTransform badge = StartUI.Rect("Team Badge", safe, Vector2.zero, new Vector2(320, 56));
            Corner(badge, Vector2.one, new Vector2(-190, -54));
            StartUI.Surface(badge, StartUI.Cream, new Color(.95f, .89f, .72f), 28, true);
            view.teamBadge = StartUI.Label("Label", badge, "", Vector2.zero, new Vector2(290, 40), 22, StartUI.Navy, false);

            view.cards = new CharacterCard[Characters.Length];
            const float cardWidth = 250, gap = 22;
            float startX = -(Characters.Length - 1) * (cardWidth + gap) / 2;
            for (int i = 0; i < Characters.Length; i++)
                view.cards[i] = Card(safe, "Card " + Characters[i].file, new Vector2(startX + i * (cardWidth + gap), 215), art[i]);

            BuildBoat(safe, view);
            view.statusText = StartUI.Label("Status", safe, "", new Vector2(0, -410), new Vector2(900, 40), 22, Error, false);
            Button next = StartUI.CreateButton("Next", safe, "다음  ▶", new Vector2(0, -470), new Vector2(360, 84), Yellow, Amber, 34);

            UnityEventTools.AddPersistentListener(next.onClick, view.Next);
            UnityEventTools.AddPersistentListener(back.onClick, view.Back);
        }

        private static CharacterCard Card(RectTransform parent, string name, Vector2 pos, Sprite sprite)
        {
            RectTransform rt = StartUI.Rect(name, parent, pos, new Vector2(250, 300));
            var card = rt.gameObject.AddComponent<CharacterCard>();
            card.edge = StartUI.Surface(rt, Muted, Muted, 22, true);
            RectTransform face = Inset(StartUI.FullRect("Face", rt), 5);
            RoundedPanel faceGraphic = StartUI.Surface(face, Color.white, new Color(.96f, .97f, .97f), 18, false);
            RectTransform portrait = StartUI.Rect("Portrait", face, new Vector2(0, 42), new Vector2(226, 178));
            card.portrait = portrait.gameObject.AddComponent<Image>();
            card.portrait.sprite = sprite;
            card.portrait.preserveAspect = true;
            card.portrait.raycastTarget = false;
            card.nameLabel = StartUI.Label("Name", face, "", new Vector2(0, -80), new Vector2(220, 36), 26, StartUI.Navy, true);
            RectTransform chip = StartUI.Rect("Owner Chip", face, new Vector2(0, -118), new Vector2(84, 34));
            card.ownerChip = StartUI.Surface(chip, StartUI.Navy, StartUI.Navy, 17, false);
            card.ownerLabel = StartUI.Label("Owner", face, "선택 가능", new Vector2(0, -118), new Vector2(200, 32), 19, Muted, false);
            card.button = rt.gameObject.AddComponent<Button>();
            card.button.targetGraphic = faceGraphic;
            ColorBlock colors = card.button.colors;
            colors.highlightedColor = new Color(1f, .98f, .86f);
            colors.pressedColor = new Color(.86f, .9f, .9f);
            colors.disabledColor = new Color(.8f, .8f, .8f, .9f);
            card.button.colors = colors;
            return card;
        }

        private static void BuildBoat(RectTransform parent, CharacterSelectView view)
        {
            RectTransform panel = StartUI.Rect("Boat Preview", parent, new Vector2(0, -195), new Vector2(1600, 380));
            StartUI.Surface(panel, StartUI.Cream, new Color(.94f, .89f, .76f), 34, true);
            RectTransform water = StartUI.Rect("Water", panel, new Vector2(0, -135), new Vector2(1600, 110));
            StartUI.Surface(water, Water, new Color(.08f, .45f, .62f), 34, false);
            TextMeshProUGUI title = StartUI.Label("Boat Title", panel, "우리 배", new Vector2(-600, 150), new Vector2(340, 40), 30, StartUI.Navy, true);
            title.alignment = TextAlignmentOptions.MidlineLeft;
            TextMeshProUGUI sub = StartUI.Label("Boat Subtitle", panel, "고르면 바로 자리에 타요", new Vector2(-600, 112), new Vector2(340, 32), 21, Muted, false);
            sub.alignment = TextAlignmentOptions.MidlineLeft;

            for (int side = -1; side <= 1; side += 2)
            {
                RectTransform oar = StartUI.Rect(side < 0 ? "Left Oar" : "Right Oar", panel, new Vector2(500 * side, -105), new Vector2(300, 14));
                oar.localRotation = Quaternion.Euler(0, 0, 22 * side);
                StartUI.Surface(oar, Wood, WoodDark, 7, false);
            }

            string[] chips = { "1P", "2P", "3P", "4P" };
            RectTransform[] seats = new RectTransform[4];
            for (int p = 0; p < 4; p++)
            {
                float x = -420 + 280 * p;
                RectTransform seat = StartUI.Rect((p + 1) + "P Seat", panel, new Vector2(x, 20), new Vector2(240, 210));
                StartUI.Surface(seat, Color.white, Color.white, 24, false);
                seat.gameObject.AddComponent<RectMask2D>();
                // The art shows the back view on its left two thirds, so the seat frames that part.
                RectTransform figure = StartUI.Rect("Figure", seat, Vector2.zero, new Vector2(300, 236));
                figure.anchorMin = figure.anchorMax = figure.pivot = Vector2.zero;
                figure.anchoredPosition = new Vector2(-6, -16);
                view.seats[p] = figure.gameObject.AddComponent<Image>();
                view.seats[p].raycastTarget = false;
                seats[p] = seat;

                view.seatNames[p] = StartUI.Label("Seat Name", panel, "?", new Vector2(x, -150), new Vector2(240, 36), 24, Color.white, true);
                Button repick = StartUI.CreateButton("Repick", panel, "다시 고르기", new Vector2(x, 160), new Vector2(200, 52), Color.white,
                    new Color(.92f, .95f, .95f), 21);
                view.repickButtons[p] = repick;
                RectTransform picking = StartUI.Rect("Picking Badge", panel, new Vector2(x, 160), new Vector2(200, 48));
                StartUI.Surface(picking, StartUI.Navy, StartUI.Navy, 24, false);
                StartUI.Label("Label", picking, "지금 고르는 중", Vector2.zero, new Vector2(190, 36), 21, Color.white, false);
                view.pickingBadges[p] = picking.gameObject;
            }

            RectTransform hull = StartUI.Rect("Hull", panel, new Vector2(0, -80), new Vector2(1240, 76));
            StartUI.Surface(hull, Wood, WoodDark, 38, true);
            for (int p = 0; p < 4; p++)
            {
                RectTransform chip = StartUI.Rect((p + 1) + "P Chip", hull, new Vector2(-420 + 280 * p, 0), new Vector2(210, 44));
                StartUI.Surface(chip, p == 0 ? StartUI.Navy : Color.white, p == 0 ? StartUI.Navy : Color.white, 22, false);
                StartUI.Label("Label", chip, chips[p], Vector2.zero, new Vector2(200, 34), 20, p == 0 ? Color.white : StartUI.Navy, true);
            }
        }

        private static Sprite ImportSprite(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing character art " + path);
            if (importer.textureType != TextureImporterType.Sprite || importer.maxTextureSize != 512)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.maxTextureSize = 512;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void AddToBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == ScenePath)) return;
            int entry = scenes.FindIndex(s => s.path == StartScreenSceneBuilder.ScenePath);
            scenes.Insert(entry + 1, new EditorBuildSettingsScene(ScenePath, false));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void Corner(RectTransform rt, Vector2 anchor, Vector2 position)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.anchoredPosition = position;
        }

        private static RectTransform Inset(RectTransform rt, float amount)
        {
            rt.offsetMin = new Vector2(amount, amount);
            rt.offsetMax = new Vector2(-amount, -amount);
            return rt;
        }
    }
}
