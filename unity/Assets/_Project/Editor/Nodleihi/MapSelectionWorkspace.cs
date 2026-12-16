using System;
using System.Collections.Generic;
using System.Linq;
using Noddsay.Nodleihi.MapSelection;
using Noddsay.StartScreen;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Previews the production scene without generating a second copy of its environment.</summary>
    [InitializeOnLoad]
    public static class MapSelectionWorkspace
    {
        public const string ScenePath = "Assets/_Project/Scenes/Frontend.unity";
        private static MapSelectionPresentation preview;
        private static PreviewState savedState;
        private static double lastFrame;
        private static bool resumeAfterSave;
        private static int resumeDestination = -1;
        private static Scene resumeScene;
        private static readonly List<TextMeshProUGUI> previewText = new List<TextMeshProUGUI>();
        public static bool IsPreviewing => preview && preview.World && !Application.isPlaying;
        internal static IReadOnlyList<MapDestination> PreviewDestinations => preview ? preview.destinations : Array.Empty<MapDestination>();

        static MapSelectionWorkspace()
        {
            AssemblyReloadEvents.beforeAssemblyReload += StopPreview;
            EditorApplication.quitting += StopPreview;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) StopPreview();
            };
            EditorSceneManager.sceneSaving += (scene, path) =>
            {
                if (!preview || preview.gameObject.scene != scene) return;
                resumeDestination = preview.SelectedIndex;
                resumeAfterSave = true;
                StopPreview();
            };
            EditorSceneManager.sceneSaved += scene =>
            {
                if (!resumeAfterSave) return;
                resumeAfterSave = false;
                resumeScene = scene;
                // Resume on the next editor update, including when inspector delayCall is idle.
                EditorApplication.update -= ResumeSavedPreview;
                EditorApplication.update += ResumeSavedPreview;
            };
            EditorSceneManager.sceneClosing += (scene, removing) =>
            {
                if (preview && preview.gameObject.scene == scene) StopPreview();
            };
        }

        [MenuItem("noddsay/Map Selection/Open production map selection")]
        public static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play before opening the map workspace.");
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                    if (SceneManager.GetSceneAt(i).isDirty)
                        throw new InvalidOperationException("Save the open scene before switching to Frontend.");
                StopPreview();
                scene = EditorSceneManager.OpenScene(ScenePath);
            }
            var view = FindPresentation(scene);
            if (!view || !view.sceneWorld)
                throw new InvalidOperationException("The production scene is missing its saved map environment.");
            Show(-1);
            FrameWorld();
            MapSelectionWorkspaceWindow.OpenWindow();
        }

        /// <summary>Open the production workspace at the stage passed with -mapSelectionStage.</summary>
        public static void OpenStage()
        {
            var args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-mapSelectionStage");
            if (option < 0 || option + 1 >= args.Length)
                throw new ArgumentException("Pass the stage scene name with -mapSelectionStage.");
            Open();
            int index = Array.FindIndex(preview.destinations, item => item && item.stage && item.stage.sceneName == args[option + 1]);
            if (index < 0) throw new ArgumentException("Unknown map stage: " + args[option + 1]);
            Show(index);
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            Debug.Log("Map selection opened at " + preview.Selected.title);
        }

        // Explicit one-time migration. Existing scene placements are never replaced.
        public static void InstallSceneWorld()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play before changing the production scene.");
            StopPreview();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Open Frontend before installing its environment.");
            var view = FindPresentation(scene);
            if (!view) throw new InvalidOperationException("Frontend map page is missing.");
            if (!view.sceneWorld)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MapSelectionBuilder.WorldPath);
                var world = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Undo.RegisterCreatedObjectUndo(world, "Place map environment in Frontend");
                world.name = "Map Selection Environment";
                world.transform.position = new Vector3(0, -1800, 0);
                Undo.RecordObject(view, "Bind scene map environment");
                view.sceneWorld = world.GetComponent<MapDioramaRig>();
                PrefabUtility.RecordPrefabInstancePropertyModifications(view);
            }
            var rig = view.sceneWorld;
            var binding = rig.GetComponent<MapSelectionSceneWorld>();
            if (!binding) binding = Undo.AddComponent<MapSelectionSceneWorld>(rig.gameObject);
            Undo.RecordObject(binding, "Bind map environment lifetime");
            binding.owner = view;
            PrefabUtility.RecordPrefabInstancePropertyModifications(binding);
            Undo.RecordObject(rig.lens, "Use map camera through the viewport");
            rig.lens.enabled = false;
            rig.lens.targetTexture = null;
            PrefabUtility.RecordPrefabInstancePropertyModifications(rig.lens);
            rig.gameObject.SetActive(true);
            var flow = view.GetComponentInParent<NodleihiFlow>();
            Undo.RecordObject(flow.gameObject, "Name production UI root");
            flow.gameObject.name = "Nodleihi Frontend";
            PrefabUtility.RecordPrefabInstancePropertyModifications(flow.gameObject);
            EditorSceneManager.MarkSceneDirty(scene);
        }

        public static void Show(int destination)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded) return;
            var view = FindPresentation(scene);
            if (!view || !view.sceneWorld) return;
            if (preview != view) StopPreview();
            var flow = view.GetComponentInParent<NodleihiFlow>();
            if (savedState == null) savedState = new PreviewState(view, flow);
            flow.PreviewPage(NodleihiPage.Map);
            preview = view;
            preview.CreatePreview();
            preview.ShowOverview();
            if (destination >= 0) preview.Select(destination);
            preview.Tick(10);
            foreach (var feedback in preview.GetComponentsInChildren<MapButtonFeedback>(true))
                for (int i = 0; i < 12; i++) feedback.Tick(.1f);
            RefreshPreviewText(true);
            lastFrame = 0;
            EditorApplication.update -= RenderPreview;
            EditorApplication.update += RenderPreview;
            RenderPreview();
        }

        public static void StopPreview()
        {
            EditorApplication.update -= RenderPreview;
            EditorApplication.update -= ResumeSavedPreview;
            resumeScene = default;
            try
            {
                if (preview)
                {
                    foreach (var edge in preview.GetComponentsInChildren<MapScrollEdgeBlur>(true)) edge.Release();
                    preview.ReleasePreview();
                }
            }
            finally
            {
                preview = null;
                previewText.Clear();
                var state = savedState;
                savedState = null;
                state?.Restore();
            }
        }

        private static void ResumeSavedPreview()
        {
            EditorApplication.update -= ResumeSavedPreview;
            var scene = resumeScene;
            resumeScene = default;
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !preview && scene.IsValid() && scene.isLoaded)
                Show(resumeDestination);
        }

        public static void FrameWorld()
        {
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded) return;
            var view = FindPresentation(scene);
            if (!view || !view.sceneWorld) return;
            var rig = view.sceneWorld;
            Selection.activeGameObject = rig.gameObject;
            var sceneView = SceneView.lastActiveSceneView;
            if (sceneView)
            {
                sceneView.in2DMode = false;
                sceneView.sceneLighting = true;
                sceneView.LookAt(rig.overview.position + rig.overview.forward * 58,
                    rig.overview.rotation, 38, false, true);
                sceneView.Repaint();
            }
        }

        public static void SelectCameraPose()
        {
            if (!IsPreviewing) return;
            var rig = preview.World;
            int index = preview.SelectedIndex;
            var pose = index >= 0 && index < rig.closeups.Length ? rig.closeups[index] : rig.overview;
            if (!pose) return;
            Selection.activeGameObject = pose.gameObject;
            EditorGUIUtility.PingObject(pose);
        }

        private static MapSelectionPresentation FindPresentation(Scene scene) => scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<MapSelectionPresentation>(true)).FirstOrDefault();

        private static void RefreshPreviewText(bool forceRebuild)
        {
            if (!preview) return;
            preview.GetComponentsInChildren(true, previewText);
            bool repaired = false;
            foreach (var label in previewText)
            {
                // TextMeshProUGUI.Awake sets this to true, but restoring prefab overrides can
                // reapply the serialized false value without running Awake again. TMP then
                // multiplies glyph sizes by 0.1 even though the authored fontSize is unchanged.
                // Restore UI coordinate units only for this temporary editor preview; the
                // existing PreviewState snapshot restores serialized values before saving.
                if (label.isOrthographic) continue;
                label.isOrthographic = true;
                repaired = true;
            }
            if (!forceRebuild && !repaired) return;
            Canvas.ForceUpdateCanvases();
            foreach (var label in previewText)
                if (label.isActiveAndEnabled) label.ForceMeshUpdate(false, true);
        }

        private static void RenderPreview()
        {
            // Unity can still invoke a callback from the current update's invocation snapshot
            // after sceneSaving unsubscribed it. Do not cancel the pending saved-view resume.
            if (!preview)
            { EditorApplication.update -= RenderPreview; return; }
            if (EditorApplication.isPlayingOrWillChangePlaymode || !preview.World)
            { StopPreview(); return; }
            double now = EditorApplication.timeSinceStartup;
            if (now - lastFrame < 1.0 / 30) return;
            lastFrame = now;
            // Keep edit-time rendering explicit; the saved camera never renders over other UI pages.
            try
            {
                // The Game view may have changed aspect since this preview was opened.
                preview.CreatePreview();
                // Prefab/Inspector refreshes may also invalidate text units while previewing.
                RefreshPreviewText(false);
                // Show finishes the transition; a zero-time tick follows the authored Transform
                // without replaying selection, mouse parallax or an animated camera transition.
                preview.Tick(0);
                RenderPipeline.SubmitRenderRequest(preview.World.lens,
                    new RenderPipeline.StandardRequest { destination = preview.Target });
                if (preview.backdropBlur) preview.backdropBlur.Refresh();
                foreach (var edge in preview.GetComponentsInChildren<MapScrollEdgeBlur>()) edge.Refresh();
                EditorApplication.QueuePlayerLoopUpdate();
            }
            catch (Exception error)
            {
                StopPreview();
                Debug.LogException(error);
            }
        }

        // Only fields changed by Show/Select/Tick are temporary. World transforms, camera anchors,
        // destination assets and unrelated UI properties remain authored and are never rolled back.
        private sealed class PreviewState
        {
            private readonly List<Action> restore = new List<Action>();
            private readonly List<Action> restoreTextRendering = new List<Action>();
            private readonly HashSet<UnityEngine.Object> touched = new HashSet<UnityEngine.Object>();
            private readonly Dictionary<UnityEngine.Object, HashSet<string>> temporaryPaths = new Dictionary<UnityEngine.Object, HashSet<string>>();
            private readonly GameObject prefabRoot;
            private readonly string prefabPath;
            private readonly PropertyModification[] originalOverrides;

            public PreviewState(MapSelectionPresentation view, NodleihiFlow flow)
            {
                prefabRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(flow.gameObject);
                prefabPath = prefabRoot ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(prefabRoot) : null;
                foreach (var page in flow.pages) Active(page);
                Active(flow.optionsPanel);
                if (flow.frontendSettings)
                {
                    Active(flow.frontendSettings.launcher ? flow.frontendSettings.launcher.gameObject : null);
                    Active(flow.frontendSettings.modal);
                }
                Active(view.details ? view.details.gameObject : null);
                Active(view.beginButton ? view.beginButton.gameObject : null);
                if (view.details)
                {
                    var group = view.details;
                    Track(group, "m_Alpha");
                    float alpha = group.alpha;
                    restore.Add(() => { if (group) group.alpha = alpha; });
                    Position(group.transform as RectTransform);
                }
                Text(view.title); Text(view.description); Text(view.startLabel);
                foreach (var label in view.cardStates) Text(label);
                if (view.beginButton)
                {
                    var button = view.beginButton;
                    Track(button, "m_Interactable");
                    bool interactable = button.interactable;
                    restore.Add(() => { if (button) button.interactable = interactable; });
                }
                if (view.viewport)
                {
                    var viewport = view.viewport;
                    Track(viewport, "m_Texture", "m_Material");
                    Track(viewport.rectTransform, "m_SizeDelta");
                    Vector2 size = viewport.rectTransform.sizeDelta;
                    Texture texture = viewport.texture;
                    // Graphic.material returns its default material even when the serialized field is null.
                    Material material = new SerializedObject(viewport).FindProperty("m_Material").objectReferenceValue as Material;
                    restore.Add(() =>
                    {
                        if (!viewport) return;
                        viewport.rectTransform.sizeDelta = size;
                        viewport.texture = texture;
                        viewport.material = material;
                    });
                }
                foreach (var edge in view.GetComponentsInChildren<MapScrollEdgeBlur>(true))
                {
                    var scroll = edge.GetComponent<ScrollRect>();
                    if (scroll && scroll.content)
                    {
                        LayoutRect(scroll.content);
                        foreach (RectTransform row in scroll.content) LayoutRect(row);
                    }
                    var mask = edge.viewport ? edge.viewport.GetComponent<RectMask2D>() : null;
                    if (mask)
                    {
                        Track(mask, "m_Softness");
                        Vector2Int softness = mask.softness;
                        restore.Add(() => { if (mask) mask.softness = softness; });
                    }
                    foreach (var graphic in edge.GetComponentsInChildren<Graphic>(true))
                    {
                        if (graphic is TMP_Text || graphic is TMP_SubMeshUI) continue;
                        Track(graphic, "m_Material");
                        Material original = new SerializedObject(graphic).FindProperty("m_Material").objectReferenceValue as Material;
                        restore.Add(() => { if (graphic) graphic.material = original; });
                    }
                }
                foreach (var feedback in view.GetComponentsInChildren<MapButtonFeedback>(true))
                {
                    bool selected = feedback.IsSelected;
                    restore.Add(() => { if (feedback) feedback.SetSelected(selected); });
                    Position(feedback.content ? feedback.content : feedback.transform as RectTransform, true);
                    Active(feedback.selectedMark);
                    if (feedback.selectedMark)
                    {
                        var mark = feedback.selectedMark.transform;
                        Track(mark, "m_LocalScale");
                        Vector3 scale = mark.localScale;
                        restore.Add(() => { if (mark) mark.localScale = scale; });
                    }
                    Graphic(feedback.face); Graphic(feedback.border);
                    Graphic(feedback.shadow); Graphic(feedback.shine);
                    if (feedback.foregrounds != null)
                        foreach (var foreground in feedback.foregrounds) Graphic(foreground);
                }
                // TMP derives these serialized caches when a previously hidden label is rendered.
                // Include the initial page as well because restoring its visibility can run TMP.OnEnable.
                var labels = new HashSet<TMP_Text>(flow.GetComponentsInChildren<TMP_Text>());
                labels.UnionWith(view.GetComponentsInChildren<TMP_Text>(true));
                foreach (var label in labels) TextRendering(label);
                originalOverrides = prefabRoot
                    ? (PrefabUtility.GetPropertyModifications(prefabRoot) ?? Array.Empty<PropertyModification>())
                        .Where(IsTemporary).Select(Clone).ToArray()
                    : Array.Empty<PropertyModification>();
            }

            private void Active(GameObject item)
            {
                if (!item) return;
                Track(item, "m_IsActive");
                bool value = item.activeSelf;
                restore.Add(() => { if (item) item.SetActive(value); });
            }

            private void Text(TMP_Text item)
            {
                if (!item) return;
                Track(item, "m_text");
                string value = item.text;
                restore.Add(() => { if (item) item.text = value; });
            }

            private void Position(RectTransform item, bool restoreScale = false)
            {
                if (!item) return;
                Track(item, "m_AnchoredPosition");
                if (restoreScale) Track(item, "m_LocalScale");
                Vector2 position = item.anchoredPosition;
                Vector3 scale = item.localScale;
                restore.Add(() =>
                {
                    if (!item) return;
                    item.anchoredPosition = position;
                    if (restoreScale) item.localScale = scale;
                });
            }

            private void LayoutRect(RectTransform item)
            {
                Track(item, "m_AnchorMin", "m_AnchorMax", "m_SizeDelta", "m_AnchoredPosition");
                Vector2 minimum = item.anchorMin, maximum = item.anchorMax;
                Vector2 size = item.sizeDelta, position = item.anchoredPosition;
                restore.Add(() =>
                {
                    if (!item) return;
                    item.anchorMin = minimum; item.anchorMax = maximum;
                    item.sizeDelta = size; item.anchoredPosition = position;
                });
            }

            private void Graphic(Graphic item)
            {
                if (!item) return;
                Track(item, "m_Color");
                if (item is TMP_Text) Track(item, "m_fontColor");
                Color color = item.color;
                var rounded = item as RoundedPanel;
                if (rounded) Track(rounded, "bottomColor");
                Color bottom = rounded ? rounded.bottomColor : default;
                var image = item as Image;
                if (image) Track(image, "m_Sprite", "m_Material", "m_PixelsPerUnitMultiplier");
                Sprite sprite = image ? image.sprite : null;
                Material material = image ? new SerializedObject(image).FindProperty("m_Material").objectReferenceValue as Material : null;
                float pixelsPerUnit = image ? image.pixelsPerUnitMultiplier : 1;
                restore.Add(() =>
                {
                    if (!item) return;
                    item.color = color;
                    if (rounded) { rounded.bottomColor = bottom; rounded.SetVerticesDirty(); }
                    if (image)
                    {
                        image.sprite = sprite;
                        image.material = material;
                        image.pixelsPerUnitMultiplier = pixelsPerUnit;
                    }
                });
            }

            public void Restore()
            {
                foreach (var action in restore) action();
                foreach (var action in restoreTextRendering) action();
                foreach (var item in touched)
                {
                    if (!item) continue;
                    EditorUtility.SetDirty(item);
                    if (PrefabUtility.IsPartOfPrefabInstance(item))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(item);
                }
                if (prefabRoot)
                {
                    // Recording values alone can retain cached overrides created by UI/TMP setters.
                    // Replace only our temporary property paths; keep every other UI and all world edits.
                    var current = PrefabUtility.GetPropertyModifications(prefabRoot) ?? Array.Empty<PropertyModification>();
                    PrefabUtility.SetPropertyModifications(prefabRoot,
                        current.Where(modification => !IsTemporary(modification)).Concat(originalOverrides).ToArray());
                }
            }

            private void Track(UnityEngine.Object item, params string[] paths)
            {
                touched.Add(item);
                if (!prefabRoot) return;
                var source = PrefabUtility.GetCorrespondingObjectFromSourceAtPath(item, prefabPath);
                if (!source) return;
                if (!temporaryPaths.TryGetValue(source, out var fields))
                    temporaryPaths[source] = fields = new HashSet<string>();
                fields.UnionWith(paths);
            }

            private bool IsTemporary(PropertyModification modification) => modification.target &&
                temporaryPaths.TryGetValue(modification.target, out var paths) && paths.Any(path =>
                    modification.propertyPath == path || modification.propertyPath.StartsWith(path + ".", StringComparison.Ordinal));

            private static PropertyModification Clone(PropertyModification modification) => new PropertyModification
            {
                target = modification.target, propertyPath = modification.propertyPath,
                value = modification.value, objectReference = modification.objectReference
            };

            private void TextRendering(TMP_Text label)
            {
                Track(label, "m_isOrthographic", "m_TextStyleHashCode", "m_ActiveFontFeatures", "m_fontColor32");
                using var serialized = new SerializedObject(label);
                bool orthographic = serialized.FindProperty("m_isOrthographic").boolValue;
                int style = serialized.FindProperty("m_TextStyleHashCode").intValue;
                var features = serialized.FindProperty("m_ActiveFontFeatures");
                int[] featureValues = Enumerable.Range(0, features.arraySize)
                    .Select(index => features.GetArrayElementAtIndex(index).intValue).ToArray();
                var packedColor = serialized.FindProperty("m_fontColor32");
                bool colorProperty = packedColor.propertyType == SerializedPropertyType.Color;
                Color color = colorProperty ? packedColor.colorValue : default;
                long rgba = colorProperty ? 0 : packedColor.FindPropertyRelative("rgba").longValue;
                restoreTextRendering.Add(() =>
                {
                    if (!label) return;
                    using var state = new SerializedObject(label);
                    state.FindProperty("m_isOrthographic").boolValue = orthographic;
                    state.FindProperty("m_TextStyleHashCode").intValue = style;
                    var fontFeatures = state.FindProperty("m_ActiveFontFeatures");
                    fontFeatures.arraySize = featureValues.Length;
                    for (int i = 0; i < featureValues.Length; i++) fontFeatures.GetArrayElementAtIndex(i).intValue = featureValues[i];
                    var fontColor = state.FindProperty("m_fontColor32");
                    if (colorProperty) fontColor.colorValue = color;
                    else fontColor.FindPropertyRelative("rgba").longValue = rgba;
                    state.ApplyModifiedPropertiesWithoutUndo();
                });
            }
        }
    }

    public sealed class MapSelectionWorkspaceWindow : EditorWindow
    {
        public static void OpenWindow() => GetWindow<MapSelectionWorkspaceWindow>("맵 선택 편집");

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Frontend · 실제 게임의 맵 선택", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Hierarchy의 Map Selection Environment를 펼쳐 배치하세요. 씬을 저장하면 게임에도 반영됩니다.", MessageType.Info);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("3D 배경으로 이동")) MapSelectionWorkspace.FrameWorld();
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Game 뷰에서 구도 확인");
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("전체 풍경")) MapSelectionWorkspace.Show(-1);
                    var destinations = MapSelectionWorkspace.PreviewDestinations;
                    for (int i = 0; i < destinations.Count; i++)
                        if (GUILayout.Button(destinations[i].region)) MapSelectionWorkspace.Show(i);
                }
                if (MapSelectionWorkspace.IsPreviewing)
                {
                    if (GUILayout.Button("현재 카메라 기준 선택")) MapSelectionWorkspace.SelectCameraPose();
                    EditorGUILayout.HelpBox("카메라 기준의 Position·Rotation을 바꾸면 Game 뷰에 바로 반영됩니다. 씬을 저장하면 구도가 유지됩니다.", MessageType.None);
                }
                if (MapSelectionWorkspace.IsPreviewing && GUILayout.Button("미리보기 끄기"))
                    MapSelectionWorkspace.StopPreview();
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Play 시에는 타이틀부터 정상 진행합니다.", EditorStyles.wordWrappedMiniLabel);
        }
    }
}
