using System;
using System.Linq;
using Noddsay.Nodleihi.Characters;
using Noddsay.Nodleihi.MapSelection;
using Noddsay.Nodleihi.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static Noddsay.Nodleihi.UI.NodleihiUi;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>
    /// Builds the ranking page: one board per map side by side. The first three teams' crews stand on that
    /// map's podium (<see cref="RankingPodiumArt"/>) and the next seven are listed beneath, with the menu backdrop, pack panel, heading type
    /// and cream action of the result, map and character pages. The page is its own screen prefab, nested in
    /// the shared UI root as the flow's ninth page.
    /// </summary>
    public static class RankingScreenInstaller
    {
        public const string PagePath = NodleihiSandboxBuilder.Prefabs + "/Screens/08_Ranking.prefab";
        private const string RootPath = NodleihiSandboxBuilder.Prefabs + "/NodleihiUIRoot.prefab";
        private const string PageName = "Ranking";
        private const string Pack = "Assets/Hyper_Casual_UI/Sprites/";
        private const string Art = "Assets/_Project/Art/UI/Nodleihi/";
        private const string MapFonts = MapSelectionBuilder.Art + "/Fonts/";

        // 1280 x 720 canvas units with a top-left origin, as on the other pages.
        private static readonly Rect FirstBoard = new Rect(30, 106, 600, 536);
        private const float BoardGap = 20;
        private static readonly Vector2 BoardPadding = new Vector2(20, 14);
        // Inside a board's padded area, from the top: map title, podium, listed places.
        private const float PodiumTop = 36, PodiumHeight = 279;
        private const int ListPlaces = 7;
        private const float ListTop = 319, RowHeight = 24, RowStride = 27, TimeLeft = 400;
        // The podium's blocks come from RankingPodiumArt. Arrays below are indexed by place: first, second, third.
        private const float FootOverlap = 5;
        private static readonly float[] CrewHeight = { 104, 92, 92 };
        // Under each block, a plate in its colour names the team and finish time.
        private const float PlateHeight = 50, PlateGap = 4, PlateInset = 3;
        private static readonly string[] PlateTint = { "FFEBB0", "E9EEF3", "F6D9BF" };
        // Map destination asset and the region label its map card carries.
        private static readonly (string asset, string region)[] Maps = { ("River", "01  강"), ("Desert", "02  사막") };

        [MenuItem("noddsay/UI/Install Ranking Screen")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            var screen = SaveScreen();
            var root = PrefabUtility.LoadPrefabContents(RootPath);
            try
            {
                var flow = root.GetComponent<NodleihiFlow>();
                var nested = flow.canvasRoot.Find(PageName);
                Register(flow, nested ? nested.gameObject : (GameObject)PrefabUtility.InstantiatePrefab(screen, flow.canvasRoot));
                PrefabUtility.SaveAsPrefabAsset(root, RootPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            Debug.Log("[Nodleihi] Ranking screen installed: " + PagePath);
        }

        /// <summary>Adds the page to a flow being built from scratch; the sandbox builder saves it with the other screens.</summary>
        public static void Configure(NodleihiFlow flow)
        {
            var existing = flow.canvasRoot.Find(PageName);
            var page = existing ? existing.gameObject : NewPage(flow.canvasRoot);
            Configure(page);
            Register(flow, page);
        }

        /// <summary>Rebuilds everything under the page root. Safe to run again.</summary>
        public static void Configure(GameObject page)
        {
            var root = page.transform;
            for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);
            Heading = Load<TMP_FontAsset>(Art + "Fonts/Jalnan2.asset");
            var titleFont = Load<TMP_FontAsset>(MapFonts + "MapTitle.asset");

            var backdrop = Image(root, "Background", Load<Sprite>(Art + "Backgrounds/MenuRiver.png"), 0, 0, 1280, 720);
            backdrop.preserveAspect = false;
            Panel(root, "Backdrop shade", 0, 0, 1280, 720, new Color(.04f, .17f, .22f, .24f), 0);

            // Overline and outlined white heading, as on the map, character and result pages.
            var overline = Text(root, "Overline", "랭킹", 42, 30, 270, 20, 12, Hex("E4FFED"), true, TextAlignmentOptions.MidlineLeft);
            overline.font = titleFont; overline.characterSpacing = 3;
            var shadow = overline.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(.03f, .17f, .22f, .42f); shadow.effectDistance = new Vector2(1, -2);
            var heading = Text(root, "Heading", "노 전당", 40, 50, 560, 56, 38, Color.white, true, TextAlignmentOptions.MidlineLeft);
            heading.font = titleFont; heading.textWrappingMode = TextWrappingModes.NoWrap;
            heading.fontSharedMaterial = Load<Material>(MapFonts + "MapHeadingOutline.mat"); heading.UpdateMeshPadding();

            RankingPodiumArt.Ensure();
            var characters = Characters();
            for (int map = 0; map < Maps.Length; map++) Board(root, map, titleFont, characters);

            var back = Button(root, "Back", "처음으로", 40, 652, 148, 44);
            FrontendSettingsSkin.Action(back, false);
            back.GetComponentInChildren<TMP_Text>(true).fontSize = 17;
            RegisterGlyphs(root);
        }

        /// <summary>Dynamic fonts add glyphs on demand; registering the authored text keeps the atlases ready for first show.</summary>
        private static void RegisterGlyphs(Transform root)
        {
            foreach (var texts in root.GetComponentsInChildren<TMP_Text>(true).Where(text => text.font).GroupBy(text => text.font))
            {
                var font = texts.Key;
                string needed = new string(string.Concat(texts.Select(text => text.text)).Where(c => !char.IsWhiteSpace(c) && !font.HasCharacter(c)).Distinct().ToArray());
                if (needed.Length == 0) continue;
                font.TryAddCharacters(needed, out string missing);
                if (!string.IsNullOrWhiteSpace(missing)) Debug.LogWarning("[Nodleihi] Ranking font " + font.name + " lacks glyphs: " + missing);
                AssetDatabase.SaveAssetIfDirty(font);
            }
        }

        /// <summary>Cream pack panel for one map: its region badge and title, the podium, then the listed places.</summary>
        private static void Board(Transform root, int index, TMP_FontAsset titleFont, NodleihiCharacter[] characters)
        {
            var map = Load<MapDestination>(MapSelectionBuilder.Settings + "/" + Maps[index].asset + ".asset");
            float x = FirstBoard.x + index * (FirstBoard.width + BoardGap);
            var face = Image(root, "Board" + index, Load<Sprite>(Pack + "Panel_Sprites/Claim reward popup.png"), x, FirstBoard.y, FirstBoard.width, FirstBoard.height);
            face.type = UnityEngine.UI.Image.Type.Sliced; face.preserveAspect = false; face.pixelsPerUnitMultiplier = 1;
            var board = face.transform;
            float left = BoardPadding.x, top = BoardPadding.y, width = FirstBoard.width - 2 * BoardPadding.x;
            float height = FirstBoard.height - 2 * BoardPadding.y;

            var badge = Panel(board, "Region badge", left, top + 5, 74, 26, map.accent, 13);
            badge.bottomColor = map.accent;
            Text(badge.transform, "Region", Maps[index].region, 0, 0, 74, 26, 12, Navy, true).font = titleFont;
            var title = Text(board, "Title", map.title, left + 86, top, width - 86, 36, 23, Navy, true, TextAlignmentOptions.MidlineLeft);
            title.font = titleFont; title.textWrappingMode = TextWrappingModes.NoWrap;

            var view = face.gameObject.AddComponent<RankingBoardView>();
            view.stage = map.stage;
            var podium = Node(board, "Podium", left, top + PodiumTop, width, PodiumHeight);
            view.podium = podium.gameObject;
            // The blocks stand on a ground line above the name plates, centred in the board.
            float ground = PodiumHeight - PlateHeight - PlateGap, blocksLeft = (width - RankingPodiumArt.SpriteSize.x) / 2;
            Image(podium, "Blocks", Load<Sprite>(RankingPodiumArt.Path), blocksLeft, ground - RankingPodiumArt.SpriteSize.y, RankingPodiumArt.SpriteSize.x, RankingPodiumArt.SpriteSize.y);
            view.steps = new RankingBoardView.Step[RankingPodiumArt.Places];
            for (int place = 0; place < view.steps.Length; place++)
            {
                // Placeholder crews for the authored prefab; the flow replaces them when the page opens.
                int crew = (index * view.steps.Length + place) * 2;
                view.steps[place] = Step(podium, place, blocksLeft + RankingPodiumArt.Centre(place), ground, titleFont, characters[crew % characters.Length], characters[(crew + 1) % characters.Length]);
            }
            // The crown floats over the first-place crew.
            float crownTop = ground - RankingPodiumArt.StandHeight(0) + FootOverlap - CrewHeight[0] - 22;
            view.crown = Image(podium, "Crown", Load<Sprite>(Pack + "Icons/crown.png"), blocksLeft + RankingPodiumArt.Centre(0) - 15, crownTop, 30, 26).gameObject;

            var rows = Node(board, "Rows", left, top + ListTop, width, height - ListTop);
            view.rows = new RankingBoardView.Row[ListPlaces];
            for (int row = 0; row < ListPlaces; row++) view.rows[row] = Row(rows, row, view.steps.Length + row + 1, width);
            view.notice = Text(board, "Notice", view.emptyNotice, left, top + PodiumTop, width, height - PodiumTop, 20, Hex("314D59"), true);
            view.notice.gameObject.SetActive(false);
        }

        /// <summary>
        /// One place on the podium, centred on its block: the rank numeral on the block's front, the crew on its
        /// top and, under the ground line, a plate with the team and finish time.
        /// </summary>
        private static RankingBoardView.Step Step(Transform podium, int place, float centre, float ground, TMP_FontAsset titleFont, NodleihiCharacter first, NodleihiCharacter second)
        {
            float width = RankingPodiumArt.BlockWidth, figure = CrewHeight[place], face = RankingPodiumArt.FaceHeight(place);
            var root = Node(podium, "Step" + place, centre - width / 2, 0, width, PodiumHeight);
            // White numeral with the heading's navy outline, readable on gold, silver and bronze alike.
            var numeral = Text(root, "Rank", (place + 1).ToString(), 0, ground - RankingPodiumArt.FaceBottom - face, width, face, Mathf.Round(face * .7f), Color.white, true);
            numeral.font = titleFont; numeral.textWrappingMode = TextWrappingModes.NoWrap; numeral.overflowMode = TextOverflowModes.Overflow;
            numeral.fontSharedMaterial = Load<Material>(MapFonts + "MapHeadingOutline.mat"); numeral.UpdateMeshPadding();

            // The pair overlaps each other and sinks slightly into the block's top, so they read as standing on it together.
            float spread = figure * .36f, feet = ground - RankingPodiumArt.StandHeight(place) + FootOverlap;
            var step = new RankingBoardView.Step
            {
                first = Figure(root, "Crew0", first, width / 2 - spread, feet, figure),
                second = Figure(root, "Crew1", second, width / 2 + spread, feet, figure),
            };

            float plate = ground + PlateGap, plateWidth = width - 2 * PlateInset, textWidth = plateWidth - 16;
            Panel(root, "Plate", PlateInset, plate, plateWidth, PlateHeight, Hex(PlateTint[place]), 14).bottomColor = Hex(PlateTint[place]);
            step.team = Text(root, "Team", "TEAM", PlateInset + 8, plate + 3, textWidth, 26, 20, Navy, true);
            // Team names are typed by players: show them as written, never as markup, and shrink long ones to fit.
            step.team.richText = false; step.team.textWrappingMode = TextWrappingModes.NoWrap;
            step.team.enableAutoSizing = true; step.team.fontSizeMin = 10; step.team.fontSizeMax = 20;
            step.time = Text(root, "Time", "00:00.00", PlateInset + 8, plate + 27, textWidth, 20, 16, Navy, true);
            step.time.textWrappingMode = TextWrappingModes.NoWrap;
            return step;
        }

        private static UnityEngine.UI.Image Figure(Transform step, string name, NodleihiCharacter character, float centre, float feet, float size) =>
            Image(step, name, character.standing, centre - size / 2, feet - size, size, size);

        /// <summary>One listed place: a lane with its rank, team and finish time.</summary>
        private static RankingBoardView.Row Row(Transform rows, int index, int rank, float width)
        {
            var row = Node(rows, "Row" + index, 0, index * RowStride, width, RowHeight);
            var tint = new Color(Navy.r, Navy.g, Navy.b, .06f);
            Panel(row, "Lane", 0, 0, width, RowHeight, tint, 10).bottomColor = tint;
            Text(row, "Rank", rank.ToString(), 4, 0, 48, RowHeight, 17, Navy, true);
            var team = Text(row, "Team", "TEAM", 60, 0, TimeLeft - 68, RowHeight, 16, Navy, true, TextAlignmentOptions.MidlineLeft);
            // Team names are typed by players: show them as written and never as markup.
            team.richText = false; team.textWrappingMode = TextWrappingModes.NoWrap;
            var time = Text(row, "Time", "00:00.00", TimeLeft, 0, width - TimeLeft - 12, RowHeight, 16, Navy, true, TextAlignmentOptions.MidlineRight);
            time.textWrappingMode = TextWrappingModes.NoWrap;
            return new RankingBoardView.Row { root = row.gameObject, team = team, time = time };
        }

        /// <summary>The eight character definitions, each with its whole-figure render (made on first use).</summary>
        private static NodleihiCharacter[] Characters()
        {
            CharacterSelectionPortraits.EnsureStanding();
            var characters = new NodleihiCharacter[8];
            for (int i = 0; i < characters.Length; i++)
            {
                characters[i] = Load<NodleihiCharacter>($"Assets/_Project/Settings/Characters/Nodleihi/Character{i + 1:00}.asset");
                var standing = Load<Sprite>(CharacterSelectionPortraits.StandingPathFor(i));
                if (characters[i].standing == standing) continue;
                characters[i].standing = standing; EditorUtility.SetDirty(characters[i]);
            }
            return characters;
        }

        private static GameObject SaveScreen()
        {
            // Editing the existing asset in place keeps the page's id, which the UI root's nested copy points at.
            bool update = AssetDatabase.LoadAssetAtPath<GameObject>(PagePath);
            var scene = update ? default : EditorSceneManager.NewPreviewScene();
            GameObject page;
            if (update) page = PrefabUtility.LoadPrefabContents(PagePath);
            else SceneManager.MoveGameObjectToScene(page = NewPage(null), scene);
            try
            {
                Configure(page);
                return PrefabUtility.SaveAsPrefabAsset(page, PagePath);
            }
            finally
            {
                if (update) PrefabUtility.UnloadPrefabContents(page); else EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static GameObject NewPage(Transform parent)
        {
            var rect = Node(parent, PageName, 0, 0, 1280, 720);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f); rect.anchoredPosition = Vector2.zero;
            return rect.gameObject;
        }

        /// <summary>Places the page after the result page, hidden like every page the flow has not opened, and records it as the flow's ranking page.</summary>
        private static void Register(NodleihiFlow flow, GameObject page)
        {
            page.name = PageName; page.SetActive(false);
            page.transform.SetSiblingIndex(flow.pages[(int)NodleihiPage.Result].transform.GetSiblingIndex() + 1);
            int index = (int)NodleihiPage.Ranking;
            if (flow.pages.Length <= index) Array.Resize(ref flow.pages, index + 1);
            flow.pages[index] = page;
            EditorUtility.SetDirty(flow);
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new InvalidOperationException("Ranking screen asset is missing: " + path);
            return asset;
        }
    }
}
