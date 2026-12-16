using System;
using Noddsay.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>
    /// Presentation only: when an attack item lands on a team (<see cref="RaceItemEffects.Struck"/>), its half of the screen shows an
    /// "under attack" banner and a red edge flash. A lightning hit keeps the banner up while the team is struck and then turns it into
    /// the defence result (<see cref="RaceItemEffects.Countered"/> / <see cref="RaceItemEffects.CounterFailed"/>). A siren hit shows the
    /// banner once. It never blocks input and never changes gameplay.
    /// </summary>
    public sealed class RaceAttackAlert : MonoBehaviour
    {
        public enum Phase { Hidden, Alert, Defended, Failed }

        [Serializable]
        public sealed class TeamView
        {
            public CanvasGroup group;
            public RectTransform banner;
            public Image bannerFill;
            public Image[] stripes;
            public TMP_Text label;
            public AttackAlertEdgeGraphic edge;
            [NonSerialized] public Phase phase;
            [NonSerialized] public RaceItemType item;
            [NonSerialized] public float startedAt = -100f, releasedAt = -1f;
        }

        public RaceAttackAlertStyle style;
        public TeamView[] teams = { new TeamView(), new TeamView() };
        private RaceItemEffects items;

        /// <summary>Current banner phase of a team (tests, review).</summary>
        public Phase PhaseOf(int team) => team >= 0 && team < teams.Length ? teams[team].phase : Phase.Hidden;
        public bool IsShowing(int team) => PhaseOf(team) != Phase.Hidden;
        private static float Now => Time.unscaledTime;

        public void Bind(RaceStageRoot stage)
        {
            Detach();
            items = stage ? stage.Items : null;
            if (items != null) { items.Struck += OnStruck; items.Countered += OnCountered; items.CounterFailed += OnCounterFailed; }
            HideAll();
        }
        private void Detach()
        {
            if (items != null) { items.Struck -= OnStruck; items.Countered -= OnCountered; items.CounterFailed -= OnCounterFailed; }
            items = null;
        }
        private void OnDestroy() => Detach();
        private void OnDisable() => HideAll();
        private void Awake()
        {
            foreach (var view in teams)
            {
                if (view == null || !view.banner) continue;
                if (!view.bannerFill) view.bannerFill = view.banner.GetComponent<Image>();
                if (view.stripes == null || view.stripes.Length == 0)
                {
                    var found = new System.Collections.Generic.List<Image>();
                    foreach (Transform child in view.banner) if (child.GetComponent<Image>()) found.Add(child.GetComponent<Image>());
                    view.stripes = found.ToArray();
                }
            }
            HideAll();
        }

        private void OnStruck(int team, RaceItemType item) => Show(team, item);
        private void OnCountered(int team) => Result(team, Phase.Defended);
        private void OnCounterFailed(int team) => Result(team, Phase.Failed);

        public void Show(int team, RaceItemType item)
        {
            if (!style || team < 0 || team >= teams.Length) return;
            var view = teams[team];
            view.phase = Phase.Alert; view.item = item; view.startedAt = Now; view.releasedAt = -1f;
            Paint(view, item == RaceItemType.Siren ? style.sirenText : style.lightningText, style.bannerColor, style.stripeColor);
            if (view.edge) view.edge.SetThickness(style.edgeThickness);
        }

        /// <summary>Turns the banner of a struck team into its defence result, slamming in again.</summary>
        public void Result(int team, Phase result)
        {
            if (!style || team < 0 || team >= teams.Length) return;
            var view = teams[team];
            view.phase = result; view.startedAt = Now;
            if (result == Phase.Defended) Paint(view, style.defendedText, style.defendedBannerColor, style.defendedStripeColor);
            else Paint(view, style.failedText, style.failedBannerColor, style.failedStripeColor);
        }

        private static void Paint(TeamView view, string text, Color fill, Color stripe)
        {
            if (view.label) view.label.text = text;
            if (view.bannerFill) view.bannerFill.color = fill;
            if (view.stripes != null) foreach (var image in view.stripes) if (image) image.color = stripe;
        }

        private void HideAll()
        {
            foreach (var view in teams)
            {
                if (view == null) continue;
                view.phase = Phase.Hidden; view.startedAt = -100f;
                if (view.group) view.group.alpha = 0;
            }
        }

        private void LateUpdate()
        {
            if (!style) return;
            for (int team = 0; team < teams.Length; team++)
            {
                var view = teams[team];
                if (view == null || !view.group) continue;
                float t = Now - view.startedAt;
                switch (view.phase)
                {
                    case Phase.Alert: AnimateAlert(team, view, t); break;
                    case Phase.Defended:
                    case Phase.Failed: AnimateResult(view, t); break;
                    default: view.group.alpha = 0; break;
                }
            }
        }

        private void AnimateAlert(int team, TeamView view, float t)
        {
            // A lightning hit is held while the team is struck; anything else (siren, a released hit) plays its fixed length.
            bool held = view.item == RaceItemType.LightningArrow && items != null && items.IsLightningStruck(team);
            if (held || t < style.duration) view.releasedAt = -1f;
            else if (view.releasedAt < 0) view.releasedAt = Now; // the hit ended without a result event (reset, finish)
            float remaining = held ? float.PositiveInfinity
                : view.releasedAt < 0 ? style.duration - t : style.fadeSeconds - (Now - view.releasedAt);
            if (remaining <= 0) { view.phase = Phase.Hidden; view.group.alpha = 0; return; }
            view.group.alpha = Mathf.Clamp01(remaining / style.fadeSeconds);
            Slam(view, t);
            bool opening = t < style.duration;
            if (view.label)
            {
                bool blink = ((int)(t / (opening ? style.blinkSeconds : style.heldBlinkSeconds)) & 1) == 1;
                view.label.color = blink ? style.textBlinkColor : style.textColor;
            }
            if (view.edge)
            {
                var c = style.edgeColor;
                if (opening)
                {
                    // A few hard flashes right after the hit.
                    float flash = Mathf.Abs(Mathf.Sin(t / style.duration * style.edgeFlashes * Mathf.PI));
                    c.a *= flash * (1f - t / style.duration * .5f);
                }
                else c.a *= style.heldEdgeAlpha * (.5f + .5f * Mathf.Sin((t - style.duration) * style.heldPulsePerSecond * Mathf.PI * 2f));
                view.edge.color = c;
            }
        }

        private void AnimateResult(TeamView view, float t)
        {
            if (t >= style.resultSeconds) { view.phase = Phase.Hidden; view.group.alpha = 0; return; }
            view.group.alpha = Mathf.Clamp01((style.resultSeconds - t) / style.fadeSeconds);
            Slam(view, t, view.phase == Phase.Defended);
            bool defended = view.phase == Phase.Defended;
            if (view.label)
            {
                bool blink = defended && ((int)(t / style.blinkSeconds) & 1) == 1;
                view.label.color = blink ? style.defendedStripeColor : style.textColor;
            }
            if (view.edge)
            {
                var c = defended ? style.defendedEdgeColor : Color.clear;
                c.a *= Mathf.Clamp01(1f - t / (style.resultSeconds * .6f));
                view.edge.color = c;
            }
        }

        /// <summary>The banner opens vertically and the text lands from large; an alert also shakes for a moment.</summary>
        private void Slam(TeamView view, float t, bool shake = true)
        {
            float open = EaseOutBack(Mathf.Clamp01(t / style.slamSeconds));
            if (view.banner)
            {
                float offset = shake && t < style.shakeSeconds
                    ? Mathf.Sin(t * 70f) * style.shakePixels * (1f - t / style.shakeSeconds) : 0f;
                view.banner.localScale = new Vector3(1f, Mathf.Max(0f, open), 1f);
                view.banner.anchoredPosition = new Vector2(offset, view.banner.anchoredPosition.y);
            }
            if (view.label) view.label.rectTransform.localScale = Vector3.one * Mathf.Lerp(style.slamTextScale, 1f, open);
        }

        private static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
        }
    }
}
