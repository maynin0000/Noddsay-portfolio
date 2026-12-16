using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.Core;
using Noddsay.Nodleihi.MapSelection;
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
    public static class MapSelectionBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox/Sandbox_MapSelection_Presentation.unity";
        public const string Art = "Assets/_Project/Art/UI/MapSelection";
        public const string WorldPath = "Assets/_Project/Prefabs/UI/Nodleihi/MapSelectionWorld.prefab";
        public const string PagePath = "Assets/_Project/Prefabs/UI/Nodleihi/Screens/03_Map.prefab";
        public const string Settings = "Assets/_Project/Settings/UI/MapSelection";
        public const string Output = "Artifacts/MapSelection180";

        [MenuItem("noddsay/Map Selection/Testing/Open isolated sandbox")]
        public static void Create()
        {
            if (File.Exists(ScenePath)) { EditorSceneManager.OpenScene(ScenePath); return; }
            Build();
        }
        public static void BuildAndReview()
        {
            Build();
            MapSelectionReview.RunBootstrap();
        }
        public static void RebuildPageAndReview()
        {
            RebuildPage();
            MapSelectionReview.RunBootstrap();
        }
        // Targeted migration: retain every object/file ID, font, illustration and scene binding.
        [MenuItem("noddsay/Map Selection/Normalize destination card spacing")]
        public static void NormalizeCardLayout()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play before editing destination cards.");
            MapSelectionWorkspace.StopPreview();
            var page = PrefabUtility.LoadPrefabContents(PagePath);
            try
            {
                var view = page.GetComponent<MapSelectionPresentation>();
                if (!view || view.cards == null || view.cards.Length < 2)
                    throw new InvalidOperationException("The map page must contain its destination cards.");
                foreach (var card in view.cards)
                {
                    var feedback = card.GetComponent<MapButtonFeedback>();
                    if (!feedback || !feedback.content)
                        throw new InvalidOperationException("Destination card feedback is incomplete.");
                    NormalizeCardVisual(feedback.content, feedback);
                }
                PrefabUtility.SaveAsPrefabAsset(page, PagePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
            Debug.Log("[MapSelection208] Destination cards keep equal spacing in every settled selection state.");
        }

        private static void NormalizeCardVisual(RectTransform visual, MapButtonFeedback feedback)
        {
            // Centre the temporary press/pop animation without moving any resting edge.
            Vector3 centre = visual.TransformPoint(visual.rect.center);
            visual.pivot = new Vector2(.5f, .5f);
            visual.position = centre;
            // Equal-height cards expand equally above/below their centre. Either selected row
            // therefore consumes the same half-height from the shared gap, while moving right.
            feedback.selectedScale = 1.04f;
            feedback.hoverScale = 1.025f;
            feedback.selectedOffset = new Vector2(8,0);
            feedback.hoverOffset = new Vector2(3,0);
            feedback.pressedScale = .985f;
            feedback.pressedOffset = Vector2.zero;
            feedback.selectionPopAmount = .045f;
        }

        [MenuItem("noddsay/Map Selection/Enable scrolling destination list")]
        public static void InstallDestinationScroll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play before editing the destination list.");
            MapSelectionWorkspace.StopPreview();
            var page = PrefabUtility.LoadPrefabContents(PagePath);
            try
            {
                ConfigureDestinationScroll(page);
                PrefabUtility.SaveAsPrefabAsset(page, PagePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
        }

        private static void ConfigureDestinationScroll(GameObject page)
        {
            var view = page.GetComponent<MapSelectionPresentation>();
            var existing = page.transform.Find("Destinations");
            var root = existing ? (RectTransform)existing : Node(page.transform,"Destinations",32,104,336,536);
            root.anchorMin = new Vector2(0,0);
            root.anchorMax = new Vector2(0,1);
            root.pivot = new Vector2(0,1);
            root.offsetMin = new Vector2(32,80);
            // Include the selected card's rightward motion and animated checkmark inside the clip.
            root.offsetMax = new Vector2(368,-104);
            var surface = root.GetComponent<UnityEngine.UI.Image>();
            if (!surface) surface = root.gameObject.AddComponent<UnityEngine.UI.Image>();
            surface.color = Color.clear;
            surface.raycastTarget = true;
            var mask = root.GetComponent<RectMask2D>();
            if (!mask) mask = root.gameObject.AddComponent<RectMask2D>();
            var content = root.Find("Content") as RectTransform;
            if (!content) content = Node(root,"Content",0,0,336,652);
            content.anchorMin = new Vector2(0,1);
            content.anchorMax = new Vector2(1,1);
            content.pivot = new Vector2(0,1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0,652);
            var unknown = page.transform.Find("Uncharted") ?? content.Find("Uncharted");
            if (!unknown) { BuildUncharted(content); unknown = content.Find("Uncharted"); }
            ConfigureUncharted((RectTransform)unknown);
            var rows = view.cards.Select(c => c.transform).Concat(new[] { unknown }).Where(t => t).ToArray();
            for (int i = 0; i < rows.Length; i++)
            {
                var item = (RectTransform)rows[i];
                if (i < view.cards.Length)
                {
                    var feedback = item.GetComponent<MapButtonFeedback>();
                    NormalizeCardVisual(feedback.content, feedback);
                }
                item.SetParent(content, false);
                item.SetSiblingIndex(i);
                var layout = item.GetComponent<LayoutElement>();
                if (!layout) layout = item.gameObject.AddComponent<LayoutElement>();
                layout.minWidth = layout.preferredWidth = 288;
                layout.minHeight = layout.preferredHeight = 186;
                layout.flexibleWidth = layout.flexibleHeight = 0;
            }
            var group = content.GetComponent<VerticalLayoutGroup>();
            if (!group) group = content.gameObject.AddComponent<VerticalLayoutGroup>();
            group.padding = new RectOffset(8,40,28,28);
            group.spacing = 19;
            group.childAlignment = TextAnchor.UpperLeft;
            group.childControlHeight = group.childControlWidth = true;
            group.childForceExpandHeight = group.childForceExpandWidth = false;
            var fit = content.GetComponent<ContentSizeFitter>();
            if (!fit) fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            var scroll = root.GetComponent<ScrollRect>();
            if (!scroll) scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.content = content; scroll.viewport = root;
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true; scroll.decelerationRate = .12f; scroll.scrollSensitivity = 32;
            var behavior = root.GetComponent<MapDestinationScroll>();
            if (!behavior) behavior = root.gameObject.AddComponent<MapDestinationScroll>();
            behavior.scroll = scroll;
            var edge = root.GetComponent<MapScrollEdgeBlur>();
            if (!edge) edge = root.gameObject.AddComponent<MapScrollEdgeBlur>();
            edge.viewport = root;
            edge.blurShader = AssetDatabase.LoadAssetAtPath<Shader>(Art + "/Effects/MapScrollEdge.shader");
            edge.edgePixels = 24;
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            behavior.Refresh();
        }

        public static void InstallWorldInteraction()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            MapSelectionWorkspace.StopPreview();
            var world = PrefabUtility.LoadPrefabContents(WorldPath);
            try
            {
                ConfigureWorldPicking(world.GetComponent<MapDioramaRig>());
                PrefabUtility.SaveAsPrefabAsset(world,WorldPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(world); }
            var page = PrefabUtility.LoadPrefabContents(PagePath);
            try
            {
                ConfigureWorldInput(page.GetComponent<MapSelectionPresentation>());
                PrefabUtility.SaveAsPrefabAsset(page,PagePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
        }

        public static void ConfigureWorldPicking(MapDioramaRig rig)
        {
            var picker = rig.GetComponent<MapDioramaPicking>();
            if (!picker) picker = rig.gameObject.AddComponent<MapDioramaPicking>();
            picker.destinations = new[]
            {
                rig.transform.Cast<Transform>().First(t => t.name.StartsWith("01 • Poseidon's river")),
                rig.transform.Cast<Transform>().First(t => t.name.StartsWith("02 • Helios' dunes"))
            }.Concat(rig.transform.Cast<Transform>().Where(t => t.name == Noddsay.Editor.ChristmasMapBuilder.IslandName)).ToArray();
        }

        private static void ConfigureWorldInput(MapSelectionPresentation view)
        {
            view.viewport.raycastTarget = true;
            var interaction = view.viewport.GetComponent<MapBackdropInteraction>();
            if (!interaction) interaction = view.viewport.gameObject.AddComponent<MapBackdropInteraction>();
            interaction.presentation = view;
            var legacyHint = view.transform.Find("Overview hint");
            if (legacyHint) Object.DestroyImmediate(legacyHint.gameObject);
            // CanvasGroup alone does not create a raycast surface. Block the world behind the paper.
            var paper = view.details.transform.Find("Paper rim").GetComponent<Graphic>();
            paper.raycastTarget = true;
            foreach (var card in view.cards)
            {
                var feedback = card.GetComponent<MapButtonFeedback>();
                if (feedback.selectedMark && feedback.selectedMark.TryGetComponent<Graphic>(out var mark))
                    mark.raycastTarget = true;
            }
        }
        // Allows UI iteration without replacing an artist's world arrangement.
        [MenuItem("noddsay/Map Selection/Rebuild UI from current assets")]
        public static void RebuildPage()
        {
            if(EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before authoring.");
            MapSelectionWorkspace.StopPreview();
            var world=AssetDatabase.LoadAssetAtPath<MapDioramaRig>(WorldPath);
            var destinations=new[]{AssetDatabase.LoadAssetAtPath<MapDestination>(Settings+"/River.asset"),AssetDatabase.LoadAssetAtPath<MapDestination>(Settings+"/Desert.asset")};
            if(!world || destinations.Any(d=>!d)) throw new InvalidOperationException("Build the sandbox first.");
            var christmas=AssetDatabase.LoadAssetAtPath<MapDestination>(Settings+"/Christmas.asset");
            // The Christmas card needs its island close-up (noddsay/Christmas/5); never bind a card without a camera anchor.
            if(christmas && world.closeups.Length>destinations.Length) destinations=destinations.Append(christmas).ToArray();
            if(world.closeups.Length<destinations.Length) throw new InvalidOperationException("Each destination card needs a world close-up; rerun noddsay/Christmas/5 Add map selection card.");
            var page=PrefabUtility.LoadPrefabContents(PagePath);
            try
            {
                foreach(Transform child in page.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
                // Keep component file IDs stable: Frontend binds its saved world to this presenter.
                BuildPage(page,world,destinations);
                PrefabUtility.SaveAsPrefabAsset(page,PagePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
            AssetDatabase.SaveAssets();
            Debug.Log("[MapSelection180] Rebuilt map UI from current world and destination assets.");
        }
        // Explicit authoring command. Never runs on import, so artist edits are preserved.
        public static void Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before authoring.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save the open scene before authoring.");
            Directory.CreateDirectory(Art + "/Fonts"); Directory.CreateDirectory(Settings); Directory.CreateDirectory(Output);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var world = MapSelectionWorldBuilder.Build();
            var savedWorld = PrefabUtility.SaveAsPrefabAsset(world.gameObject, WorldPath).GetComponent<MapDioramaRig>();
            Object.DestroyImmediate(world.gameObject);
            var river = Destination("River", "포세이돈의 물장난", "포세이돈이 삼지창은 숨겨 놓고 노 두 개만 내어준 물길. 어떻게든 집으로 가자!", "18BDA7");
            river.stage = AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/_Project/Settings/Stages/Stage01_River.asset");
            river.difficulty = 1;
            var desert = Destination("Desert", "헬리오스의 모래시계", "헬리오스는 퇴근했는데 모래는 아직 식지 않은 태양의 유배지. 사막에서 잠들 순 없지!", "EDAB3D");
            desert.stage = null;
            desert.difficulty = 2;
            EditorUtility.SetDirty(river); EditorUtility.SetDirty(desert);
            var page = PrefabUtility.LoadPrefabContents(PagePath);
            try
            {
                foreach (Transform child in page.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
                BuildPage(page, savedWorld, new[] { river, desert });
                PrefabUtility.SaveAsPrefabAsset(page, PagePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
            var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab"));
            var flow = root.GetComponent<NodleihiFlow>();
            flow.startPage = NodleihiPage.Map; flow.PreviewPage(NodleihiPage.Map);
            root.AddComponent<MapSelectionSandbox>();
            EditorSceneManager.SaveScene(scene, ScenePath); AssetDatabase.SaveAssets();
            Debug.Log("[MapSelection180] Authored destination presentation: " + ScenePath);
        }
        private static MapDestination Destination(string id,string title,string description,string accent)
        {
            string path=Settings+"/"+id+".asset";
            var data=AssetDatabase.LoadAssetAtPath<MapDestination>(path);
            if(!data) { data=ScriptableObject.CreateInstance<MapDestination>(); AssetDatabase.CreateAsset(data,path); }
            string image=Art+"/Concepts/"+id+"Concept.png";
            var importer=AssetImporter.GetAtPath(image) as TextureImporter;
            if(!importer) throw new FileNotFoundException(image);
            importer.textureType=TextureImporterType.Sprite; importer.spriteImportMode=SpriteImportMode.Single;
            importer.mipmapEnabled=false; importer.sRGBTexture=true; importer.maxTextureSize=2048;
            importer.textureCompression=TextureImporterCompression.CompressedHQ; importer.SaveAndReimport();
            data.title=title; data.description=description; data.accent=Hex(accent);
            data.conceptImage=AssetDatabase.LoadAssetAtPath<Sprite>(image); return data;
        }
        private static void BuildPage(GameObject page,MapDioramaRig world,MapDestination[] destinations)
        {
            Noddsay.Nodleihi.UI.NodleihiUi.Font=MenuFont("MalgunGothic","MapBody");
            Heading=MenuFont("Jalnan2","MapTitle");
            Heading.fallbackFontAssetTable=new List<TMP_FontAsset>{Noddsay.Nodleihi.UI.NodleihiUi.Font};
            var view=page.GetComponent<MapSelectionPresentation>();
            if(!view) view=page.AddComponent<MapSelectionPresentation>();
            view.worldPrefab=world; view.destinations=destinations;
            var p=page.transform;
            var raw=Node(p,"Living world",0,0,1280,720).gameObject.AddComponent<RawImage>(); raw.raycastTarget=false; view.viewport=raw;
            raw.rectTransform.anchorMin=raw.rectTransform.anchorMax=raw.rectTransform.pivot=new Vector2(.5f,.5f);
            raw.rectTransform.anchoredPosition=Vector2.zero;
            var blur=page.GetComponent<MapBackdropBlur>();
            if(!blur) blur=page.AddComponent<MapBackdropBlur>();
            blur.Configure(raw,AssetDatabase.LoadAssetAtPath<Shader>(Art+"/Effects/MapNavigationBlur.shader"),AssetDatabase.LoadAssetAtPath<Shader>(Art+"/Effects/MapNavigationComposite.shader"));
            blur.fullBlurUntil=.17f; blur.blurEndsAt=.40f; blur.radius=1.05f;
            blur.strength=.7f; blur.downsample=2; blur.iterations=2;
            blur.navigationWash=new Color(.98f,.99f,1,.02f); view.backdropBlur=blur;
            var overline=Text(p,"Overline","여행 지도",42,30,270,20,12,Hex("E4FFED"),true,TextAlignmentOptions.MidlineLeft);
            overline.characterSpacing=3; TextShadow(overline);
            var heading=Text(p,"Heading","어디로 떠날까요?",40,60,330,43,31,Color.white,true,TextAlignmentOptions.MidlineLeft);
            ConfigureHeadingOutline(heading);
            int count=destinations.Length;
            view.cards=new Button[count]; view.cardBorders=new Graphic[count]; view.cardStates=new TMP_Text[count];
            for(int i=0;i<count;i++)
            {
                var destination = destinations[i];
                var root=Node(p,destination.name,40,132+i*205,288,186);
                var visual=Node(root,"Visual",0,0,288,186);
                var shadow=Panel(visual,"Lift shadow",1,7,288,186,new Color(.04f,.18f,.2f,.28f),22);
                var border=Panel(visual,"Selection rim",0,0,288,186,Color.white,22); border.raycastTarget=true;
                var face=Panel(visual,"Face",4,4,280,178,Cream,18);
                var mask=Panel(visual,"Concept mask",7,7,274,130,Color.white,15); mask.gameObject.AddComponent<Mask>().showMaskGraphic=false;
                Image(mask.transform,"Concept",destinations[i].conceptImage,0,-12,274,154).preserveAspect=false;
                var tag=Panel(visual,"Region badge",17,17,68,23,new Color(.05f,.22f,.24f,.8f),11);
                Text(tag.transform,"Region",$"{i + 1:00}  {destination.region}",0,0,68,23,11,Color.white,true);
                Text(visual,"Caption",destinations[i].title,16,143,256,30,20,Hex("173C49"),true,TextAlignmentOptions.MidlineLeft);
                var state=Text(visual,"State",destination.cardSubtitle,17,171,250,1,0,Hex("497677"));
                state.gameObject.SetActive(false);
                var mark=Panel(visual,"Selected",244,-11,50,50,Hex("FFD768"),25);
                Panel(mark.transform,"Bright rim",3,3,44,44,Color.white,22);
                Panel(mark.transform,"Accent",6,6,38,38,Hex("18BDA7"),19);
                Glyph(mark.transform,"Check",MapSelectionGlyph.Shape.Check,13,12,25,25,Color.white);
                mark.gameObject.SetActive(false);
                var shine=Panel(visual,"Press glint",7,7,274,130,new Color(1,1,1,0),15);
                // Keep the label and badge above the transient glint.
                var b=root.gameObject.AddComponent<Button>(); b.targetGraphic=border;
                var feedback=root.gameObject.AddComponent<MapButtonFeedback>(); feedback.Configure(b,face,border,shadow,visual,mark.gameObject,shine);
                feedback.normalBorder=Color.white; feedback.selectedBorder=Hex("FFD66A"); feedback.hoverBorder=Hex("FFF2A5");
                NormalizeCardVisual(visual,feedback);
                feedback.normalFace=Hex("FFF9EB"); feedback.selectedFace=Hex("FFF2C7");
                view.cards[i]=b; view.cardBorders[i]=border; view.cardStates[i]=state;
            }
            BuildUncharted(p);
            ConfigureDestinationScroll(page);
            Action(p,"Back","이전으로",40,652,148,44,false);
            view.overviewButton=Action(p,"Overview","전체 풍경",1027,32,160,44,false);
            var info=Node(p,"Info",424,516,816,170);
            Panel(info,"Info shadow",0,7,816,170,new Color(.03f,.17f,.18f,.19f),25);
            Panel(info,"Paper rim",0,0,816,170,Color.white,25);
            Panel(info,"Paper",4,4,808,162,Hex("FFF9E9"),22);
            // The difficulty badge carries the gold stars, so the eyebrow aligns with the title.
            Text(info,"Eyebrow","선택한 여행지",28,16,220,22,12,Hex("A77329"),true,TextAlignmentOptions.MidlineLeft);
            ConfigureDifficultyBadge(info,view,Heading,PackSprite("Icons/star golden.png"));
            view.title=Text(info,"MapTitle","",28,43,752,43,31,Hex("173C49"),true,TextAlignmentOptions.MidlineLeft);
            view.description=Text(info,"MapDescription","",30,100,475,52,17,Hex("41616A"),false,TextAlignmentOptions.TopLeft);
            view.description.overflowMode=TextOverflowModes.Overflow;
            view.details=info.gameObject.AddComponent<CanvasGroup>(); view.details.blocksRaycasts=false;
            view.beginButton=Action(info,"Begin","이 맵으로 출발",535,101,252,51,true);
            view.details.blocksRaycasts=true;
            view.startLabel=view.beginButton.GetComponentInChildren<TMP_Text>(); view.startLabel.fontSize=19;
            ConfigureWorldInput(view);
            view.details.gameObject.SetActive(false); view.beginButton.gameObject.SetActive(false);
            string glyphs=string.Concat(page.GetComponentsInChildren<TMP_Text>(true).Select(t=>t.text))+string.Concat(destinations.Select(d=>d.title+d.description))+"선택한 여행지사막 탐험 준비 중이 맵으로 출발현재 출발할 수 없어요";
            Noddsay.Nodleihi.UI.NodleihiUi.Font.TryAddCharacters(glyphs); Heading.TryAddCharacters(glyphs);
            EditorUtility.SetDirty(Noddsay.Nodleihi.UI.NodleihiUi.Font); EditorUtility.SetDirty(Heading);
        }
        // Targeted migration: add the difficulty badge without rebuilding the rest of the page.
        [MenuItem("noddsay/Map Selection/Add difficulty badge")]
        public static void AddDifficultyBadge()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play before editing the map page.");
            MapSelectionWorkspace.StopPreview();
            var page = PrefabUtility.LoadPrefabContents(PagePath);
            try
            {
                var view = page.GetComponent<MapSelectionPresentation>();
                var info = page.transform.Find("Info") as RectTransform;
                var eyebrow = info ? info.Find("Eyebrow")?.GetComponent<TMP_Text>() : null;
                if (!view || !eyebrow) throw new InvalidOperationException("The map page info panel is incomplete.");
                // The badge's stars replace the decorative star before the eyebrow.
                var oldStar = info.Find("Destination star");
                if (oldStar) Object.DestroyImmediate(oldStar.gameObject);
                var eyebrowRect = eyebrow.rectTransform;
                eyebrowRect.anchoredPosition = new Vector2(28, eyebrowRect.anchoredPosition.y);
                ConfigureDifficultyBadge(info, view, (TMP_FontAsset)eyebrow.font, PackSprite("Icons/star golden.png"));
                PrefabUtility.SaveAsPrefabAsset(page, PagePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
            Debug.Log("[MapSelection228] Destination info shows its difficulty badge without the eyebrow star.");
        }

        // Cream pill with a gold rim, matching the web map cards: "난이도" followed by gold stars.
        private static void ConfigureDifficultyBadge(RectTransform info, MapSelectionPresentation view, TMP_FontAsset font, Sprite star)
        {
            const int maxStars = 3;
            // The star sprite has transparent margins, so its box is larger than its visible star.
            const float height = 28, starSize = 24, starStep = 19, firstStar = 55;
            var old = info.Find("Difficulty badge");
            if (old) Object.DestroyImmediate(old.gameObject);
            var rim = Panel(info, "Difficulty badge", 122, 13, firstStar + maxStars * starStep + 10, height, Hex("E2C46F"), height * .5f);
            rim.bottomColor = rim.color;
            var face = Panel(rim.transform, "Face", 1.5f, 1.5f, 0, 0, Hex("FFF4D2"), height * .5f - 1.5f);
            face.bottomColor = face.color;
            face.rectTransform.anchorMin = Vector2.zero; face.rectTransform.anchorMax = Vector2.one;
            face.rectTransform.offsetMin = new Vector2(1.5f, 1.5f); face.rectTransform.offsetMax = new Vector2(-1.5f, -1.5f);
            var label = Text(rim.transform, "Label", "난이도", 12, 0, 42, height, 13, Hex("6B4F16"), true, TextAlignmentOptions.MidlineLeft);
            label.font = font; label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Overflow;
            view.difficultyBadge = rim.rectTransform;
            view.difficultyStars = new Graphic[maxStars];
            for (int i = 0; i < maxStars; i++)
                view.difficultyStars[i] = Image(rim.transform, "Star " + (i + 1), star, firstStar + i * starStep, (height - starSize) * .5f, starSize, starSize);
        }
        private static void BuildUncharted(Transform parent)
        {
            ConfigureUncharted(Node(parent,"Uncharted",40,542,288,186));
        }

        // Upsert this card in place so repeated migrations retain its object IDs and font references.
        private static void ConfigureUncharted(RectTransform root)
        {
            root.sizeDelta = new Vector2(288,186);
            var group = root.GetComponent<CanvasGroup>();
            if (!group) group = root.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false; group.blocksRaycasts = false;
            var existingTitle = root.Find("Unknown destination")?.GetComponent<TMP_Text>();
            var existingHint = root.Find("Unknown hint")?.GetComponent<TMP_Text>();
            TMP_FontAsset titleFont = existingTitle && existingTitle.font ? existingTitle.font : Heading;
            TMP_FontAsset hintFont = existingHint && existingHint.font ? existingHint.font : Noddsay.Nodleihi.UI.NodleihiUi.Font;
            UnknownPanel(root,"Lift shadow",1,6,288,186,new Color(.04f,.18f,.2f,.17f),22).transform.SetSiblingIndex(0);
            UnknownPanel(root,"Card rim",0,0,288,186,Hex("E4ECEE"),22).transform.SetSiblingIndex(1);
            UnknownPanel(root,"Face",4,4,280,178,Hex("E9EFF0"),18).transform.SetSiblingIndex(2);
            var mist = UnknownPanel(root,"Mist",7,7,274,130,Hex("9CBCC9"),15);
            mist.bottomColor = Hex("D8E6E9"); mist.transform.SetSiblingIndex(3);
            var mask = mist.GetComponent<Mask>();
            if (!mask) mask = mist.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;
            // The lock obscures a layered cloudscape, not a fabricated third destination thumbnail.
            var wisps = new[] { new Rect(-28,65,176,61), new Rect(106,38,192,74),
                new Rect(-36,92,216,69), new Rect(112,93,198,63) };
            for (int i = 0; i < wisps.Length; i++)
            {
                string name = "Fog wisp " + i;
                var legacy = root.Find(name);
                if (legacy) legacy.SetParent(mist.transform,false);
                Rect r = wisps[i];
                UnknownPanel(mist.transform,name,r.x,r.y,r.width,r.height,
                    new Color(.97f,.99f,1,i < 2 ? .38f : .58f),r.height*.5f);
            }
            var badge = UnknownPanel(root,"Region badge",17,17,94,23,new Color(.16f,.30f,.36f,.57f),11);
            badge.transform.SetSiblingIndex(4);
            UnknownText(badge.transform,"Region","04  미발견",0,0,94,23,11,Color.white,titleFont,TextAlignmentOptions.Center);
            UnknownPanel(root,"Lock medallion",115,43,58,58,new Color(.98f,1,1,.76f),29).transform.SetSiblingIndex(5);
            var lockRect = UnknownRect(root,"Lock",131,56,26,31);
            lockRect.pivot = new Vector2(.5f,.5f); lockRect.anchoredPosition += new Vector2(13,-15.5f);
            lockRect.SetSiblingIndex(6);
            var icon = lockRect.GetComponent<Image>();
            if (!icon) icon = lockRect.gameObject.AddComponent<Image>();
            icon.sprite = PackSprite("Icons/lock.png"); icon.preserveAspect = true; icon.raycastTarget = false;
            icon.color = new Color(.70f,.81f,.86f,1);
            var label = UnknownText(root,"Unknown destination","아직 발견되지 않은 곳",16,140,256,25,18,
                Hex("486571"),titleFont,TextAlignmentOptions.MidlineLeft);
            label.transform.SetSiblingIndex(7);
            var shadow = label.GetComponent<Shadow>();
            if (shadow) Object.DestroyImmediate(shadow);
            UnknownText(root,"Unknown hint","안개 너머, 다음 모험을 기다리며",17,165,254,18,11,
                Hex("6D858D"),hintFont,TextAlignmentOptions.MidlineLeft).transform.SetSiblingIndex(8);
        }

        private static RectTransform UnknownRect(Transform parent,string name,float x,float y,float width,float height)
        {
            var rect = parent.Find(name) as RectTransform;
            if (!rect) rect = Node(parent,name,x,y,width,height);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
            rect.anchoredPosition = new Vector2(x,-y); rect.sizeDelta = new Vector2(width,height);
            rect.localScale = Vector3.one;
            return rect;
        }

        private static Noddsay.StartScreen.RoundedPanel UnknownPanel(Transform parent,string name,float x,float y,
            float width,float height,Color color,float radius)
        {
            var rect = UnknownRect(parent,name,x,y,width,height);
            var panel = rect.GetComponent<Noddsay.StartScreen.RoundedPanel>();
            if (!panel) panel = rect.gameObject.AddComponent<Noddsay.StartScreen.RoundedPanel>();
            panel.color = color; panel.bottomColor = color; panel.radius = radius; panel.raycastTarget = false;
            return panel;
        }

        private static TMP_Text UnknownText(Transform parent,string name,string value,float x,float y,float width,
            float height,float size,Color color,TMP_FontAsset font,TextAlignmentOptions alignment)
        {
            var rect = UnknownRect(parent,name,x,y,width,height);
            var label = rect.GetComponent<TextMeshProUGUI>();
            if (!label) label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font; label.text = value; label.fontSize = size; label.color = color;
            label.alignment = alignment; label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }
        private static Button Action(Transform parent,string name,string label,float x,float y,float w,float h,bool primary)
        {
            var root=Node(parent,name,x,y,w,h); var visual=Node(root,"Visual",0,0,w,h);
            // The asset already includes a bevel and a shadow. Only show an additional rim on focus.
            var rim=Panel(visual,"Focus rim",-2,-2,w+4,h+4,new Color(1,1,1,0),(h+4)*.5f);
            var normalSprite=PackSprite("Buttons/empty_buttons/"+(primary?"light red.png":"lightgrey.png"),true);
            var face=Image(visual,"Button face",normalSprite,0,0,w,h); face.preserveAspect=false; face.type=UnityEngine.UI.Image.Type.Sliced;
            // Keep every vertical texel and both round end caps at one uniform scale.
            // Only the straight horizontal middle may stretch to fit the label.
            face.pixelsPerUnitMultiplier=normalSprite.rect.height/h;
            face.raycastTarget=true;
            if(name=="Back") Glyph(visual,"Back arrow",MapSelectionGlyph.Shape.Back,16,(h-18)*.5f,18,18,Color.white);
            Text(visual,"Label",label,name=="Back"?34:12,0,w-(name=="Back"?46:24),h,primary?20:15,Color.white,true);
            var button=root.gameObject.AddComponent<Button>(); button.targetGraphic=face;
            var feedback=root.gameObject.AddComponent<MapButtonFeedback>(); feedback.Configure(button,face,rim,null,visual);
            feedback.normalSprite=normalSprite; feedback.disabledSprite=PackSprite("Buttons/empty_buttons/GREY.png",true);
            feedback.normalFace=Color.white; feedback.hoverFace=Color.white; feedback.pressedFace=new Color(.81f,.9f,.93f);
            feedback.normalBorder=new Color(1,1,1,0); feedback.hoverBorder=primary?Hex("FFE8A6"):Color.white;
            feedback.hoverOffset=new Vector2(0,2); feedback.selectedScale=1; feedback.hoverScale=1.025f;
            feedback.disabledFace=new Color(.9f,.94f,.94f); feedback.disabledBorder=new Color(1,1,1,0);
            MapSelectionButtonPalette.Apply(button,primary);
            return button;
        }
        private static Sprite PackSprite(string relative,bool sliced=false)
        {
            string path="Assets/Hyper_Casual_UI/Sprites/"+relative;
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if(!importer) throw new FileNotFoundException("Import Hyper Casual UI Pack before building: "+path);
            var capBorder=new Vector4(26,24,26,24);
            if(sliced && (importer.spriteBorder!=capBorder || importer.textureCompression!=TextureImporterCompression.Uncompressed))
            {
                importer.spriteBorder=capBorder;
                importer.textureCompression=TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        private static void Glyph(Transform parent,string name,MapSelectionGlyph.Shape shape,float x,float y,float w,float h,Color color)
        { var glyph=Node(parent,name,x,y,w,h).gameObject.AddComponent<MapSelectionGlyph>(); glyph.shape=shape; glyph.color=color; glyph.raycastTarget=false; }
        public static void ConfigureHeadingOutline(TMP_Text heading)
        {
            string path = Art + "/Fonts/MapHeadingOutline.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(heading.font.material) { name = "MapHeadingOutline" };
                AssetDatabase.CreateAsset(material,path);
            }
            material.SetColor("_OutlineColor",Color.black);
            material.SetFloat("_OutlineWidth",0);
            material.SetFloat("_OutlineSoftness",0);
            material.SetFloat("_FaceDilate",0);
            material.DisableKeyword("OUTLINE_ON");
            material.DisableKeyword("UNDERLAY_INNER");
            // A centred outer underlay is composited behind the original glyph coverage.
            // Unlike the centred SDF outline, it never consumes the white letter strokes.
            material.EnableKeyword("UNDERLAY_ON");
            material.SetColor("_UnderlayColor",Hex("102C48"));
            material.SetFloat("_UnderlayOffsetX",0);
            material.SetFloat("_UnderlayOffsetY",0);
            material.SetFloat("_UnderlayDilate",1);
            material.SetFloat("_UnderlaySoftness",0);
            var shadow = heading.GetComponent<Shadow>();
            if (shadow) Object.DestroyImmediate(shadow);
            heading.fontSharedMaterial = material;
            heading.UpdateMeshPadding();
            EditorUtility.SetDirty(material);
        }

        private static void TextShadow(TMP_Text text)
        { var shadow=text.gameObject.AddComponent<Shadow>(); shadow.effectColor=new Color(.03f,.17f,.22f,.42f); shadow.effectDistance=new Vector2(1,-2); }
        private static TMP_FontAsset MenuFont(string source,string name)
        {
            string path=Art+"/Fonts/"+name+".asset"; var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if(!font) { AssetDatabase.CopyAsset("Assets/_Project/Art/UI/Nodleihi/Fonts/"+source+".asset",path); font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path); }
            return font;
        }
    }
}
