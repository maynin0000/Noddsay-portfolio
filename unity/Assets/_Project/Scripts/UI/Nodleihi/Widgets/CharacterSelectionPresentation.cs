using Noddsay.Nodleihi.MapSelection;
using Noddsay.Nodleihi.Characters;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Presentation only; the existing selection session owns all picks and turn transitions.</summary>
    public sealed class CharacterSelectionPresentation : MonoBehaviour
    {
        public CharacterPlayerToken[] tokens = new CharacterPlayerToken[8];
        public TMP_Text[] names = new TMP_Text[4];
        public GameObject[] emptySeats = new GameObject[4];
        public CharacterSelectionHalo[] halos = new CharacterSelectionHalo[4];
        public Graphic[] groundShadows = new Graphic[4];
        public NodleihiCharacterPreview[] models = new NodleihiCharacterPreview[4];
        public Image[] portraits = new Image[8];
        public MapButtonFeedback[] thumbnailFeedback = new MapButtonFeedback[8];
        public Material selectedThumbnailMaterial;
        public CharacterTeamHeader[] teamHeaders = new CharacterTeamHeader[2];
        public TMP_Text hint;
        private bool refreshed;
        private void OnEnable() => refreshed = false;
        public void Refresh(NodleihiFlow flow, int editingPlayer)
        {
            var session = flow.Session;
            foreach (var header in teamHeaders) header.Bind(flow.Match);
            for (int c = 0; c < tokens.Length; c++)
            {
                int owner = session.Owner(c);
                tokens[c].ShowOwner(owner, refreshed);
                var material = owner >= 0 ? selectedThumbnailMaterial : null;
                portraits[c].material = material;
                var feedback = thumbnailFeedback[c];
                feedback.normalMaterial = feedback.disabledMaterial = material;
                feedback.face.material = material;
                var status = tokens[c].transform.parent.Find("Owner").GetComponent<TMP_Text>();
                status.gameObject.SetActive(owner < 0 && !string.IsNullOrEmpty(status.text));
            }
            for (int p = 0; p < 4; p++)
            {
                int c = flow.CharacterPreviewForPlayer(p);
                names[p].text = c >= 0 ? flow.characters[c].displayName : "";
                emptySeats[p].SetActive(c < 0);
                halos[p].gameObject.SetActive(false);
                var shadow=groundShadows[p]; shadow.gameObject.SetActive(c>=0);
                if(c>=0)
                {
                    var viewport=models[p].viewport.rectTransform;var rect=viewport.rect;var point=models[p].GroundViewportPoint;
                    Vector3 local=shadow.transform.parent.InverseTransformPoint(viewport.TransformPoint(new Vector3(rect.xMin+point.x*rect.width,rect.yMin+point.y*rect.height)));
                    shadow.rectTransform.anchorMin=shadow.rectTransform.anchorMax=shadow.rectTransform.pivot=new Vector2(.5f,.5f);
                    shadow.rectTransform.anchoredPosition=new Vector2(local.x,local.y-2);
                }
            }
            hint.text = editingPlayer >= 0 ? (editingPlayer + 1) + "P 캐릭터를 골라 주세요" : session.Count == 4 ? "모두 준비됐어요!" : "썸네일을 다시 누르면 선택이 해제돼요";
            refreshed = true;
        }
    }
}
