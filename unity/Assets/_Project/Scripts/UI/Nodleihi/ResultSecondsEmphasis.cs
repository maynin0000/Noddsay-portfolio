using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Colours the gap to beat without enabling rich-text parsing on player-provided team names.</summary>
    [RequireComponent(typeof(TMP_Text))]
    public sealed class ResultSecondsEmphasis : MonoBehaviour
    {
        private TMP_Text label;
        private string previous;
        private MatchCollection ranges;
        private void OnEnable()
        {
            label = GetComponent<TMP_Text>(); previous = null;
            label.OnPreRenderText += Emphasize;
        }
        private void OnDisable() { if (label) label.OnPreRenderText -= Emphasize; }
        private void Emphasize(TMP_TextInfo info)
        {
            if (previous != label.text) { previous = label.text; ranges = Regex.Matches(previous, @"\d+(?:\.\d+)?초!?"); }
            if (ranges == null) return;
            foreach (Match range in ranges)
                for (int index = 0; index < info.characterCount; index++)
                {
                    var character = info.characterInfo[index];
                    if (!character.isVisible || character.index < range.Index || character.index >= range.Index + range.Length) continue;
                    var colors = info.meshInfo[character.materialReferenceIndex].colors32;
                    for (int corner = 0; corner < 4; corner++) colors[character.vertexIndex + corner] = new Color32(255, 220, 72, 255);
                }
        }
    }
}
