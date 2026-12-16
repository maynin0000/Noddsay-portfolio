using System;
using System.Linq;
using System.Threading;
using Noddsay.Core;
using Noddsay.Entry;
using Noddsay.Networking;
using Noddsay.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Noddsay.Character
{
    [Serializable]
    public sealed class CharacterOption
    {
        public string id, displayName;
        public Sprite front, back;
    }

    public sealed class CharacterSelectView : MonoBehaviour
    {
        public string entryScene = "StartScreen_River", nextScene = "03_MapSelect";
        public CharacterOption[] options;
        public CharacterCard[] cards;
        public Image[] seats = new Image[4];
        public TextMeshProUGUI[] seatNames = new TextMeshProUGUI[4];
        public GameObject[] pickingBadges = new GameObject[4];
        public Button[] repickButtons = new Button[4];
        public TextMeshProUGUI teamBadge, statusText;
        private readonly int[] picks = { -1, -1, -1, -1 };
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private int turn;
        private bool loaded;

        private void Awake()
        {
            ExpandLegacySeats();
            foreach (var text in GetComponentsInChildren<TextMeshProUGUI>(true)) if(text.name=="Subtitle") text.text="1P부터 4P까지 차례대로 골라 주세요";
            for (int i=0;i<cards.Length;i++)
            {
                int index=i; cards[i].Show(options[i]); cards[i].button.onClick.AddListener(()=>Pick(index));
            }
            for (int i=0;i<4;i++) { int slot=i; repickButtons[i].onClick.AddListener(()=>Repick(slot)); }
        }
        private async void Start()
        {
            if (AppSession.Auth?.CurrentUser == null) { Back(); return; }
            teamBadge.text = (AppSession.Auth.CurrentUser.displayName)+" · 내 계정";
            statusText.text="캐릭터와 맵 정보를 불러오는 중…"; Refresh();
            try
            {
                if (AppSession.LocalGame.Phase != LocalPlayPhase.Selection) AppSession.LocalGame.BackToSelection();
                await AppSession.LocalGame.LoadAsync(lifetime.Token);
                if (!this) return;
                for(int p=0;p<4;p++)
                {
                    int index=IndexOf(MatchSetup.Characters[p]);
                    picks[p]=index>=0 && Available(index) && !picks.Take(p).Contains(index) ? index : -1;
                }
                loaded=true; turn=Array.FindIndex(picks,v=>v<0); statusText.text="1P부터 4P까지 캐릭터를 골라 주세요.";
                Refresh();
            }
            catch(Exception e) { if (this) statusText.text=e is ApiException api ? "콘텐츠를 불러오지 못했어요 ("+api.Error?.code+"). 홈으로 돌아가 다시 시도해 주세요." : "서버 연결을 확인한 뒤 홈으로 돌아가 다시 시도해 주세요."; }
        }
        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Back();
        }
        private bool Available(int index) => AppSession.LocalGame.Characters?.characters.Any(c=>c.characterId==options[index].id && c.assetKey==options[index].id && c.active && c.unlocked) == true;
        public void Pick(int index)
        {
            if (!loaded || index<0 || index>=options.Length || !Available(index)) return;
            if (turn<0) { statusText.text="자리 위의 ‘다시 고르기’를 눌러 바꿀 수 있어요.";return; }
            if (picks.Where((_,p)=>p!=turn).Contains(index)) return;
            picks[turn]=index; turn=Array.FindIndex(picks,p=>p<0); statusText.text="";Refresh();
        }
        public void Repick(int player) { if (!loaded || player<0 || player>3) return;turn=player;Refresh(); }
        public void Next()
        {
            if (!loaded || picks.Any(p=>p<0)) { statusText.text="1P~4P 모두 캐릭터를 골라 주세요.";return; }
            for(int p=0;p<4;p++) MatchSetup.Characters[p]=options[picks[p]].id;
            LocalGameApiBridge.GetOrCreate().OpenMapSelection();
            gameObject.SetActive(false);
        }
        public void Back()
        {
            EntryFlow.OpenOnLoad=EntryScreen.TeamName;SceneManager.LoadScene(entryScene);
        }
        private void Refresh()
        {
            for(int i=0;i<cards.Length;i++)
            {
                int owner=Array.IndexOf(picks,i)+1;
                bool unlocked=loaded && Available(i);
                cards[i].SetOwner(owner,unlocked && (turn>=0 ? !picks.Where((_,p)=>p!=turn).Contains(i) : owner==0));
                if (!unlocked) cards[i].ownerLabel.text=loaded ? "잠김 / 사용 불가" : "불러오는 중";
            }
            for(int p=0;p<4;p++)
            {
                bool chosen=picks[p]>=0;
                seats[p].sprite=chosen ? options[picks[p]].back : null;
                seats[p].color=chosen ? Color.white : new Color(1,1,1,.25f);
                seatNames[p].text=(p+1)+"P · "+(chosen ? options[picks[p]].displayName : "?");
                pickingBadges[p].SetActive(loaded && turn==p);repickButtons[p].gameObject.SetActive(loaded && turn!=p && chosen);
            }
        }
        // Upgrade checked-in two-seat scenes at runtime; rebuilding the scene is optional.
        private void ExpandLegacySeats()
        {
            int previous=seats.Length;
            if(previous>=4) return;
            Array.Resize(ref seats,4);Array.Resize(ref seatNames,4);Array.Resize(ref pickingBadges,4);Array.Resize(ref repickButtons,4);
            for(int p=previous;p<4;p++)
            {
                var root=Instantiate(seats[0].transform.parent.gameObject,seats[0].transform.parent.parent);
                root.name=(p+1)+"P Seat";seats[p]=root.transform.Find("Figure").GetComponent<Image>();
                seatNames[p]=Instantiate(seatNames[0],seatNames[0].transform.parent);
                pickingBadges[p]=Instantiate(pickingBadges[0],pickingBadges[0].transform.parent);
                repickButtons[p]=Instantiate(repickButtons[0],repickButtons[0].transform.parent);
                repickButtons[p].onClick=new Button.ButtonClickedEvent();
            }
            for(int p=0;p<4;p++)
            {
                float x=-420+280*p;
                SetX((RectTransform)seats[p].transform.parent,x);SetX(seatNames[p].rectTransform,x);
                SetX((RectTransform)pickingBadges[p].transform,x);SetX((RectTransform)repickButtons[p].transform,x);
            }
            var panel=seats[0].transform.parent.parent;
            var hull=panel.Find("Hull") as RectTransform;
            if(hull) { hull.sizeDelta=new Vector2(1240,hull.sizeDelta.y); foreach(Transform chip in hull) chip.gameObject.SetActive(false); }
        }
        private static void SetX(RectTransform rt,float x) { var p=rt.anchoredPosition;p.x=x;rt.anchoredPosition=p; }
        private int IndexOf(string id) => string.IsNullOrEmpty(id) ? -1 : Array.FindIndex(options,o=>o.id==id);
        private void OnDestroy() { lifetime.Cancel();lifetime.Dispose(); }
    }
}
