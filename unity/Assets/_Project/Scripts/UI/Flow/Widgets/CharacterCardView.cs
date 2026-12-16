using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow
{
    /// <summary>04 캐릭터 선택 가운데 카드 하나 (그림 + 이름 + "nP 선택함" 도장).</summary>
    public sealed class CharacterCardView : MonoBehaviour
    {
        public Button button;
        public Graphic frame;
        public Image portrait;
        public TMP_Text nameLabel;
        public RectTransform stamp;
        public TMP_Text stampLabel;
        public float stampAngle = -14f;

        public void SetOwner(int player, bool animate)
        {
            bool picked = player >= 0;
            stamp.gameObject.SetActive(picked);
            if (portrait) portrait.color = picked ? new Color(1f, 1f, 1f, .55f) : Color.white;
            if (!picked) return;
            stampLabel.text = MatchSession.PlayerLabel(player) + "\n선택함";
            if (animate && isActiveAndEnabled) StartCoroutine(UIAnim.Stamp(stamp, stampAngle));
            else stamp.localRotation = Quaternion.Euler(0f, 0f, stampAngle);
        }
    }
}
