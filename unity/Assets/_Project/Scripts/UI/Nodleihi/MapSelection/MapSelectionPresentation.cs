using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>Presents the scene's menu diorama. Match preparation remains in NodleihiFlow.</summary>
    public sealed partial class MapSelectionPresentation : MonoBehaviour
    {
        [Tooltip("Authored world in the product scene. It is reused across visits and is never destroyed by this page.")]
        public MapDioramaRig sceneWorld;
        [Tooltip("Fallback for standalone UI previews that do not have a scene world.")]
        public MapDioramaRig worldPrefab;
        public MapDestination[] destinations;
        public RawImage viewport;
        public MapBackdropBlur backdropBlur;
        public Button[] cards;
        public Graphic[] cardBorders;
        public TMP_Text[] cardStates;
        public Button overviewButton, beginButton;
        public CanvasGroup details;
        public TMP_Text title, description, startLabel;
        [Tooltip("Pill badge beside the eyebrow. Its width follows the last visible star.")]
        public RectTransform difficultyBadge;
        public Graphic[] difficultyStars;
        [Range(.2f, 2)] public float travelSeconds = 1.05f;
        [Tooltip("Outward camera arc as a fraction of travel distance. Zero keeps only the gentle vertical lift.")]
        [Range(0, .25f)] public float travelArc = .12f;
        [Header("Overview mouse motion")]
        [Tooltip("Gently orbit the settled overview with the mouse. Selecting a destination suspends this motion.")]
        public bool overviewMouseMotion = true;
        [Tooltip("Maximum horizontal orbit at either screen edge, in degrees.")]
        [Range(0, 3)] public float overviewYawDegrees = 1.1f;
        [Tooltip("Maximum vertical orbit at the top or bottom of the screen, in degrees.")]
        [Range(0, 2)] public float overviewPitchDegrees = .55f;
        [Tooltip("Unscaled smoothing time. A larger value makes the overview follow the mouse more gently.")]
        [Min(.05f)] public float overviewResponseSeconds = .4f;
        public event Action<MapDestination> SelectionChanged;
        public MapDestination Selected => selected >= 0 && selected < destinations.Length ? destinations[selected] : null;
        public int SelectedIndex => selected;
        public bool IsMoving => travel < 1;
        public MapDioramaRig World => world;
        public RenderTexture Target => target;
        private MapDioramaRig world;
        private bool ownsWorld, sceneWorldWasActive;
        private RenderTexture target;
        private int selected = -1;
        private float travel = 1;
        private Vector3 fromPosition;
        private Vector3 travelControl;
        private Quaternion fromRotation;
        private Transform destinationPose;
        private UnityEngine.Events.UnityAction[] cardActions;
        private bool available, preparing;
        private RectTransform canvasRect;
        private Vector2 detailOrigin;
        private bool detailOriginCaptured;
        private Vector2 overviewAngles;
        private const float OverviewFocusDistance = 58;
        private float entryReveal = 1;

        /// <summary>Accepts the character page's rendered world without resetting the camera or animation.</summary>
        public void ReceivePreview(MapDioramaRig incomingWorld, RenderTexture incomingTarget, bool owned, bool wasActive)
        {
            ReleasePreview();
            world = incomingWorld; target = incomingTarget;
            ownsWorld = owned; sceneWorldWasActive = wasActive;
            viewport.texture = target;
            if (backdropBlur) backdropBlur.SetSource(target);
        }
        public void SetEntryReveal(float value)
        {
            entryReveal = Mathf.Clamp01(value);
            if (backdropBlur) backdropBlur.reveal = entryReveal;
        }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            preparing = false;
            CreatePreview();
            cardActions = new UnityEngine.Events.UnityAction[cards.Length];
            for (int i = 0; i < cards.Length; i++)
            {
                int index = i;
                cardActions[i] = () => Select(index);
                cards[i].onClick.AddListener(cardActions[i]);
            }
            overviewButton.onClick.AddListener(ShowOverview);
            ShowOverview();
            SetPreparing(false);
        }
        private void OnDisable()
        {
            if (cardActions != null)
                for (int i = 0; i < cards.Length; i++) if (cards[i]) cards[i].onClick.RemoveListener(cardActions[i]);
            cardActions = null;
            if (overviewButton) overviewButton.onClick.RemoveListener(ShowOverview);
            ReleasePreview();
        }
        private void OnDestroy() => ReleasePreview();

        // Also used by the editor capture tool; never changes global lighting or gameplay cameras.
        public void CreatePreview()
        {
            if (!viewport) return;
            if (!detailOriginCaptured && details)
            {
                detailOrigin = ((RectTransform)details.transform).anchoredPosition;
                detailOriginCaptured = true;
            }
            if (world) { EnsureTarget(); return; }
            var source = sceneWorld ? sceneWorld : worldPrefab;
            if (!source || !source.lens || !source.overview) return;
            ownsWorld = !sceneWorld;
            if (ownsWorld)
            {
                world = Instantiate(worldPrefab, new Vector3(0, -1800, 0), Quaternion.identity);
                // Gameplay may still be active while a return to the menu unloads it.
                SceneManager.MoveGameObjectToScene(world.gameObject, gameObject.scene);
                world.name = "Map selection · preview world";
                world.gameObject.hideFlags = HideFlags.DontSave;
            }
            else
            {
                world = sceneWorld;
                sceneWorldWasActive = world.gameObject.activeSelf;
            }
            // Never let the presentation camera render directly to the game display.
            world.lens.enabled = false;
            world.gameObject.SetActive(true);
            world.lens.transform.SetPositionAndRotation(world.overview.position, world.overview.rotation);
            EnsureTarget();
            // Editor previews explicitly submit render requests instead of running a scene camera.
            world.lens.enabled = Application.isPlaying;
        }
        private void EnsureTarget()
        {
            if (!world) return;
            if (!canvasRect) canvasRect = viewport.GetComponentInParent<Canvas>().GetComponent<RectTransform>();
            viewport.rectTransform.sizeDelta = canvasRect.rect.size;
            var rect = viewport.rectTransform.rect;
            float aspect = rect.height > 0 ? rect.width / rect.height : 16f / 9f;
            int width = Mathf.Clamp(Screen.width, 1280, 1920);
            int height = Mathf.Max(1, Mathf.RoundToInt(width / aspect));
            if (target && target.width == width && target.height == height) return;
            if (target) { world.lens.targetTexture = null; viewport.texture = null; target.Release(); Dispose(target); }
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            { name = "Map selection · viewport", antiAliasing = 2, hideFlags = HideFlags.DontSave };
            target.Create(); world.lens.targetTexture = target; world.lens.aspect = aspect;
            viewport.texture = target;
            if (backdropBlur) backdropBlur.SetSource(target);
        }
        public void ReleasePreview()
        {
            if (backdropBlur) backdropBlur.Release();
            if (world)
            {
                world.SetDestinationLighting(null, immediate: true);
                if (world.lens)
                {
                    world.lens.enabled = false;
                    world.lens.targetTexture = null;
                    if (world.overview)
                        world.lens.transform.SetPositionAndRotation(world.overview.position, world.overview.rotation);
                }
                world.gameObject.SetActive(!Application.isPlaying && !ownsWorld && sceneWorldWasActive);
                if (ownsWorld) Dispose(world.gameObject);
                world = null;
            }
            ownsWorld = false;
            destinationPose = null;
            travel = 1;
            overviewAngles = Vector2.zero;
            ResetWorldNavigation();
            if (viewport) viewport.texture = null;
            if (target) { target.Release(); Dispose(target); target = null; }
        }
        private static void Dispose(UnityEngine.Object value)
        {
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
        public void Select(int index)
        {
            if (preparing || entryReveal < 1) return;
            if (index < 0 || index >= destinations.Length || !destinations[index] || !world || index >= world.closeups.Length) return;
            if (index == selected)
            {
                ShowOverview();
                return;
            }
            selected = index;
            world.SetDestinationLighting(Selected);
            title.text = Selected.title; description.text = Selected.description;
            ShowDifficulty(Selected.difficulty);
            details.gameObject.SetActive(true); details.alpha = 0;
            SetAvailability(Selected.stage != null);
            BeginMove(world.closeups[index]);
            RefreshCards();
            // Selecting from the world (island click) does not move UI focus, so bring the chosen card into the list view.
            var list = cards[index] ? cards[index].GetComponentInParent<MapDestinationScroll>() : null;
            if (list) list.EnsureVisible((RectTransform)cards[index].transform);
            SelectionChanged?.Invoke(Selected);
        }
        private void ShowDifficulty(int stars)
        {
            if (!difficultyBadge || difficultyStars == null) return;
            int shown = Mathf.Clamp(stars, 0, difficultyStars.Length);
            for (int i = 0; i < difficultyStars.Length; i++) difficultyStars[i].gameObject.SetActive(i < shown);
            difficultyBadge.gameObject.SetActive(shown > 0);
            if (shown == 0) return;
            // The pill ends a fixed padding after the last visible star.
            var last = difficultyStars[shown - 1].rectTransform;
            var size = difficultyBadge.sizeDelta;
            size.x = last.anchoredPosition.x + last.rect.width * .5f + size.y * .45f;
            difficultyBadge.sizeDelta = size;
        }
        public void ShowOverview()
        {
            selected = -1; available = false;
            details.gameObject.SetActive(false);
            beginButton.interactable = false; beginButton.gameObject.SetActive(false);
            if (world)
            {
                world.SetDestinationLighting(null);
                BeginMove(world.overview);
            }
            RefreshCards(); SelectionChanged?.Invoke(null);
        }
        public void SetAvailability(bool canStart)
        {
            available = canStart;
            beginButton.gameObject.SetActive(selected >= 0);
            beginButton.interactable = available && !IsMoving && !preparing;
            startLabel.text = available ? "이 맵으로 출발" : Selected && !Selected.stage ? "사막 탐험 준비 중" : "현재 출발할 수 없어요";
        }
        public void SetPreparing(bool value)
        {
            preparing = value;
            foreach (var card in cards) card.interactable = !value;
            overviewButton.interactable = !value;
            beginButton.interactable = available && selected >= 0 && !IsMoving && !value;
        }
        private void RefreshCards()
        {
            for (int i = 0; i < cards.Length; i++)
            {
                bool active = i == selected;
                var feedback = cards[i].GetComponent<MapButtonFeedback>();
                if (feedback) feedback.SetSelected(active);
                cardStates[i].text = active ? "선택한 여행지" : destinations[i].cardSubtitle;
            }
        }
        private void BeginMove(Transform pose)
        {
            destinationPose = pose; fromPosition = world.lens.transform.position; fromRotation = world.lens.transform.rotation;
            ResetWorldNavigation();
            // Capture the displayed pose before removing mouse motion so a click never snaps the camera.
            overviewAngles = Vector2.zero;
            Vector3 midpoint = (fromPosition + pose.position) * .5f;
            Vector3 up = world.transform.up;
            Vector3 horizontal = Vector3.ProjectOnPlane(pose.position - fromPosition, up);
            Vector3 outward = Vector3.Cross(up, horizontal).normalized;
            // Bow around the miniature world, rather than cutting straight across it.
            // The sign keeps either destination's approach on the seaward side.
            if (Vector3.Dot(outward, midpoint - world.transform.position) < 0) outward = -outward;
            float distance = Vector3.Distance(fromPosition, pose.position);
            float bow = Mathf.Min(horizontal.magnitude * travelArc, 4.8f);
            float lift = Mathf.Min(distance * .035f, 1.2f);
            // A quadratic Bezier reaches half its control-point offset at mid-travel.
            travelControl = midpoint + 2 * (outward * bow + up * lift);
            travel = 0; beginButton.interactable = false;
        }
        public void Tick(float deltaTime)
        {
            if (world) world.TickLighting(deltaTime);
            if (!world || !destinationPose) return;
            travel = Mathf.Min(1, travel + deltaTime / Mathf.Max(.1f, travelSeconds));
            float t = travel * travel * (3 - 2 * travel);
            float remaining = 1 - t;
            Vector3 position = remaining * remaining * fromPosition + 2 * remaining * t * travelControl + t * t * destinationPose.position;
            world.lens.transform.SetPositionAndRotation(position, Quaternion.Slerp(fromRotation, destinationPose.rotation, t));
            details.alpha = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, .9f, travel));
            float reveal = Mathf.InverseLerp(.28f, .95f, travel);
            float settle = 1 - Mathf.Pow(1 - reveal, 3);
            ((RectTransform)details.transform).anchoredPosition = detailOrigin + Vector2.down * (1 - settle) * 38;
            beginButton.interactable = selected >= 0 && available && !IsMoving && !preparing;
        }
        /// <summary>Deterministic overview motion; pointer coordinates are normalized to [-1, 1].</summary>
        public void TickOverviewMotion(Vector2 normalizedPointer, float deltaTime)
        {
            if (!world || !world.overview || IsMoving || preparing || entryReveal < 1)
            {
                overviewAngles = Vector2.zero;
                return;
            }
            Vector2 desired = selected < 0 && overviewMouseMotion
                ? new Vector2(Mathf.Clamp(normalizedPointer.x, -1, 1) * overviewYawDegrees,
                    Mathf.Clamp(normalizedPointer.y, -1, 1) * overviewPitchDegrees)
                : Vector2.zero;
            float blend = 1 - Mathf.Exp(-Mathf.Max(0, deltaTime) / Mathf.Max(.05f, overviewResponseSeconds));
            overviewAngles = Vector2.Lerp(overviewAngles, desired, blend);
            ApplyWorldNavigation(deltaTime);
        }

        private static Vector2 OverviewPointer()
        {
            if (!Application.isFocused || Mouse.current == null || Screen.width <= 0 || Screen.height <= 0)
                return Vector2.zero;
            Vector2 pointer = Mouse.current.position.ReadValue();
            if (pointer.x < 0 || pointer.x > Screen.width || pointer.y < 0 || pointer.y > Screen.height)
                return Vector2.zero;
            return new Vector2(pointer.x / Screen.width * 2 - 1, pointer.y / Screen.height * 2 - 1);
        }

        private void Update()
        {
            EnsureTarget();
            if (entryReveal < 1) return;
            Tick(Time.unscaledDeltaTime);
            TickOverviewMotion(OverviewPointer(), Time.unscaledDeltaTime);
        }
    }
}
