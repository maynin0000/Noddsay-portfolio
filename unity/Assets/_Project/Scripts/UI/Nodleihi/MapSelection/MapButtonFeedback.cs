using Noddsay.StartScreen;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>
    /// Shared interaction treatment for destination cards and actions. Selection is independent of pointer focus,
    /// so hovering another destination never removes the committed destination's outline and checkmark.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler, ISelectHandler, IDeselectHandler, ISubmitHandler
    {
        public Button button;
        public Graphic face, border, shadow, shine;
        [Tooltip("Visual root to animate. Leave empty to animate the button RectTransform.")]
        public RectTransform content;
        public GameObject selectedMark;
        [Tooltip("Optional face sprites for Image-based actions. RoundedPanel cards do not use these.")]
        public Sprite normalSprite, disabledSprite;
        [Tooltip("Optional palette material for the enabled pack sprite. Disabled artwork uses the default UI material.")]
        public Material normalMaterial;
        [Tooltip("Optional disabled palette; absent keeps the original grey pack treatment.")]
        public Material disabledMaterial;
        [Tooltip("Optional labels and glyphs whose contrast follows the action's enabled state.")]
        public Graphic[] foregrounds = new Graphic[0];
        public Color normalForeground = Color.white;
        public Color disabledForeground = new Color(1, .96f, .86f, 1);

        [Header("Face")]
        public Color normalFace = new Color(1, .985f, .95f, 1);
        public Color hoverFace = Color.white;
        public Color pressedFace = new Color(.88f, .97f, 1, 1);
        public Color selectedFace = new Color(1, .985f, .91f, 1);
        public Color disabledFace = new Color(.82f, .86f, .84f, .8f);
        [Header("Outline")]
        public Color normalBorder = new Color(1, 1, 1, .95f);
        public Color hoverBorder = new Color(1, .87f, .29f, 1);
        public Color selectedBorder = new Color(1, .77f, .19f, 1);
        public Color disabledBorder = new Color(.76f, .82f, .83f, .62f);
        public Color shadowColor = new Color(.08f, .22f, .29f, .25f);

        [Header("Motion")]
        [Range(1, 1.12f)] public float hoverScale = 1.025f;
        [Range(1, 1.15f)] public float selectedScale = 1.04f;
        [Range(.9f, 1)] public float pressedScale = .975f;
        [Range(0, .1f)] public float selectionPopAmount = .045f;
        public Vector2 hoverOffset = new Vector2(3, 2);
        public Vector2 selectedOffset = new Vector2(8, 0);
        public Vector2 pressedOffset = new Vector2(0, -3);
        [Range(.03f, .3f)] public float responseSeconds = .09f;
        public bool IsSelected => selected;
        public bool IsHovered => hovered || keyboardFocus;

        private RectTransform animatedRoot;
        private Vector3 restingScale;
        private Vector2 restingPosition;
        private Vector2 positionVelocity;
        private float scaleVelocity, currentScale = 1;
        private bool selected, hovered, pointerDown, keyboardFocus, poseCaptured;
        private float clickAge = 10, selectionAge = 10, submitRemaining;

        public void Configure(Button targetButton, Graphic faceGraphic, Graphic borderGraphic, Graphic shadowGraphic,
            RectTransform visualRoot = null, GameObject selectionMark = null, Graphic shineGraphic = null)
        {
            if (poseCaptured && animatedRoot)
            {
                animatedRoot.localScale = restingScale;
                animatedRoot.anchoredPosition = restingPosition;
            }
            button = targetButton; face = faceGraphic; border = borderGraphic; shadow = shadowGraphic;
            content = visualRoot; selectedMark = selectionMark; shine = shineGraphic;
            poseCaptured = false;
            currentScale = 1; scaleVelocity = 0; positionVelocity = Vector2.zero;
            if (button) button.transition = Selectable.Transition.None;
        }

        private void Awake()
        {
            if (!button) button = GetComponent<Button>();
            if (button) button.transition = Selectable.Transition.None;
        }
        private void OnEnable()
        {
            CapturePose();
            hovered = pointerDown = keyboardFocus = false;
            currentScale = 1; scaleVelocity = 0; positionVelocity = Vector2.zero;
            clickAge = selectionAge = 10; submitRemaining = 0;
            Apply(0, true);
        }
        private void CapturePose()
        {
            animatedRoot = content ? content : transform as RectTransform;
            if (!animatedRoot) return;
            restingScale = animatedRoot.localScale;
            restingPosition = animatedRoot.anchoredPosition;
            poseCaptured = true;
        }
        private void OnDisable()
        {
            if (poseCaptured && animatedRoot)
            {
                animatedRoot.localScale = restingScale;
                animatedRoot.anchoredPosition = restingPosition;
            }
            hovered = pointerDown = keyboardFocus = false;
            if (shine) SetAlpha(shine, 0);
            poseCaptured = false;
        }
        public void SetSelected(bool value)
        {
            if (selected == value)
            {
                if (selectedMark) selectedMark.SetActive(value);
                return;
            }
            selected = value;
            if (value) { selectionAge = 0; clickAge = 0; }
            if (selectedMark) selectedMark.SetActive(value);
        }

        private bool Interactive => button && button.isActiveAndEnabled && button.IsInteractable();
        private void Update() => Tick(Time.unscaledDeltaTime);

        /// <summary>Unscaled simulation step exposed for deterministic capture/interaction checks.</summary>
        public void Tick(float seconds)
        {
            float dt = Mathf.Clamp(seconds, 0, .1f);
            clickAge += dt; selectionAge += dt; submitRemaining = Mathf.Max(0, submitRemaining - dt);
            Apply(dt, false);
        }
        private void Apply(float dt, bool instant)
        {
            if (!poseCaptured) CapturePose();
            if (!animatedRoot) return;
            // SmoothDamp divides by delta time when it reaches its target; zero-time preview steps must snap.
            instant |= dt <= 0;
            bool enabled = Interactive;
            bool hot = enabled && (hovered || keyboardFocus);
            bool down = enabled && (pointerDown || submitRemaining > 0);
            if (!enabled) pointerDown = false;
            float targetScale = enabled ? down ? pressedScale : selected ? selectedScale : hot ? hoverScale : 1 : 1;
            Vector2 offset = enabled ? down ? pressedOffset : selected ? selectedOffset : hot ? hoverOffset : Vector2.zero : Vector2.zero;
            float smoothing = Mathf.Max(.03f, responseSeconds);
            currentScale = instant ? targetScale : Mathf.SmoothDamp(currentScale, targetScale, ref scaleVelocity, smoothing, Mathf.Infinity, dt);
            float pop = selected && !down && enabled && selectionAge < .4f
                ? Mathf.Sin(selectionAge / .4f * Mathf.PI) * Mathf.Exp(-selectionAge * 7) * selectionPopAmount : 0;
            animatedRoot.localScale = restingScale * (currentScale + pop);
            animatedRoot.anchoredPosition = instant ? restingPosition + offset
                : Vector2.SmoothDamp(animatedRoot.anchoredPosition, restingPosition + offset, ref positionVelocity, smoothing, Mathf.Infinity, dt);

            Color targetFace = !enabled ? disabledFace : down ? pressedFace : selected ? selectedFace : hot ? hoverFace : normalFace;
            Color targetBorder = !enabled ? disabledBorder : selected ? selectedBorder : hot ? hoverBorder : normalBorder;
            float blend = instant ? 1 : 1 - Mathf.Exp(-dt * 22);
            if (face is Image faceImage)
            {
                if (normalMaterial || disabledMaterial)
                {
                    Material stateMaterial = enabled ? (normalMaterial ? normalMaterial : faceImage.defaultMaterial)
                        : (disabledMaterial ? disabledMaterial : faceImage.defaultMaterial);
                    if (faceImage.material != stateMaterial) faceImage.material = stateMaterial;
                }
                Sprite stateSprite = enabled ? normalSprite : disabledSprite;
                if (stateSprite)
                {
                    if (faceImage.sprite != stateSprite) faceImage.sprite = stateSprite;
                    // Pack variants have different source heights. Keep end caps uniformly scaled
                    // after a state swap as well as when the authored button size changes.
                    if (faceImage.type == Image.Type.Sliced && faceImage.rectTransform.rect.height > 0)
                    {
                        float pixelsPerUnit = stateSprite.rect.height / faceImage.rectTransform.rect.height;
                        if (!Mathf.Approximately(faceImage.pixelsPerUnitMultiplier, pixelsPerUnit))
                            faceImage.pixelsPerUnitMultiplier = pixelsPerUnit;
                    }
                }
            }
            Tint(face, targetFace, blend);
            Tint(border, targetBorder, blend);
            if (foregrounds != null)
                foreach (var foreground in foregrounds)
                    Tint(foreground, enabled ? normalForeground : disabledForeground, blend);
            if (shadow)
            {
                Color tint = shadowColor;
                tint.a *= !enabled ? .45f : down ? .45f : hot || selected ? 1.15f : 1;
                Tint(shadow, tint, blend);
            }
            if (shine)
            {
                float alpha = enabled ? Mathf.Max(hot ? .055f : 0, .36f * Mathf.Exp(-clickAge * 12)) : 0;
                SetAlpha(shine, alpha);
            }
            if (selectedMark)
            {
                selectedMark.SetActive(selected);
                float markScale = selected && selectionAge < .35f ? 1 + Mathf.Sin(selectionAge / .35f * Mathf.PI) * .14f : 1;
                selectedMark.transform.localScale = Vector3.one * markScale;
            }
        }
        private static void Tint(Graphic graphic, Color target, float blend)
        {
            if (!graphic) return;
            Color next = Color.Lerp(graphic.color, target, blend);
            if (((Vector4)(next - target)).sqrMagnitude < .000001f) next = target;
            if (graphic.color != next) graphic.color = next;
            // RoundedPanel stores its lower gradient separately from Graphic.color.
            if (graphic is RoundedPanel rounded)
            {
                Color bottom = next * new Color(.96f, .96f, .96f, 1);
                if (rounded.bottomColor != bottom) { rounded.bottomColor = bottom; rounded.SetVerticesDirty(); }
            }
        }
        private static void SetAlpha(Graphic graphic, float alpha)
        {
            Color tint = graphic.color;
            if (!Mathf.Approximately(tint.a, alpha)) { tint.a = alpha; graphic.color = tint; }
            if (graphic is RoundedPanel rounded)
            {
                Color bottom = rounded.bottomColor;
                if (!Mathf.Approximately(bottom.a, alpha)) { bottom.a = alpha; rounded.bottomColor = bottom; rounded.SetVerticesDirty(); }
            }
        }
        public void OnPointerEnter(PointerEventData eventData) { if (Interactive) hovered = true; }
        public void OnPointerExit(PointerEventData eventData) { hovered = false; pointerDown = false; }
        public void OnPointerDown(PointerEventData eventData)
        {
            if (Interactive && eventData.button == PointerEventData.InputButton.Left) pointerDown = true;
        }
        public void OnPointerUp(PointerEventData eventData) { if (eventData.button == PointerEventData.InputButton.Left) pointerDown = false; }
        public void OnPointerClick(PointerEventData eventData)
        {
            if (Interactive && eventData.button == PointerEventData.InputButton.Left) clickAge = 0;
        }
        public void OnSelect(BaseEventData eventData) { if (Interactive) keyboardFocus = true; }
        public void OnDeselect(BaseEventData eventData) { keyboardFocus = false; pointerDown = false; }
        public void OnSubmit(BaseEventData eventData)
        {
            if (!Interactive) return;
            submitRemaining = .085f; clickAge = 0;
        }
    }
}
