using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow
{
    /// <summary>04 캐릭터 선택 양옆 플레이어 자리(1P~4P). 누르면 그 사람이 다시 골라요.</summary>
    public sealed class PlayerSlotView : MonoBehaviour
    {
        public Button button;
        public Graphic frame;
        public TMP_Text playerLabel;
        public GameObject turnBadge;
        public Image portrait;
        public TMP_Text nameLabel;
        public TMP_Text hintLabel;

        public void Set(int player, int character, Sprite sprite, string characterName, bool isTurn, Color teamColor)
        {
            playerLabel.text = MatchSession.PlayerLabel(player);
            turnBadge.SetActive(isTurn);
            bool picked = character >= 0;
            portrait.gameObject.SetActive(picked);
            if (picked) portrait.sprite = sprite;
            nameLabel.text = picked ? characterName : (isTurn ? "고르는 중…" : "기다리는 중");
            hintLabel.text = picked ? "다시 고르려면 누르기" : "";
            frame.color = isTurn ? teamColor : new Color(1f, 1f, 1f, .92f);
            playerLabel.color = isTurn ? Color.white : teamColor;
        }
    }
}
