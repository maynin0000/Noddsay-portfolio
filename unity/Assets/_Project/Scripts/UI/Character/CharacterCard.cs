using Noddsay.StartScreen;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Character
{
    // One selectable character card; the view tells it who owns it.
    public sealed class CharacterCard : MonoBehaviour
    {
        public Button button;
        public RoundedPanel edge;
        public Image portrait;
        public TextMeshProUGUI nameLabel;
        public TextMeshProUGUI ownerLabel;
        public RoundedPanel ownerChip;

        private static readonly Color Taken = new Color(.035f, .105f, .18f);
        private static readonly Color Free = new Color(.68f, .72f, .74f);

        public void Show(CharacterOption option)
        {
            portrait.sprite = option.front;
            nameLabel.text = option.displayName;
        }

        // owner: 0 = free, 1 = 1P, 2 = 2P. Cards the other player owns cannot be picked.
        public void SetOwner(int owner, bool pickable)
        {
            edge.color = edge.bottomColor = owner == 0 ? Free : Taken;
            edge.SetAllDirty();
            ownerChip.gameObject.SetActive(owner != 0);
            ownerLabel.text = owner == 0 ? "선택 가능" : owner + "P";
            ownerLabel.color = owner == 0 ? new Color(.25f, .31f, .36f) : Color.white;
            ownerLabel.rectTransform.SetAsLastSibling();
            button.interactable = pickable;
        }
    }
}
