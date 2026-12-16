using Noddsay.UI.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    public sealed class CharacterTeamHeader : MonoBehaviour
    {
        public int team;
        public TMP_Text label;
        public Button editButton;
        public TMP_InputField input;
        private MatchSession match;
        public bool IsEditing { get; private set; }

        private void Awake()
        {
            editButton.onClick.AddListener(BeginEdit);
            input.onEndEdit.AddListener(EndEdit);
        }
        public void Bind(MatchSession session)
        {
            match = session;
            if (!IsEditing) RefreshLabel();
        }
        public void BeginEdit()
        {
            if (match == null || IsEditing) return;
            IsEditing = true;
            input.SetTextWithoutNotify(match.GetTeamName(team));
            label.gameObject.SetActive(false); editButton.gameObject.SetActive(false);
            input.gameObject.SetActive(true); input.Select(); input.ActivateInputField();
        }
        private void EndEdit(string value)
        {
            if (!IsEditing) return;
            IsEditing = false;
            if (!input.wasCanceled) match.SetTeamName(team, value);
            input.gameObject.SetActive(false);
            RefreshLabel();
        }
        private void RefreshLabel()
        {
            label.text = match.GetTeamName(team);
            label.gameObject.SetActive(true); editButton.gameObject.SetActive(true);
            LayoutTitle();
        }
        public void LayoutTitle()
        {
            float width = Mathf.Clamp(label.preferredWidth + 4, 90, 290);
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(-22, 0); rect.sizeDelta = new Vector2(width, 42);
            rect = (RectTransform)editButton.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(width / 2 + 2, 0); rect.sizeDelta = new Vector2(36, 36);
            label.ForceMeshUpdate(true);
            var icon = editButton.GetComponentInChildren<CharacterTeamEditIcon>();
            if (icon && label.textBounds.size.y > 0)
            {
                var iconRect = icon.rectTransform;
                iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(.5f,.5f);
                iconRect.anchoredPosition = Vector2.zero;
                // Match the visible badge diameter to the visible letters; retain the 36px hit area.
                iconRect.sizeDelta = Vector2.one*Mathf.Clamp(label.textBounds.size.y/.92f,20,32);
                float textY = transform.InverseTransformPoint(label.transform.TransformPoint(label.textBounds.center)).y;
                float iconY = transform.InverseTransformPoint(icon.transform.TransformPoint(icon.VisualCenter)).y;
                rect.anchoredPosition += Vector2.up*(textY-iconY);
            }
        }
        private void OnDisable() { if (IsEditing) EndEdit(input.text); }
        private void OnDestroy()
        {
            if (editButton) editButton.onClick.RemoveListener(BeginEdit);
            if (input) input.onEndEdit.RemoveListener(EndEdit);
        }
    }
}
