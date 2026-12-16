using System;
using System.IO;
using System.Linq;
using System.Text;
using Noddsay.Nodleihi.MapSelection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    [InitializeOnLoad]
    public static class MapSelectionReview
    {
        private const string Key = "Noddsay.MapSelection180.Review";
        private static int step, checks;
        private static double since;
        private static readonly StringBuilder Report = new StringBuilder();
        private static NodleihiFlow flow;
        private static MapSelectionPresentation view;
        private static RenderTexture releasedTarget;
        private static RenderTexture[] releasedBlurTargets;
        private static Material releasedComposite;
        private static Vector3[] restingCardScales;
        private static Vector2[] restingCardPositions;
        private static Rect[] restingCardBounds;
        private static float selectedCardGap = float.NaN;
        private static MapDioramaRig authoredWorld;
        static MapSelectionReview()
        {
            if (SessionState.GetBool(Key, false))
            {
                step = SessionState.GetBool(Key + ".Product", false) ? -3 : 0;
                EditorApplication.update += Poll;
            }
        }
        [MenuItem("noddsay/Map Selection/Review transitions and capture")]
        public static void Run()
        {
            Start(false);
        }
        [MenuItem("noddsay/Map Selection/Testing/Review from Bootstrap")]
        public static void RunBootstrap()
        {
            Start(true);
        }
        private static void Start(bool product)
        {
            step = product ? -3 : 0; checks = 0; since = 0; Report.Clear(); flow = null; view = null;
            releasedTarget = null; releasedBlurTargets = null; releasedComposite = null;
            restingCardScales = null; restingCardPositions = null; restingCardBounds = null;
            selectedCardGap = float.NaN;
            authoredWorld = null;
            MapSelectionWorkspace.StopPreview();
            SessionState.SetBool(Key + ".Product", product);
            Directory.CreateDirectory(MapSelectionBuilder.Output);
            SessionState.SetString(Key + ".StartScene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.OpenScene(product ? "Assets/_Project/Scenes/Bootstrap.unity" : MapSelectionBuilder.ScenePath);
            SessionState.SetBool(Key, true);
            EditorApplication.update -= Poll; EditorApplication.update += Poll;
            EditorApplication.EnterPlaymode();
        }
        private static void Poll()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            try
            {
                if (since == 0) since = EditorApplication.timeSinceStartup;
                if (EditorApplication.timeSinceStartup - since < (step == 5 ? .1 : 1.35)) return;
                if (!flow) flow = Object.FindFirstObjectByType<NodleihiFlow>();
                if (!flow)
                {
                    // Bootstrap loads Frontend asynchronously; a cold import can outlast the
                    // normal interval between review actions without being a product failure.
                    if (step == -3 && EditorApplication.timeSinceStartup - since < 20) return;
                    throw new Exception("Frontend flow did not finish loading for the map review.");
                }
                if (!view) view = flow.pages[(int)NodleihiPage.Map].GetComponent<MapSelectionPresentation>();
                switch (step)
                {
                    case -3:
                        var opening = flow.GetComponent<NodleihiOpeningVideo>();
                        if (opening && opening.IsPlaying)
                        {
                            opening.Skip();
                            if (EditorApplication.timeSinceStartup - since > 30) throw new TimeoutException("Opening video did not release menu input.");
                            return;
                        }
                        Require(flow.Current == NodleihiPage.Title, "Bootstrap opens the normal product title");
                        authoredWorld = view.sceneWorld;
                        Require(authoredWorld && !authoredWorld.gameObject.activeSelf && !authoredWorld.lens.enabled && !view.World,
                            "production title keeps its saved map environment and camera dormant");
                        Noddsay.Core.AppBootstrap.Instance.InputMode = Noddsay.Core.MotionInputMode.Keyboard;
                        flow.Find<Button>(NodleihiPage.Title,"Start").onClick.Invoke(); break;
                    case -2:
                        Require(flow.Current == NodleihiPage.Character, "game start goes directly to character selection without login");
                        Require(!flow.pages[(int)NodleihiPage.Login].activeSelf, "legacy login page stays hidden"); break;
                    case -1:
                        foreach (int choice in new[] { 1, 0, 3, 5 })
                        {
                            flow.Find<Button>(NodleihiPage.Character,"Card" + choice).onClick.Invoke();
                        }
                        flow.Find<Button>(NodleihiPage.Character,"Map").onClick.Invoke();
                        flow.TickCharacterMapTransition(2); break;
                    case 0:
                        Require(flow.IsOffline && flow.Session.Count == 4, "four offline characters are ready");
                        Require(flow.Current == NodleihiPage.Map && view.World, "shared map page and its diorama are active");
                        if (authoredWorld)
                            Require(view.World == authoredWorld && view.World.gameObject.scene == flow.gameObject.scene &&
                                view.World.gameObject.hideFlags == HideFlags.None,
                                "product map uses the exact environment authored in Frontend without a runtime clone");
                        Require(view.Selected == null && !view.beginButton.gameObject.activeSelf, "entry shows the overview without a premature start button");
                        Require(view.World.GetComponentsInChildren<AudioListener>(true).Length == 0, "preview adds no AudioListener");
                        Require(view.World.GetComponentsInChildren<Collider>(true).Length == 0, "diorama adds no gameplay collision");
                        Require(view.World.GetComponentsInChildren<Renderer>(true).All(r => r.sharedMaterials.All(m => m && m.shader && m.shader.isSupported)), "all diorama materials have supported shaders");
                        ReviewComposition();
                        ReviewDestinationScroll();
                        ReviewOverviewMotion();
                        MapSelectionInteractionReview.Run(view,Require);
                        Capture("01-overview", view);
                        ReviewBlur();
                        ReviewActionHover();
                        ReviewButtonFeedback();
                        view.cards[1].onClick.Invoke(); break;
                    case 1:
                        Require(view.SelectedIndex == 1 && view.title.text == "헬리오스의 모래시계", "desert title is bound to the selected destination");
                        // The desert has been a playable stage since Stage02_Desert was registered; it must start itself, never the river.
                        Require(view.Selected.stage && flow.SelectedStage == view.Selected.stage && flow.SelectedStage.sceneName == "Stage02_Desert",
                            "desert selection binds the desert stage, never the river by mistake");
                        ReviewCardSpacing("desert selection");
                        Require(!view.IsMoving, "camera reaches desert closeup"); Capture("03-desert", view);
                        var sky = view.World.lens.GetComponent<Skybox>();
                        var daylight = sky.material;
                        int christmasIndex = ChristmasCardIndex();
                        Require(christmasIndex >= 0, "the Christmas stage has a destination card");
                        view.cards[christmasIndex].onClick.Invoke();
                        view.Tick(.3f);
                        Require(sky.material != daylight && sky.material != view.destinations[christmasIndex].selectionSky
                            && sky.material.HasProperty("_Blend") && sky.material.GetFloat("_Blend") > 0 && sky.material.GetFloat("_Blend") < 1,
                            "the destination sky fades in over the daylight sky instead of switching at once");
                        view.Tick(2);
                        var christmas = view.destinations[christmasIndex];
                        var caption = view.cards[christmasIndex].transform.Find("Visual/Caption").GetComponent<TMPro.TMP_Text>();
                        Require(view.Selected == christmas && flow.SelectedStage == christmas.stage && view.beginButton.interactable,
                            "the Christmas card can depart for its own stage");
                        Require(caption.text == christmas.title && view.title.text == christmas.title && view.description.text == christmas.description,
                            "the Christmas card and details show the destination's authored text");
                        Require(christmas.difficulty == 1 && view.difficultyStars.Count(star => star.gameObject.activeInHierarchy) == 1,
                            "Christmas selection shows one difficulty star");
                        foreach (var card in view.cards) Settle(card.GetComponent<MapButtonFeedback>());
                        Require(christmas.selectionSky && sky.material == christmas.selectionSky, "Christmas uses its night sky");
                        Capture("christmas", view);
                        view.cards[0].onClick.Invoke(); view.Tick(.2f);
                        Require(view.World.TargetSky == daylight && sky.material != christmas.selectionSky, "switching islands starts fading back to the daylight sky");
                        var before = view.World.lens.transform.position;
                        view.cards[1].onClick.Invoke();
                        Require(Vector3.Distance(before, view.World.lens.transform.position) < .001f, "rapid selection retargets from current pose without snapping");
                        view.Tick(.1f); view.cards[0].onClick.Invoke(); break;
                    case 2:
                        view.Tick(2);
                        var restoredSky = view.World.lens.GetComponent<Skybox>().material;
                        Require(view.World.IsLightingSettled && restoredSky == view.World.TargetSky && AssetDatabase.Contains(restoredSky),
                            "the daylight sky is fully restored once the fade ends");
                        Require(view.SelectedIndex == 0 && flow.SelectedStage == view.Selected.stage, "river preview maps to its explicit stage definition");
                        Require(view.beginButton.interactable && !view.IsMoving, "river enables departure after camera settles");
                        Require(view.description.text == "포세이돈이 삼지창은 숨겨 놓고 노 두 개만 내어준 물길. 어떻게든 집으로 가자!", "requested description is preserved");
                        Require(!view.description.isTextOverflowing && !view.title.isTextOverflowing, "title and description fit their allocated area");
                        ReviewSelectedFeedback();
                        ReviewCardSpacing("river selection");
                        ReviewActionPackSprites();
                        Capture("02-river", view);
                        ReviewSelectionToggle();
                        view.SetPreparing(true); view.Tick(2);
                        Require(!view.beginButton.interactable && view.cards.All(c => !c.interactable), "pending preparation cannot be restarted or retargeted by UI");
                        ReviewDisabledFeedback();
                        ReviewPreparationSprites(true);
                        view.SetPreparing(false);
                        ReviewPreparationSprites(false);
                        view.overviewButton.onClick.Invoke(); break;
                    case 3:
                        Require(view.Selected == null && !view.details.gameObject.activeSelf && !view.IsMoving, "whole-world button clears details and returns camera");
                        Require(view.cards.All(c => !c.GetComponent<MapButtonFeedback>().IsSelected), "overview clears every destination selection mark");
                        releasedTarget = view.Target;
                        releasedBlurTargets = BlurTargets();
                        releasedComposite = view.viewport.material;
                        flow.Find<Button>(NodleihiPage.Map,"Back").onClick.Invoke(); break;
                    case 4:
                        Require(flow.Current == NodleihiPage.Character && view.World == null && view.Target == null && !releasedTarget, "leaving releases active world binding, camera and render texture");
                        if (authoredWorld)
                            Require(view.sceneWorld == authoredWorld && authoredWorld.gameObject.activeSelf &&
                                authoredWorld.lens.enabled && authoredWorld.lens.targetTexture ==
                                    flow.pages[(int)NodleihiPage.Character].GetComponentInChildren<Noddsay.Nodleihi.UI.CharacterSelectionWorld>().Target,
                                "character page reuses the authored environment with its own live target");
                        Require(!Backdrop().BlurredTexture && releasedBlurTargets.All(t => !t) && !releasedComposite,
                            "leaving destroys both blur targets and its composite material");
                        flow.Navigate(NodleihiPage.Map);
                        Require(view.World && view.Target && view.Selected == null, "reentry recreates one clean overview");
                        if (authoredWorld)
                        {
                            Require(view.World == authoredWorld, "reentry reuses the same saved environment");
                            flow.Navigate(NodleihiPage.Character);
                            flow.Navigate(NodleihiPage.Map);
                            Require(view.World == authoredWorld && authoredWorld.gameObject.activeInHierarchy &&
                                authoredWorld.lens.enabled && authoredWorld.lens.targetTexture == view.Target,
                                "same-frame exit and reentry keep the authored world and render target connected");
                        }
                        ReviewBlur();
                        view.cards[0].onClick.Invoke(); view.Tick(2);
                        view.beginButton.onClick.Invoke(); break;
                    case 5:
                        if (flow.Current != NodleihiPage.Tutorial)
                        {
                            if (EditorApplication.timeSinceStartup - since > 100) throw new Exception("River preparation timed out");
                            return;
                        }
                        Require(!flow.StageReady && !flow.river.IsLoaded && !flow.river.IsLoading, "departure reaches the tutorial before loading camera preparation");
                        Require(Object.FindObjectsByType<Noddsay.Motion.CameraMotionSource>().All(camera => !camera.isActiveAndEnabled), "tutorial keeps camera recognition disconnected");
                        Require(view.World == null && view.Target == null, "gameplay preparation leaves no menu render target alive");
                        if (authoredWorld)
                        {
                            var tutorialWorld = flow.pages[(int)NodleihiPage.Tutorial].GetComponentInChildren<Noddsay.Nodleihi.UI.CharacterSelectionWorld>();
                            Require(tutorialWorld && tutorialWorld.World == authoredWorld && authoredWorld.lens.targetTexture == tutorialWorld.Target,
                                "the tutorial owns its live background after map selection releases it");
                        }
                        Require(!Backdrop().BlurredTexture && BlurTargets().Length == 0, "gameplay preparation leaves no navigation blur targets alive");
                        Require(Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsInactive.Exclude).Length == 1, "one EventSystem after gameplay scene loads");
                        flow.Navigate(NodleihiPage.Map); break;
                    case 6:
                        Require(view.World && view.Selected == null, "return from tutorial restores the overview");
                        Require(view.cards.All(c => c.interactable), "return from preparation unlocks destination controls");
                        Require(Resources.FindObjectsOfTypeAll<MapDioramaRig>().Count(r => r.gameObject.scene.IsValid() && r.gameObject.activeInHierarchy) == 1, "repeated visits retain exactly one preview world");
                        ReviewBlur();
                        view.cards[ChristmasCardIndex()].onClick.Invoke(); view.Tick(2);
                        view.beginButton.onClick.Invoke();
                        Require(flow.Current == NodleihiPage.Tutorial, "Christmas departure opens the tutorial");
                        flow.SkipTutorial();
                        break;
                    case 7:
                        if (!flow.StageReady)
                        {
                            if (EditorApplication.timeSinceStartup - since > 60) throw new TimeoutException("Christmas scene did not load.");
                            return;
                        }
                        Require(flow.Stage.gameObject.scene.name == flow.SelectedStage.sceneName && flow.KeyboardInput,
                            "the selected Christmas scene loads with the review's keyboard input");
                        if (authoredWorld)
                            Require(!authoredWorld.gameObject.activeInHierarchy && !authoredWorld.lens.enabled,
                                "camera preparation releases the menu world and its camera");
                        flow.Find<Button>(NodleihiPage.Camera, "CheckPractice").onClick.Invoke();
                        break;
                    case 8:
                        if (!flow.RaceRunning)
                        {
                            if (EditorApplication.timeSinceStartup - since > 60) throw new TimeoutException("Christmas race did not start.");
                            return;
                        }
                        Require(flow.Current == NodleihiPage.Race, "the Christmas race starts after four ready inputs");
                        Finish(null); return;
                }
                step++; since = EditorApplication.timeSinceStartup;
            }
            catch (Exception e) { Finish(e); }
        }
        private static int ChristmasCardIndex() => Array.FindIndex(view.destinations, d => d.stage && d.stage.sceneName == "Stage03_Christmas");

        private static void ReviewComposition()
        {
            var skybox = view.World.lens.GetComponent<Skybox>();
            Require(view.World.lens.clearFlags == CameraClearFlags.Skybox && skybox && skybox.enabled &&
                skybox.material && skybox.material.shader && skybox.material.shader.isSupported,
                "preview camera owns a supported local skybox material");
            Require(skybox.material.HasProperty("_Tex") && skybox.material.GetTexture("_Tex") &&
                AssetDatabase.GetAssetPath(skybox.material.GetTexture("_Tex")).StartsWith("Assets/AllSkyFree/"),
                "local sky renders the original AllSkyFree cubemap");
            var landmarks = view.World.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == MapSelectionDesertLandmarks.RootName);
            Require(landmarks && landmarks.childCount == 3 && landmarks.GetComponentsInChildren<MeshFilter>()
                .All(filter => AssetDatabase.GetAssetPath(filter.sharedMesh).StartsWith(MapSelectionDesertLandmarks.Source)) &&
                landmarks.GetComponentsInChildren<Renderer>().SelectMany(renderer => renderer.sharedMaterials)
                .All(material => AssetDatabase.GetAssetPath(material).StartsWith(MapSelectionDesertLandmarks.Source)),
                "desert uses the original 182 pyramid and sphinx geometry with their authored materials");
            var sea = view.World.transform.Find("Horizon ocean").GetComponent<Renderer>().sharedMaterial;
            Require(sea.shader.name == "Noddsay/MapSelection/Coastal Sea" && sea.GetTexture("_CoastMap") &&
                sea.GetTexture("_SkyCube") == skybox.material.GetTexture("_Tex"),
                "ocean follows the baked coastline and reflects the same local sky");
            var nodes = view.GetComponentsInChildren<Transform>(true);
            Require(nodes.All(t => t.name != "Game logo" && t.name != "Navigation rail"),
                "map composition contains neither a redundant game logo nor a navigation rail");
            Require(view.destinations.Length == 3 && view.cards.Length == 3 && view.World.closeups.Length == 3,
                "the river, desert and Christmas run are the selectable destinations, each with its own close-up");
            Require(view.destinations.All(d => d && d.conceptImage &&
                AssetDatabase.GetAssetPath(d.conceptImage).Replace('\\', '/').Contains("/Concepts/")) &&
                view.destinations.Select(d => d.conceptImage).Distinct().Count() == view.destinations.Length,
                "destinations use separate authored concept images from the Concepts directory");
            for (int i = 0; i < view.cards.Length; i++)
                Require(view.cards[i].GetComponentsInChildren<Image>(true).Any(image => image.sprite == view.destinations[i].conceptImage),
                    "destination card " + i + " displays its own concept image");
            var future = nodes.Where(t => t.name == "Uncharted").ToArray();
            Require(future.Length == 1, "one future destination is visibly represented");
            var group = future[0].GetComponent<CanvasGroup>();
            Require(group && !group.interactable && !group.blocksRaycasts &&
                future[0].GetComponentsInChildren<Button>(true).Length == 0,
                "Uncharted is a noninteractive future row with no selectable button");
        }
        private static void ReviewDestinationScroll()
        {
            var behavior = view.GetComponentInChildren<MapDestinationScroll>();
            Require(behavior && behavior.scroll && !behavior.scroll.horizontal &&
                behavior.scroll.viewport.GetComponent<RectMask2D>() &&
                view.cards.All(card => card.transform.IsChildOf(behavior.scroll.content)),
                "destination cards share one vertically clipped scroll list");
            var scroll = behavior.scroll;
            var edge = scroll.GetComponent<MapScrollEdgeBlur>();
            Require(edge && edge.blurShader && edge.blurShader.isSupported,
                "destination scroll has its supported edge blur shader");
            Canvas.ForceUpdateCanvases();
            behavior.Refresh(); edge.Refresh();
            var unknown = scroll.content.Find("Uncharted") as RectTransform;
            var card = (RectTransform)view.cards[0].transform;
            Require(unknown && Mathf.Abs(unknown.rect.width-card.rect.width) < .01f &&
                Mathf.Abs(unknown.rect.height-card.rect.height) < .01f,
                "the locked destination occupies the same full card dimensions as playable maps");
            Require(behavior.HasOverflow && scroll.vertical && scroll.viewport.GetComponent<RectMask2D>().softness.y > 0,
                "three full-size destination cards enable scrolling and soft edges at the standard layout");
            var offset = scroll.viewport.offsetMin;
            var text = view.cards[0].GetComponentInChildren<TMPro.TMP_Text>();
            var fontMaterial = text.fontSharedMaterial;
            int selected = view.SelectedIndex;
            try
            {
                scroll.verticalNormalizedPosition = 1;
                var futureBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport,unknown);
                Require(futureBounds.min.y < scroll.viewport.rect.yMin,
                    "the locked card continues below the initial viewport to reveal the scroll direction");
                scroll.OnScroll(new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0,-10) });
                scroll.StopMovement();
                futureBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport,unknown);
                Require(scroll.content.anchoredPosition.y > 0 &&
                    futureBounds.min.y >= scroll.viewport.rect.yMin + 20 && futureBounds.max.y <= scroll.viewport.rect.yMax - 20,
                    "scrolling to the bottom fully reveals the locked card within the standard viewport");
                var firstBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport,card);
                Require(firstBounds.max.y > scroll.viewport.rect.yMax && view.SelectedIndex == selected,
                    "the first card leaves through the upper soft edge without changing selection");
                scroll.content.anchoredPosition = new Vector2(0,65);
                edge.Refresh(); Canvas.ForceUpdateCanvases();
                Capture("08-scroll-edges",view);
                scroll.viewport.offsetMin += new Vector2(0,160);
                Canvas.ForceUpdateCanvases();
                behavior.Refresh(); edge.Refresh();
                scroll.verticalNormalizedPosition = 1;
                Require(behavior.HasOverflow && scroll.vertical && scroll.viewport.GetComponent<RectMask2D>().softness.y > 0,
                    "a shorter viewport enables scrolling and soft clipped edges");
                scroll.OnScroll(new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0,-1) });
                Require(scroll.content.anchoredPosition.y > 0 && view.SelectedIndex == selected,
                    "wheel movement scrolls destinations without selecting a map");
                float beforeDrag = scroll.content.anchoredPosition.y;
                Vector2 center = RectTransformUtility.WorldToScreenPoint(null,
                    scroll.viewport.TransformPoint(scroll.viewport.rect.center));
                var drag = new PointerEventData(EventSystem.current)
                    { button = PointerEventData.InputButton.Left, position = center, pressPosition = center };
                scroll.OnInitializePotentialDrag(drag);
                scroll.OnBeginDrag(drag);
                drag.position += Vector2.up * 45;
                scroll.OnDrag(drag);
                scroll.OnEndDrag(drag);
                scroll.StopMovement();
                Require(scroll.content.anchoredPosition.y > beforeDrag && view.SelectedIndex == selected,
                    "dragging moves the list without changing the selected destination");
                scroll.content.anchoredPosition = Vector2.zero;
                behavior.EnsureVisible(view.cards[1].transform as RectTransform);
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport,view.cards[1].transform);
                Require(bounds.min.y >= scroll.viewport.rect.yMin + 20 && bounds.max.y <= scroll.viewport.rect.yMax - 20,
                    "keyboard focus can reveal the full destination card above the soft edges");
                Require(text.fontSharedMaterial == fontMaterial,
                    "edge blur preserves the original SDF text material");
            }
            finally
            {
                scroll.viewport.offsetMin = offset;
                scroll.StopMovement();
                scroll.content.anchoredPosition = Vector2.zero;
                Canvas.ForceUpdateCanvases();
                behavior.Refresh(); edge.Refresh();
            }
        }
        private static void ReviewOverviewMotion()
        {
            view.ShowOverview(); view.Tick(2);
            var anchor = view.World.overview;
            Vector3 position = anchor.position;
            Quaternion rotation = anchor.rotation;
            view.TickOverviewMotion(Vector2.one, .016f);
            float firstStep = Vector3.Distance(view.World.lens.transform.position, position);
            Require(firstStep > .001f && firstStep < .2f, "overview mouse motion starts with a small eased step");
            for (int i = 0; i < 100; i++) view.TickOverviewMotion(Vector2.one, .033f);
            Vector3 offset = view.World.lens.transform.position - position;
            Require(offset.magnitude > .5f && offset.magnitude < 1.5f &&
                Quaternion.Angle(view.World.lens.transform.rotation, rotation) < 1.8f,
                "overview mouse motion remains within a subtle orbit");
            for (int i = 0; i < 100; i++) view.TickOverviewMotion(-Vector2.one, .033f);
            Require(Vector3.Dot(view.World.lens.transform.position - position, offset) < 0 &&
                anchor.position == position && anchor.rotation == rotation,
                "opposite pointer directions orbit the saved pose without modifying it");
            for (int i = 0; i < 140; i++) view.TickOverviewMotion(Vector2.zero, .033f);
            Require(Vector3.Distance(view.World.lens.transform.position, position) < .001f,
                "neutral pointer input smoothly returns to the authored overview");
            view.TickOverviewMotion(Vector2.right, .2f);
            Vector3 beforeClick = view.World.lens.transform.position;
            view.Select(0);
            Require(Vector3.Distance(view.World.lens.transform.position, beforeClick) < .001f,
                "selecting during mouse motion starts from the displayed camera without a jump");
            view.Tick(2);
            Vector3 closeup = view.World.lens.transform.position;
            view.TickOverviewMotion(Vector2.one, 1);
            Require(view.World.lens.transform.position == closeup, "mouse motion never changes the selected map closeup");
            view.ShowOverview(); view.Tick(2);
        }
        private static MapBackdropBlur Backdrop()
        {
            var blur = view.GetComponentInChildren<MapBackdropBlur>(true);
            if (!blur) throw new Exception("Map backdrop blur is missing");
            return blur;
        }
        private static RenderTexture[] BlurTargets() => Resources.FindObjectsOfTypeAll<RenderTexture>()
            .Where(t => t && (t.name == "Map navigation · blur A" || t.name == "Map navigation · blur B")).ToArray();
        private static void ReviewBlur()
        {
            var blur = Backdrop();
            blur.Refresh();
            Require(blur.isActiveAndEnabled && blur.viewport == view.viewport && blur.BlurredTexture && blur.BlurredTexture.IsCreated(),
                "active map page allocates its live background blur");
            int factor = Mathf.Clamp(blur.downsample, 1, 4);
            Require(blur.BlurredTexture.width == Mathf.Max(32, view.Target.width / factor) &&
                blur.BlurredTexture.height == Mathf.Max(32, view.Target.height / factor) && BlurTargets().Length == 2,
                "blur retains exactly two correctly sized intermediate targets");
            Require(view.viewport.texture == view.Target && view.viewport.material.shader == blur.compositeShader &&
                view.viewport.material.GetTexture("_BlurredTex") == blur.BlurredTexture,
                "background composite combines the live camera source with the blur texture");
            Require(blur.fullBlurUntil < blur.blurEndsAt && blur.blurEndsAt < 1 &&
                Mathf.Approximately(view.viewport.material.GetFloat("_FullBlurUntil"), blur.fullBlurUntil) &&
                Mathf.Approximately(view.viewport.material.GetFloat("_BlurEndsAt"), blur.blurEndsAt),
                "blur fades away before the clear right-hand environment");
        }
        private static RectTransform Visual(MapButtonFeedback feedback) =>
            feedback.content ? feedback.content : (RectTransform)feedback.transform;
        private static void Settle(MapButtonFeedback feedback)
        {
            for (int i = 0; i < 10; i++) feedback.Tick(.1f);
        }
        private static bool Close(Color actual, Color expected) => ((Vector4)(actual - expected)).sqrMagnitude < .0001f;
        private static bool AtPose(MapButtonFeedback feedback, int card, float scale, Vector2 offset) =>
            Vector3.Distance(Visual(feedback).localScale, restingCardScales[card] * scale) < .003f &&
            Vector2.Distance(Visual(feedback).anchoredPosition, restingCardPositions[card] + offset) < .03f;
        private static void ReviewButtonFeedback()
        {
            var system = EventSystem.current;
            Require(system, "map feedback has an active EventSystem");
            var previousFocus = system.currentSelectedGameObject;
            system.SetSelectedGameObject(null);
            var pointer = new PointerEventData(system) { button = PointerEventData.InputButton.Left };
            var focus = new BaseEventData(system);
            restingCardScales = new Vector3[view.cards.Length];
            restingCardPositions = new Vector2[view.cards.Length];
            restingCardBounds = new Rect[view.cards.Length];
            for (int i = 0; i < view.cards.Length; i++)
            {
                var feedback = view.cards[i].GetComponent<MapButtonFeedback>();
                Require(feedback && feedback.button == view.cards[i] && feedback.face && feedback.border && feedback.shadow && feedback.selectedMark,
                    "destination card " + i + " has complete visual feedback bindings");
                var checkGlyphs = feedback.selectedMark.GetComponentsInChildren<MapSelectionGlyph>(true)
                    .Where(glyph => glyph.shape == MapSelectionGlyph.Shape.Check).ToArray();
                Require(checkGlyphs.Length == 1 && checkGlyphs[0].GetComponent<CanvasRenderer>(),
                    "destination card " + i + " has a check glyph with the CanvasRenderer required to draw it");
                feedback.OnPointerExit(pointer); feedback.OnDeselect(focus); feedback.SetSelected(false); Settle(feedback);
                restingCardScales[i] = Visual(feedback).localScale;
                restingCardPositions[i] = Visual(feedback).anchoredPosition;
                restingCardBounds[i] = CardBounds(feedback);
                Require(Close(feedback.face.color, feedback.normalFace) && Close(feedback.border.color, feedback.normalBorder) && !feedback.selectedMark.activeSelf,
                    "destination card " + i + " begins with neutral styling and no selection mark");
            }
            var first = view.cards[0].GetComponent<MapButtonFeedback>();
            try
            {
                first.OnPointerEnter(pointer); Settle(first);
                Require(first.IsHovered && !first.IsSelected && AtPose(first, 0, first.hoverScale, first.hoverOffset) &&
                    Close(first.face.color, first.hoverFace) && Close(first.border.color, first.hoverBorder),
                    "pointer hover enlarges and shifts the card right with its hover face and border");
                float hoverShadow = first.shadow.color.a;
                Capture("04-hover", view);
                first.OnPointerDown(pointer); Settle(first);
                Require(AtPose(first, 0, first.pressedScale, first.pressedOffset) && Close(first.face.color, first.pressedFace) &&
                    first.shadow.color.a < hoverShadow * .75f,
                    "pointer press compresses the card and its shadow with the pressed tint");
                Capture("05-pressed", view);
                first.OnPointerUp(pointer); first.OnPointerClick(pointer); first.Tick(.02f);
                if (first.shine) Require(first.shine.color.a > .1f, "click produces a brief visible highlight");
                first.OnPointerExit(pointer); Settle(first);
                Require(!first.IsHovered && AtPose(first, 0, 1, Vector2.zero) && Close(first.face.color, first.normalFace),
                    "pointer release and exit restore the neutral card pose");
                system.SetSelectedGameObject(view.cards[0].gameObject); Settle(first);
                Require(first.IsHovered && AtPose(first, 0, first.hoverScale, first.hoverOffset) &&
                    Close(first.border.color, first.hoverBorder) && view.Selected == null,
                    "keyboard focus has hover-equivalent feedback without committing a destination");
                system.SetSelectedGameObject(null); Settle(first);
                Require(!first.IsHovered && AtPose(first, 0, 1, Vector2.zero), "keyboard focus exit restores the card");
            }
            finally
            {
                system.SetSelectedGameObject(null);
                foreach (var card in view.cards)
                {
                    var feedback = card.GetComponent<MapButtonFeedback>();
                    feedback.OnPointerUp(pointer); feedback.OnPointerExit(pointer); feedback.OnDeselect(focus); Settle(feedback);
                }
                if (previousFocus && previousFocus.activeInHierarchy) system.SetSelectedGameObject(previousFocus);
            }
        }
        private static void ReviewSelectedFeedback()
        {
            var selected = view.cards[0].GetComponent<MapButtonFeedback>();
            var other = view.cards[1].GetComponent<MapButtonFeedback>();
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            Settle(selected); Settle(other);
            Require(selected.IsSelected && selected.selectedMark.activeSelf && !other.IsSelected && !other.selectedMark.activeSelf &&
                AtPose(selected, 0, selected.selectedScale, selected.selectedOffset) && Close(selected.border.color, selected.selectedBorder),
                "committed map retains its enlarged rightward pose, outline and checkmark");
            other.OnPointerEnter(pointer); Settle(other); Settle(selected);
            Require(other.IsHovered && !other.IsSelected && selected.IsSelected && selected.selectedMark.activeSelf &&
                AtPose(selected, 0, selected.selectedScale, selected.selectedOffset) && Close(selected.border.color, selected.selectedBorder) && view.SelectedIndex == 0,
                "hovering another map preserves the committed destination and its selection treatment");
            other.OnPointerExit(pointer); Settle(other);
        }
        private static Rect CardBounds(MapButtonFeedback feedback)
        {
            var corners = new Vector3[4];
            Visual(feedback).GetWorldCorners(corners);
            Vector3 lowerLeft = view.transform.InverseTransformPoint(corners[0]);
            Vector3 upperRight = view.transform.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(lowerLeft.x, lowerLeft.y, upperRight.x, upperRight.y);
        }
        private static void ReviewCardSpacing(string state)
        {
            var bounds = new Rect[view.cards.Length];
            for (int i = 0; i < view.cards.Length; i++)
            {
                var feedback = view.cards[i].GetComponent<MapButtonFeedback>();
                feedback.OnPointerExit(new PointerEventData(EventSystem.current));
                feedback.OnDeselect(new BaseEventData(EventSystem.current));
                Settle(feedback);
                bounds[i] = CardBounds(feedback);
                float scale = feedback.IsSelected ? feedback.selectedScale : 1;
                Vector2 offset = feedback.IsSelected ? feedback.selectedOffset : Vector2.zero;
                Require(Vector2.Distance(bounds[i].size,restingCardBounds[i].size * scale) < .03f &&
                    Vector2.Distance(bounds[i].center,restingCardBounds[i].center + offset) < .03f &&
                    (!feedback.IsSelected || scale > 1 && offset.x > 0 && Mathf.Abs(offset.y) < .001f),
                    state + " keeps card " + i + " vertically centred while the selected card grows and moves right");
            }
            float gap = bounds[0].yMin - bounds[1].yMax;
            float originalGap = restingCardBounds[0].yMin - restingCardBounds[1].yMax;
            float expected = originalGap - bounds.Select((rect,index) =>
                (rect.height - restingCardBounds[index].height) * .5f).Sum();
            Require(gap > 0 && Mathf.Abs(gap-expected) < .03f &&
                (float.IsNaN(selectedCardGap) || Mathf.Abs(gap-selectedCardGap) < .03f),
                state + " preserves the same visible inter-card gap whichever map is selected");
            selectedCardGap = gap;
        }
        private static void RequireOverviewSelection(string reason)
        {
            Require(view.Selected == null && flow.SelectedStage == null && !view.details.gameObject.activeSelf &&
                !view.beginButton.gameObject.activeSelf && !view.beginButton.interactable,
                reason + " clears the destination, playable stage, details and departure action");
            Require(view.cards.All(card =>
            {
                var feedback = card.GetComponent<MapButtonFeedback>();
                return !feedback.IsSelected && !feedback.selectedMark.activeSelf;
            }), reason + " removes both destination checkmarks");
        }
        private static void RequireOverviewPose(string reason)
        {
            Require(!view.IsMoving && Vector3.Distance(view.World.lens.transform.position, view.World.overview.position) < .001f &&
                Quaternion.Angle(view.World.lens.transform.rotation, view.World.overview.rotation) < .01f,
                reason + " completes the return to the overview camera pose");
        }
        private static void ReviewSelectionToggle()
        {
            view.cards[0].onClick.Invoke();
            RequireOverviewSelection("Clicking the settled selected river again");
            view.Tick(2);
            RequireOverviewPose("Deselection");

            Vector3 linearMidpoint = (view.World.lens.transform.position + view.World.closeups[0].position) * .5f;
            view.cards[0].onClick.Invoke(); view.Tick(view.travelSeconds * .5f);
            Require(view.IsMoving && Vector3.Distance(view.World.lens.transform.position, view.World.overview.position) > .001f,
                "same-card retarget review begins during an actual move toward the river");
            Require(Vector3.ProjectOnPlane(view.World.lens.transform.position - linearMidpoint, view.World.transform.up).sqrMagnitude > .0001f,
                "camera midpoint bows around the world instead of following a straight zoom");
            Vector3 position = view.World.lens.transform.position;
            Quaternion rotation = view.World.lens.transform.rotation;
            view.cards[0].onClick.Invoke();
            RequireOverviewSelection("Clicking the selected river during camera movement");
            Require(view.IsMoving && Vector3.Distance(position, view.World.lens.transform.position) < .001f &&
                Quaternion.Angle(rotation, view.World.lens.transform.rotation) < .01f,
                "same-card deselection retargets from the current camera pose without a jump");
            view.Tick(2);
            RequireOverviewPose("Moving-camera deselection");

            // Continue the existing preparation and gameplay checks with the playable river selected.
            view.cards[0].onClick.Invoke(); view.Tick(2);
            Require(view.SelectedIndex == 0 && flow.SelectedStage == view.Selected.stage && view.beginButton.interactable,
                "the deselected river can be selected again and departed normally");
        }
        private static void ReviewActionHover()
        {
            var system = EventSystem.current;
            Require(system, "action hover capture has an active EventSystem");
            var previousFocus = system.currentSelectedGameObject;
            var pointer = new PointerEventData(system) { button = PointerEventData.InputButton.Left };
            var focus = new BaseEventData(system);
            var actions = new[] { flow.Find<Button>(NodleihiPage.Map, "Back"), view.overviewButton };
            system.SetSelectedGameObject(null);
            try
            {
                foreach (var action in actions)
                {
                    var feedback = action.GetComponent<MapButtonFeedback>();
                    feedback.OnPointerUp(pointer); feedback.OnPointerExit(pointer); feedback.OnDeselect(focus); Settle(feedback);
                    Capture("Button-" + action.name + "-normal", view, Visual(feedback));
                    feedback.OnPointerEnter(pointer); Settle(feedback);
                    Require(feedback.IsHovered && !feedback.IsSelected && Close(feedback.border.color, feedback.hoverBorder),
                        action.name + " shows its focused outline on pointer hover without selecting a destination");
                    Capture("Button-" + action.name + "-hover", view, Visual(feedback));
                    feedback.OnPointerExit(pointer); Settle(feedback);
                }
            }
            finally
            {
                foreach (var action in actions)
                {
                    var feedback = action.GetComponent<MapButtonFeedback>();
                    feedback.OnPointerUp(pointer); feedback.OnPointerExit(pointer); feedback.OnDeselect(focus); Settle(feedback);
                }
                if (previousFocus && previousFocus.activeInHierarchy) system.SetSelectedGameObject(previousFocus);
            }
        }
        private static void ReviewDisabledFeedback()
        {
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            var focus = new BaseEventData(EventSystem.current);
            for (int i = 0; i < view.cards.Length; i++)
            {
                var feedback = view.cards[i].GetComponent<MapButtonFeedback>();
                feedback.OnPointerExit(pointer); feedback.OnDeselect(focus);
                feedback.OnPointerEnter(pointer); feedback.OnPointerDown(pointer); feedback.OnSelect(focus); Settle(feedback);
                Require(!feedback.IsHovered && AtPose(feedback, i, 1, Vector2.zero) &&
                    Close(feedback.face.color, feedback.disabledFace) && Close(feedback.border.color, feedback.disabledBorder),
                    "disabled card " + i + " ignores pointer and focus input and uses its resting disabled treatment");
                Require(feedback.IsSelected == (i == 0) && feedback.selectedMark.activeSelf == (i == 0),
                    "disabled card " + i + " preserves the committed selection identity");
                feedback.OnPointerUp(pointer); feedback.OnPointerExit(pointer); feedback.OnDeselect(focus);
            }
        }
        private static void ReviewActionPackSprites()
        {
            const string pack = "Assets/Hyper_Casual_UI/Sprites/Buttons/empty_buttons/";
            var actions = new[] { view.beginButton, view.overviewButton, flow.Find<Button>(NodleihiPage.Map, "Back") };
            foreach (var action in actions)
            {
                var feedback = action.GetComponent<MapButtonFeedback>();
                Require(feedback && feedback.button == action && feedback.face,
                    action.name + " binds its action feedback to the visible button face");
                Require(feedback.face is Image image && image.type == Image.Type.Sliced &&
                    feedback.normalSprite && feedback.disabledSprite && feedback.normalSprite.border.x > 0 &&
                    feedback.normalSprite.border.y > 0 &&
                    AssetDatabase.GetAssetPath(feedback.normalSprite).Replace('\\', '/') == pack + "yellow.png" &&
                    AssetDatabase.GetAssetPath(feedback.disabledSprite).Replace('\\', '/') == pack + "GREY.png",
                    action.name + " uses its sliced pack sprite and neutral disabled variant");
                Settle(feedback);
                Require(action.IsInteractable() &&
                    (!(feedback.face is Image face) || face.sprite == feedback.normalSprite) &&
                    (action == view.beginButton ? !feedback.normalMaterial : feedback.normalMaterial &&
                        feedback.face.material == feedback.normalMaterial &&
                        feedback.normalMaterial.shader.name == "Nodleihi/UI/Pack Button Palette") &&
                    feedback.foregrounds != null && feedback.foregrounds.Length > 0 &&
                    Close(feedback.normalForeground,Noddsay.Nodleihi.UI.NodleihiUi.Navy) &&
                    feedback.foregrounds.All(graphic => graphic && Close(graphic.color,feedback.normalForeground)),
                    action.name + " displays the same readable navy foreground as the preceding menu");
            }
        }
        private static void ReviewPreparationSprites(bool preparing)
        {
            foreach (var action in new[] { view.beginButton, view.overviewButton })
            {
                var feedback = action.GetComponent<MapButtonFeedback>();
                Settle(feedback);
                bool faceMatches = feedback.face is Image image
                    ? image.sprite == (preparing ? feedback.disabledSprite : feedback.normalSprite) &&
                        image.material == (!preparing && feedback.normalMaterial ? feedback.normalMaterial : image.defaultMaterial) &&
                        Mathf.Abs(image.pixelsPerUnitMultiplier * image.rectTransform.rect.height - image.sprite.rect.height) < .01f
                    : Close(feedback.face.color,preparing ? feedback.disabledFace : feedback.normalFace);
                Require(action.IsInteractable() == !preparing && faceMatches &&
                    feedback.foregrounds.All(graphic => graphic && Close(graphic.color,
                        preparing ? feedback.disabledForeground : feedback.normalForeground)),
                    action.name + (preparing ? " keeps readable foregrounds in its disabled preparation state" : " restores its normal palette after preparation unlocks"));
            }
        }
        private static void Require(bool pass, string message)
        {
            if (!pass) throw new Exception(message);
            checks++; Report.AppendLine("PASS " + message);
        }
        private static void Finish(Exception error)
        {
            EditorApplication.update -= Poll; SessionState.SetBool(Key, false);
            Report.AppendLine(error == null ? "PASS — " + checks + " checks" : "FAIL " + error);
            File.WriteAllText(MapSelectionBuilder.Output + (SessionState.GetBool(Key + ".Product", false) ? "/bootstrap-review.txt" : "/review.txt"), Report.ToString());
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SessionState.GetString(Key + ".StartScene", ""));
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.Exit(error == null ? 0 : 1);
            else Debug.Log(Report.ToString());
        }
        public static void Capture(string name, MapSelectionPresentation presentation, RectTransform detailRegion = null)
        {
            var canvas = presentation.GetComponentInParent<Canvas>();
            var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera; float oldDistance = canvas.planeDistance;
            var capture = new GameObject("Review UI camera", typeof(Camera)); capture.transform.position = new Vector3(0, -3500, -20);
            var camera = capture.GetComponent<Camera>(); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            camera.cullingMask = ~0; camera.nearClipPlane = .1f; camera.farClipPlane = 100;
            camera.orthographic = true;
            var rt = RenderTexture.GetTemporary(1600,900,24,RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            Texture2D image = null;
            try
            {
                RenderPipeline.SubmitRenderRequest(presentation.World.lens, new RenderPipeline.StandardRequest { destination = presentation.Target });
                var blur = presentation.GetComponentInChildren<MapBackdropBlur>(true);
                if (blur) blur.Refresh();
                camera.targetTexture = rt;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 2;
                Canvas.ForceUpdateCanvases();
                foreach (var text in presentation.GetComponentsInChildren<TMPro.TMP_Text>(true)) text.ForceMeshUpdate();
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = rt });
                RenderTexture.active = rt;
                image = new Texture2D(1600,900,TextureFormat.RGB24,false); image.ReadPixels(new Rect(0,0,1600,900),0,0); image.Apply();
                var skybox = presentation.World.lens.GetComponent<Skybox>();
                var shaders = presentation.World.GetComponentsInChildren<Renderer>(true)
                    .SelectMany(r => r.sharedMaterials).Where(m => m && m.shader).Select(m => m.shader)
                    .Concat(skybox && skybox.material && skybox.material.shader ? new[] { skybox.material.shader } : Array.Empty<Shader>())
                    .Distinct();
                var errors = shaders.SelectMany(shader => ShaderUtil.GetShaderMessages(shader)
                    .Where(message => message.severity.ToString() == "Error")
                    .Select(message => shader.name + ": " + message.message)).ToArray();
                Require(errors.Length == 0, "rendered " + name + " has no shader compiler errors: " + string.Join("; ", errors));
                var pixels = image.GetPixels32();
                int errorPixels = pixels.Count(pixel => pixel.r > 190 && pixel.b > 170 && pixel.g < 80);
                Require(errorPixels < pixels.Length / 50, "rendered " + name + " contains no widespread magenta error surface");
                if (detailRegion) CaptureRegion(name, camera, rt, detailRegion);
                else File.WriteAllBytes(MapSelectionBuilder.Output + "/" + name + ".png",image.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldDistance;
                camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(capture); if (image) Object.DestroyImmediate(image);
                Canvas.ForceUpdateCanvases();
            }
        }
        private static void CaptureRegion(string name, Camera camera, RenderTexture target, RectTransform region)
        {
            var corners = new Vector3[4]; region.GetWorldCorners(corners);
            Vector2 minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var corner in corners)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corner);
                minimum = Vector2.Min(minimum, point); maximum = Vector2.Max(maximum, point);
            }
            int x = Mathf.Clamp(Mathf.FloorToInt(minimum.x) - 8, 0, target.width);
            int y = Mathf.Clamp(Mathf.FloorToInt(minimum.y) - 8, 0, target.height);
            int right = Mathf.Clamp(Mathf.CeilToInt(maximum.x) + 8, 0, target.width);
            int top = Mathf.Clamp(Mathf.CeilToInt(maximum.y) + 8, 0, target.height);
            Require(right > x && top > y, name + " is visible inside the live capture target");
            var detail = new Texture2D(right - x, top - y, TextureFormat.RGB24, false);
            try
            {
                // Read the live render target directly; no existing screenshot is cropped or altered.
                detail.ReadPixels(new Rect(x, y, right - x, top - y), 0, 0); detail.Apply();
                File.WriteAllBytes(MapSelectionBuilder.Output + "/" + name + ".png", detail.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(detail); }
        }
    }
}
