using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>A striped player chip with a short unscaled drop, impact and settle.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CharacterPlayerToken : MaskableGraphic
    {
        [Range(0, 3)] public int player;
        public TMP_Text label;
        private Vector2 restingPosition;
        private float age = 1;
        private bool captured;
        private int lastOwner = -1;
        public bool IsSettled => age >= .38f;
        public static Color PlayerColor(int index) => NodleihiUi.Hex(new[] { "2689DE", "19AFA3", "EF6570", "E9A62A" }[Mathf.Clamp(index, 0, 3)]);

        public void ShowOwner(int owner, bool animate)
        {
            if (owner < 0) { lastOwner = -1; RestorePose(); gameObject.SetActive(false); return; }
            bool changed = lastOwner != owner;
            player = owner; lastOwner = owner;
            if (!captured) { restingPosition = rectTransform.anchoredPosition; captured = true; }
            gameObject.SetActive(true);
            if (label)
            {
                label.text = (owner + 1) + "P";
                CenterLabel();
            }
            SetVerticesDirty();
            if (changed) { age = animate && Application.isPlaying ? 0 : 1; ApplyPose(); }
        }
        private void CenterLabel()
        {
            // Font ascenders and side bearings differ between 1P, 2P, 3P and 4P.
            // Centre the visible glyph bounds, not the font's line box.
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,.5f);
            rect.anchoredPosition = Vector2.zero;
            label.ForceMeshUpdate();
            rect.anchoredPosition = -(Vector2)label.textBounds.center;
        }
        private void Update() => Tick(Time.unscaledDeltaTime);
        public void Tick(float seconds) { if (age < .38f) { age += Mathf.Max(0, seconds); ApplyPose(); } }
        private void ApplyPose()
        {
            if (!captured) return;
            float y = 0, sx = 1, sy = 1, angle = 0;
            if (age < .16f)
            {
                float t = Mathf.Clamp01(age / .16f);
                y = 64 * (1 - t * t); sx = sy = Mathf.Lerp(1.28f, 1, t); angle = -16 * (1 - t);
            }
            else if (age < .38f)
            {
                float t = (age - .16f) / .22f;
                float bounce = Mathf.Sin(t * Mathf.PI * 2) * (1 - t);
                sx = 1 + bounce * .13f; sy = 1 - bounce * .12f;
                y = Mathf.Max(0, -bounce) * 9;
            }
            rectTransform.anchoredPosition = restingPosition + Vector2.up * y;
            rectTransform.localScale = new Vector3(sx, sy, 1);
            rectTransform.localRotation = Quaternion.Euler(0, 0, angle);
        }
        private void RestorePose()
        {
            if (!captured) return;
            rectTransform.anchoredPosition = restingPosition;
            rectTransform.localScale = Vector3.one; rectTransform.localRotation = Quaternion.identity; age = 1;
        }
        protected override void OnDisable() { RestorePose(); base.OnDisable(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = GetPixelAdjustedRect();
            Vector2 c = r.center; float radius = Mathf.Min(r.width, r.height) * .48f;
            Color ink = NodleihiUi.Navy, hue = PlayerColor(player);
            Ring(vh, c + new Vector2(0, -3), 0, radius, new Color(.05f, .12f, .2f, .2f));
            Ring(vh, c, 0, radius, ink);
            Ring(vh, c, 0, radius * .95f, Color.Lerp(hue, Color.white, .58f));
            Ring(vh, c, radius * .72f, radius * .89f, hue, true);
            Ring(vh, c, 0, radius * .73f, Color.white);
            Ring(vh, c, 0, radius * .67f, hue);
            Ring(vh, c + Vector2.up * radius * .25f, 0, radius * .37f, new Color(1, 1, 1, .12f));
        }
        private static void Ring(VertexHelper vh, Vector2 c, float inner, float outer, Color tint, bool stripes = false)
        {
            const int n = 96;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n, b = (i + 1) * Mathf.PI * 2 / n;
                var ca = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); var cb = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
                Color shade = stripes && i % 12 < 4 ? new Color(1, 1, .96f) : tint;
                int start = vh.currentVertCount;
                foreach (var p in new[] { c + ca * inner, c + ca * outer, c + cb * outer, c + cb * inner })
                { var v = UIVertex.simpleVert; v.position = p; v.color = shade; vh.AddVert(v); }
                vh.AddTriangle(start, start + 1, start + 2); vh.AddTriangle(start, start + 2, start + 3);
            }
        }
    }
}
