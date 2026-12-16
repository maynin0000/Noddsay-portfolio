using System.Globalization;
using TMPro;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Displays a supplied placing; race state and viewport ownership stay with the caller.</summary>
    [DisallowMultipleComponent]
    public sealed class RaceRankView : MonoBehaviour
    {
        [SerializeField] private TMP_Text label;
        [SerializeField] private RaceRankStyle style;
        [SerializeField] private RaceRankSparkles sparkles;
        [SerializeField] private bool alignRight;
        [SerializeField, Min(1)] private int previewRank = 1;
        private int rank;
        private int digitCount;

        public int Rank => rank;
        public TMP_Text Label => label;

        private void OnEnable()
        {
            if (!label || !style) return;
            label.OnPreRenderText += PrepareText;
            SetRank(rank > 0 ? rank : previewRank, true);
        }

        private void OnDisable()
        {
            if (label) label.OnPreRenderText -= PrepareText;
            if (sparkles) sparkles.SetPresentation(style, false);
        }

        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        }

        public void SetRank(int placing) => SetRank(placing, false);

        private void SetRank(int placing, bool refresh)
        {
            placing = Mathf.Max(1, placing);
            if (!label || !style || (!refresh && rank == placing)) return;
            rank = placing;
            label.font = style.font;
            label.fontSharedMaterial = style.material;
            label.fontSize = style.numberSize * (placing == 2 ? style.secondPlaceNumberScale : 1f);
            label.fontStyle = FontStyles.Italic;
            label.alignment = alignRight ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft;
            label.color = Color.white;
            label.enableVertexGradient = true;
            label.colorGradient = new VertexGradient(style.topColour, style.topColour, style.bottomColour, style.bottomColour);
            label.richText = true;
            label.raycastTarget = false;
            label.extraPadding = true;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            string suffix = placing % 100 >= 11 && placing % 100 <= 13 ? "th"
                : placing % 10 == 1 ? "st" : placing % 10 == 2 ? "nd" : placing % 10 == 3 ? "rd" : "th";
            string digits = placing.ToString(CultureInfo.InvariantCulture);
            digitCount = digits.Length;
            label.text = digits + "<space=" + style.suffixSpacingEm.ToString("0.###", CultureInfo.InvariantCulture) + "em><size="
                + (style.numberSize * style.suffixScale).ToString("0.###", CultureInfo.InvariantCulture) + ">" + suffix + "</size>";
            label.ForceMeshUpdate();
            if (sparkles) sparkles.SetPresentation(style, rank == 1);
        }

        private void LateUpdate()
        {
            // Only first place uploads colours each frame. No strings, materials or mesh copies are allocated here.
            if (rank != 1 || !label || !style || !label.isActiveAndEnabled) return;
            ColourText(label.textInfo);
            label.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
            if (sparkles)
            {
                sparkles.SetPresentation(style, true);
                sparkles.SetTime(Time.unscaledTime);
            }
        }

        private void PrepareText(TMP_TextInfo info)
        {
            // TMP regenerates the source vertices before this callback. Align actual glyph bottoms,
            // excluding atlas padding, rather than scaling a fixed baseline offset with the font size.
            float numberBottom = float.PositiveInfinity, suffixBottom = float.PositiveInfinity;
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible) continue;
                var metrics = ch.textElement.glyph.metrics;
                float bottom = ch.baseLine + (metrics.horizontalBearingY - metrics.height) * ch.scale;
                if (i < digitCount) numberBottom = Mathf.Min(numberBottom, bottom);
                else suffixBottom = Mathf.Min(suffixBottom, bottom);
            }
            if (!float.IsInfinity(numberBottom))
            {
                float targetBottom = label.rectTransform.rect.yMin + label.margin.w + style.bottomInset;
                for (int i = 0; i < info.characterCount; i++)
                {
                    var ch = info.characterInfo[i];
                    if (!ch.isVisible) continue;
                    float offset = targetBottom - (i < digitCount ? numberBottom : suffixBottom);
                    var vertices = info.meshInfo[ch.materialReferenceIndex].vertices;
                    for (int corner = 0; corner < 4; corner++) vertices[ch.vertexIndex + corner].y += offset;
                }
            }
            if (sparkles) sparkles.SetText(info);
            ColourText(info);
        }

        private void ColourText(TMP_TextInfo info)
        {
            if (!style || info.characterCount == 0) return;
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible) continue;
                var vertices = info.meshInfo[ch.materialReferenceIndex].vertices;
                for (int corner = 0; corner < 4; corner++)
                {
                    var vertex = vertices[ch.vertexIndex + corner];
                    left = Mathf.Min(left, vertex.x); right = Mathf.Max(right, vertex.x);
                    bottom = Mathf.Min(bottom, vertex.y); top = Mathf.Max(top, vertex.y);
                }
            }
            float phase = Time.unscaledTime * style.cyclesPerSecond;
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible) continue;
                var mesh = info.meshInfo[ch.materialReferenceIndex];
                for (int corner = 0; corner < 4; corner++)
                {
                    int index = ch.vertexIndex + corner;
                    var vertex = mesh.vertices[index];
                    float y = Mathf.InverseLerp(bottom, top, vertex.y);
                    Color colour = Color.Lerp(style.bottomColour, style.topColour, y);
                    if (rank == 1)
                    {
                        float x = Mathf.InverseLerp(left, right, vertex.x);
                        float sweep = Mathf.Repeat(x + y * style.diagonal - phase, 1f);
                        float band = 1f - Mathf.SmoothStep(0f, style.shimmerWidth, Mathf.Abs(sweep - .5f) * 2f);
                        colour = Color.Lerp(colour, style.iridescence.Evaluate(sweep), band * style.iridescenceStrength);
                    }
                    mesh.colors32[index] = colour;
                }
            }
        }

#if UNITY_EDITOR
        /// <summary>Authoring only: persists explicit bindings and an editable preview in the screen prefab.</summary>
        public void Configure(TMP_Text text, RaceRankStyle presentation, bool rightAligned, int initialRank, RaceRankSparkles effect)
        {
            if (label) label.OnPreRenderText -= PrepareText;
            label = text; style = presentation; alignRight = rightAligned; previewRank = initialRank; sparkles = effect;
            if (isActiveAndEnabled && label) label.OnPreRenderText += PrepareText;
            SetRank(previewRank, true);
        }
#endif
    }
}
