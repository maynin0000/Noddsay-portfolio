using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Glass warning beacon with authoritative recovery and a soft animated ready halo.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SosCooldownGraphic : MaskableGraphic
    {
        public RaceActionStyle style;
        public float RecoveryProgress { get; private set; } = 1;
        public bool CoolingDown { get; private set; }
        /// <summary>Stable medallion and shadow bounds, excluding the ready-state halo.</summary>
        public Rect LayoutBounds
        {
            get
            {
                var rect = rectTransform.rect;
                float radius = Mathf.Min(rect.width, rect.height) * .42f;
                return Rect.MinMaxRect(rect.center.x - radius - 1, rect.center.y - radius - 3,
                    rect.center.x + radius + 1, rect.center.y + radius);
            }
        }
        private bool available = true;
        private float readyFlash, phase;

        public void Present(float remaining, float duration, bool canUse)
        {
            bool cooling = remaining > 0;
            float progress = cooling && duration > 0 ? Mathf.Clamp01(1 - remaining / duration) : 1;
            if (CoolingDown && !cooling && canUse && style) readyFlash = style.sosReadyFlashSeconds;
            bool changed = CoolingDown != cooling || available != canUse || !Mathf.Approximately(progress, RecoveryProgress);
            CoolingDown = cooling; RecoveryProgress = progress; available = canUse;
            if (changed) SetVerticesDirty();
        }

        private void Update()
        {
            if (!available || CoolingDown || !style) return;
            phase += Time.unscaledDeltaTime;
            bool flashing = readyFlash > 0;
            readyFlash = Mathf.Max(0, readyFlash - Time.unscaledDeltaTime);
            if (style.sosBeaconCyclesPerSecond > 0 || style.sosRimCyclesPerSecond > 0 || flashing) SetVerticesDirty();
        }
        protected override void OnDisable() { readyFlash = phase = 0; CoolingDown = false; base.OnDisable(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (!style) return;
            var c = rectTransform.rect.center;
            float r = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * .42f;
            bool lit = available && !CoolingDown;
            float flash = readyFlash / Mathf.Max(.01f, style.sosReadyFlashSeconds);
            float rotation = phase * style.sosRimCyclesPerSecond * 360;
            // Gold spill stays behind the medallion and never covers its lettering.
            if (lit)
            {
                float glow = style.sosReadyGlowOpacity * (.84f + .16f * Mathf.Sin(phase * 2)) + flash * .25f;
                for (int i = 9; i >= 0; i--)
                    Ring(vh, c, r + i * .7f, r + (i + 1) * .7f, 90, -270,
                        Alpha(style.gold, glow * Mathf.Pow(1 - i / 10f, 2) * .3f));
                for (int i = 0; i < 3; i++)
                {
                    float a = rotation + i * 120;
                    Ring(vh, c, r + 1, r + 2.4f, a, a + 42, Alpha(style.sosBeaconLight, .65f * glow));
                    Spark(vh, c + Direction(a + 42) * (r + 2), 2.5f, Alpha(style.cream, glow));
                }
            }
            Disc(vh, c + Vector2.down * 2, r + 1, style.ink);
            Disc(vh, c, r, lit ? style.gold : style.empty);
            Disc(vh, c, r - 2, style.ink);
            Disc(vh, c, r - 6, style.sosCooldownFace);
            Ring(vh, c, r - 5, r - 3, 90, -270, lit ? style.sosBeaconLight : style.empty);
            if (CoolingDown)
            {
                float end = 90 - RecoveryProgress * 360;
                Ring(vh, c, r - 5, r - 2.5f, 90, end, style.sosRecoveryColor);
                if (RecoveryProgress > 0) Disc(vh, c + Direction(end) * (r - 3.8f), 1.8f, style.cream);
            }
            Beacon(vh, c, r, lit);
        }

        private void Beacon(VertexHelper vh, Vector2 c, float r, bool lit)
        {
            Color red = lit ? style.sosRed : Color.Lerp(style.sosCooldownFace, style.sosDisabled, .25f);
            Color dark = Color.Lerp(red, style.ink, .55f);
            // Tapered glass housing and a softly rounded crown.
            const int strips = 22;
            for (int i = 0; i < strips; i++)
            {
                float t = i / (float)strips, next = (i + 1f) / strips;
                float y = Mathf.Lerp(-.4f, .59f, t), ny = Mathf.Lerp(-.4f, .59f, next);
                float w = Mathf.Lerp(.59f, .45f, t), nw = Mathf.Lerp(.59f, .45f, next);
                Color tint = Color.Lerp(dark, red, Mathf.Sin(t * Mathf.PI) * .7f + .3f);
                Quad(vh, c + new Vector2(-w, y) * r, c + new Vector2(w, y) * r,
                    c + new Vector2(nw, ny) * r, c + new Vector2(-nw, ny) * r, tint, tint);
            }
            Ellipse(vh, c + Vector2.up * r * .59f, new Vector2(.45f, .13f) * r, lit ? style.sosHighlight : red);
            Ellipse(vh, c + Vector2.up * r * .625f, new Vector2(.38f, .055f) * r, Alpha(style.cream, lit ? .34f : .07f));
            Quad(vh, c + new Vector2(-.56f, -.35f) * r, c + new Vector2(-.48f, -.35f) * r,
                c + new Vector2(-.37f, .55f) * r, c + new Vector2(-.43f, .55f) * r,
                Alpha(style.sosHighlight, lit ? .6f : .1f), Alpha(style.cream, lit ? .65f : .1f));
            Quad(vh, c + new Vector2(.5f, -.35f) * r, c + new Vector2(.56f, -.35f) * r,
                c + new Vector2(.43f, .55f) * r, c + new Vector2(.39f, .55f) * r,
                Alpha(style.cream, lit ? .3f : .05f), Alpha(style.sosHighlight, lit ? .5f : .1f));
            if (lit)
            {
                // A broad moving reflection suggests a rotating lamp without a hard strobe.
                float turn = phase * style.sosBeaconCyclesPerSecond * Mathf.PI * 2;
                float x = Mathf.Sin(turn) * r * .28f;
                float strength = .25f + .2f * (.5f + .5f * Mathf.Cos(turn));
                Ellipse(vh, c + new Vector2(x, r * .27f), new Vector2(r * .22f, r * .25f), Alpha(style.sosBeaconLight, strength * .35f));
                Quad(vh, c + new Vector2(x, .25f * r), c + new Vector2(.51f * r, .4f * r),
                    c + new Vector2(.53f * r, -.24f * r), c + new Vector2(x, .16f * r),
                    Alpha(style.sosBeaconLight, strength), Alpha(style.sosBeaconLight, .02f));
                Spark(vh, c + new Vector2(x, r * .36f), r * .1f, Alpha(style.cream, strength + .3f));
            }
            // Metal pedestal with brass trim matching the game's gold HUD.
            Ellipse(vh, c + Vector2.down * r * .65f, new Vector2(.62f, .14f) * r, style.ink);
            Quad(vh, c + new Vector2(-.62f, -.65f) * r, c + new Vector2(.62f, -.65f) * r,
                c + new Vector2(.62f, -.39f) * r, c + new Vector2(-.62f, -.39f) * r,
                style.sosBeaconBase, Color.Lerp(style.sosBeaconBase, style.cream, .22f));
            Ellipse(vh, c + Vector2.down * r * .39f, new Vector2(.62f, .085f) * r, Color.Lerp(style.sosBeaconBase, style.cream, .3f));
            Quad(vh, c + new Vector2(-.53f, -.7f) * r, c + new Vector2(.53f, -.7f) * r,
                c + new Vector2(.53f, -.665f) * r, c + new Vector2(-.53f, -.665f) * r,
                lit ? style.gold : style.empty, lit ? style.gold : style.empty);
        }
        private static Color Alpha(Color tint, float opacity) { tint.a *= Mathf.Clamp01(opacity); return tint; }
        private static Vector2 Direction(float angle) => new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
        private static void Disc(VertexHelper vh, Vector2 center, float radius, Color tint) => Ellipse(vh, center, Vector2.one * radius, tint);
        private static void Ellipse(VertexHelper vh, Vector2 center, Vector2 radii, Color tint)
        {
            int n = vh.currentVertCount;
            vh.AddVert(center, tint, Vector2.zero);
            const int steps = 48;
            for (int i = 0; i <= steps; i++) vh.AddVert(center + Vector2.Scale(Direction(i * 360f / steps), radii), tint, Vector2.zero);
            for (int i = 0; i < steps; i++) vh.AddTriangle(n, n + i + 1, n + i + 2);
        }
        private static void Spark(VertexHelper vh, Vector2 center, float size, Color tint)
        {
            Quad(vh, center + Vector2.down * size, center + Vector2.right * size * .45f,
                center + Vector2.up * size, center + Vector2.left * size * .45f, tint, tint);
        }
        private static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color bottom, Color top)
        {
            int n = vh.currentVertCount;
            vh.AddVert(a, bottom, Vector2.zero); vh.AddVert(b, bottom, Vector2.zero);
            vh.AddVert(c, top, Vector2.zero); vh.AddVert(d, top, Vector2.zero);
            vh.AddTriangle(n, n + 1, n + 2); vh.AddTriangle(n, n + 2, n + 3);
        }
        private static void Ring(VertexHelper vh, Vector2 c, float inner, float outer, float from, float to, Color tint)
        {
            if (Mathf.Approximately(from, to)) return;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(to - from) / 5));
            for (int i = 0; i < steps; i++)
            {
                Vector2 u = Direction(Mathf.Lerp(from, to, i / (float)steps));
                Vector2 v = Direction(Mathf.Lerp(from, to, (i + 1f) / steps));
                Quad(vh, c + u * inner, c + u * outer, c + v * outer, c + v * inner, tint, tint);
            }
        }
    }
}
