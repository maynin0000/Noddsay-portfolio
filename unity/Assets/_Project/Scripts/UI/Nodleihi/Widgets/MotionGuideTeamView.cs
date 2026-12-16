using Noddsay.Motion;
using TMPro;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>One team's input-transparent, translucent prompt. Receives state; never decides gestures.</summary>
    public sealed class MotionGuideTeamView : MonoBehaviour
    {
        public MotionGuideStyle style;
        public CanvasGroup visibility;
        public MotionGuideBackdropGraphic backdrop;
        public TMP_Text heading, instruction;
        public TMP_Text[] playerLabels = new TMP_Text[2];
        public MotionGuidePoseGraphic[] soloFigures = new MotionGuidePoseGraphic[2];
        public MotionGuidePoseGraphic pairFigure;
        public MotionGuideSpritePlayer[] soloAnimations = new MotionGuideSpritePlayer[2];
        public MotionGuideSpritePlayer pairAnimation;
        public bool HasPrompt { get; private set; }
        public MotionCode Motion { get; private set; }
        public int PendingMask { get; private set; }
        public int CompletedMask { get; private set; }
        public float VisibleAlpha => visibility ? visibility.alpha : 0;

        private Material headingMaterial;
        private Material[] labelMaterials = new Material[2];
        private float[] labelSizes = new float[2];
        private Vector3 headingScale = Vector3.one, pairAnimationScale = Vector3.one;
        private bool pairStyled;

        private void Awake()
        {
            if (heading)
            {
                // The defence heading is enlarged and pulses; grow it from its centre so it stays centred on the team's half.
                CenterPivot(heading.rectTransform);
                headingMaterial = heading.fontSharedMaterial; headingScale = heading.rectTransform.localScale;
            }
            if (pairAnimation) pairAnimationScale = pairAnimation.transform.localScale;
            for (int side = 0; side < playerLabels.Length && side < labelMaterials.Length; side++)
                if (playerLabels[side]) { labelMaterials[side] = playerLabels[side].fontSharedMaterial; labelSizes[side] = playerLabels[side].fontSize; }
            if (instruction) instruction.gameObject.SetActive(false);
            HideImmediate();
        }

        /// <summary>Moves the pivot to the middle without moving the rect, so scaling happens around its centre.</summary>
        private static void CenterPivot(RectTransform r)
        {
            var centre = new Vector2(.5f, .5f);
            var shift = Vector2.Scale(centre - r.pivot, Vector2.Scale(r.rect.size, r.localScale));
            r.pivot = centre; r.anchoredPosition += shift;
        }

        /// <summary>0..1 beat shared by the defence name and figure; peaks sharply so it reads as a sparkle.</summary>
        private float Sparkle()
        {
            float beat = .5f + .5f * Mathf.Sin(Time.unscaledTime * style.pairHeadingPulsePerSecond * Mathf.PI * 2f);
            return beat;
        }

        /// <summary>Switches the heading and player lines between the shared look and the neon defence (paired) look.</summary>
        private void StyleText(bool paired)
        {
            pairStyled = paired;
            if (heading)
            {
                heading.fontSharedMaterial = paired && style.pairHeadingMaterial ? style.pairHeadingMaterial : headingMaterial;
                if (!paired) heading.rectTransform.localScale = headingScale;
            }
            if (!paired && pairAnimation) pairAnimation.transform.localScale = pairAnimationScale;
            for (int side = 0; side < playerLabels.Length && side < labelMaterials.Length; side++)
                if (playerLabels[side])
                {
                    playerLabels[side].fontSharedMaterial = paired && style.pairLabelMaterial ? style.pairLabelMaterial : labelMaterials[side];
                    playerLabels[side].fontSize = paired ? labelSizes[side] * style.pairLabelSizeScale : labelSizes[side];
                }
        }
        private void OnDisable() => HideImmediate();

        public void Present(int team, MotionGuideCatalog.Entry entry, int pending, int completed, int tracked, bool restartAnimation = false)
        {
            if (!style || entry == null) { HideImmediate(); return; }
            if (!HasPrompt || restartAnimation) ResetAnimations();
            HasPrompt = true; Motion = entry.motion; PendingMask = pending; CompletedMask = completed & ~pending;
            heading.text = entry.isPaired && !string.IsNullOrEmpty(style.pairHeadingText) ? style.pairHeadingText : entry.title;
            if (pairStyled != entry.isPaired) StyleText(entry.isPaired);
            if (!entry.isPaired) heading.color = style.text; // the defence heading colour is animated in Update
            if (backdrop) backdrop.color = style.shadow;
            pairFigure.gameObject.SetActive(entry.isPaired);
            pairFigure.motion = entry.motion; pairFigure.paired = true;
            pairFigure.color = Tint((CompletedMask & 1) != 0 ? style.completed : style.leftPlayer, style.figureOpacity);
            pairFigure.partnerColor = Tint((CompletedMask & 2) != 0 ? style.completed : style.rightPlayer, style.figureOpacity);
            pairFigure.animationSpeed = style.animationSpeed;
            pairFigure.SetVerticesDirty();
            if (pairAnimation && pairAnimation.image) pairAnimation.image.material = style.pairSpriteMaterial;
            bool pairedAnimation = entry.isPaired && pairAnimation
                && pairAnimation.Play(entry.animations, Color.Lerp(style.pairSpriteTint, style.pairHeadingSparkle,
                    Mathf.Pow(Sparkle(), 4) * style.pairFigureSparkle)); // presented every frame, so the flash animates
            pairFigure.enabled = !pairedAnimation;
            if (!entry.isPaired && pairAnimation) pairAnimation.Stop();
            for (int side = 0; side < 2; side++)
            {
                int bit = 1 << side;
                bool asked = (pending & bit) != 0, done = (CompletedMask & bit) != 0;
                bool involved = asked || done;
                var g = soloFigures[side];
                g.gameObject.SetActive(!entry.isPaired && involved);
                g.motion = entry.motion; g.paired = false;
                g.color = Tint(done ? style.completed : side == 0 ? style.leftPlayer : style.rightPlayer, style.figureOpacity);
                g.animationSpeed = style.animationSpeed;
                g.SetVerticesDirty();
                bool animated = !entry.isPaired && involved && soloAnimations != null && side < soloAnimations.Length
                    && soloAnimations[side] && soloAnimations[side].Play(entry.animations,
                        Tint(done ? style.completed : Color.white, style.spriteOpacity));
                g.enabled = !animated;
                if (!animated && soloAnimations != null && side < soloAnimations.Length && soloAnimations[side])
                    soloAnimations[side].Stop();
                var label = playerLabels[side];
                label.gameObject.SetActive(involved || entry.isPaired);
                label.text = (team * 2 + side + 1) + "P · " + (done ? style.complete : !asked ? style.partnerHint : (tracked & bit) == 0 ? style.trackingLost : style.prompt);
                label.color = done ? style.completed : entry.isPaired ? style.pairLabelColor : style.text;
            }
        }

        private static Color Tint(Color c, float a) { c.a *= a; return c; }
        public void Hide() { HasPrompt = false; PendingMask = CompletedMask = 0; }
        public void HideImmediate() { Hide(); if (visibility) visibility.alpha = 0; StopFigures(); }
        private void StopFigures()
        {
            if (pairStyled && style) StyleText(false);
            if (pairFigure) pairFigure.gameObject.SetActive(false);
            foreach (var figure in soloFigures) if (figure) figure.gameObject.SetActive(false);
            ResetAnimations();
        }
        private void ResetAnimations()
        {
            if (pairAnimation) pairAnimation.Stop();
            if (soloAnimations != null) foreach (var player in soloAnimations) if (player) player.Stop();
        }
        private void Update()
        {
            if (!visibility) return;
            float duration = style ? Mathf.Max(.01f, style.fadeSeconds) : .18f;
            // The defence (paired) prompt is drawn fully opaque so it reads clearly over the race.
            float target = HasPrompt && style ? (pairFigure && pairFigure.gameObject.activeSelf ? 1f : style.opacity) : 0;
            visibility.alpha = Mathf.MoveTowards(visibility.alpha, target, Time.unscaledDeltaTime / duration);
            if (!HasPrompt && visibility.alpha <= 0) StopFigures();
            if (pairStyled && style && heading)
            {
                // Sparkle: a short bright flash at the top of each beat, with a gentle swell of the name and figure.
                float beat = Sparkle();
                heading.color = Color.Lerp(style.pairHeadingColor, style.pairHeadingSparkle, beat * beat * beat * beat);
                heading.rectTransform.localScale = headingScale * style.pairHeadingSizeScale * (1f + style.pairHeadingPulseScale * beat);
                if (pairAnimation) pairAnimation.transform.localScale = pairAnimationScale * (1f + style.pairFigurePulseScale * beat);
            }
        }
    }
}
