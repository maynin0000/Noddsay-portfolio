using System;
using System.Linq;
using Noddsay.Networking.Dtos;
using Noddsay.UI.Flow.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow.Screens
{
    /// <summary>
    /// 04 / 04-1 캐릭터 선택 (8종, 4×2). 1P → 2P → 3P → 4P 차례로 고르고, 고른 카드에 "nP 선택함" 도장이 쾅.
    /// 왼쪽 1P·2P = 1팀, 오른쪽 3P·4P = 2팀. 네 명이 모두 고르면 맵 선택하기가 켜져요.
    /// </summary>
    public sealed class CharacterSelectScreen : FlowScreen
    {
        public override FlowScreenId Id => FlowScreenId.CharacterSelect;

        public PlayerSlotView[] slots = new PlayerSlotView[4];
        public CharacterCardView[] cards = new CharacterCardView[MatchSession.CharacterCount];
        public Sprite[] characterSprites = new Sprite[MatchSession.CharacterCount];
        public string[] characterNames = { "캐릭터 1", "캐릭터 2", "캐릭터 3", "캐릭터 4", "캐릭터 5", "캐릭터 6", "캐릭터 7", "캐릭터 8" };
        public TMP_Text turnLabel;
        public Button mapButton;
        public TMP_Text mapButtonLabel;
        public Color team1Color = new Color(.16f, .45f, .82f);
        public Color team2Color = new Color(.9f, .42f, .13f);

        public string[] characterAssetKeys = { "wing_band", "ribbon", "rope_knot", "shell_band", "wave_band", "sun_medallion" };
        private int turn;
        private bool loaded, loading;
        private string loadError;
        private GameCharacter Character(int index) => index<characterAssetKeys.Length ? Flow.Content?.Characters?.characters.FirstOrDefault(c=>c.assetKey==characterAssetKeys[index] && c.active) : null;
        private bool Available(int index) => loaded && index>=0 && index<cards.Length && index<characterSprites.Length && characterSprites[index] && (!Flow.useServerAuth || Character(index)?.unlocked==true);

        protected override void OnBind()
        {
            for (int i = 0; i < cards.Length; i++)
            {
                int c = i;
                cards[i].button.onClick.AddListener(() => Pick(c));
                if (characterSprites != null && i < characterSprites.Length && characterSprites[i]) cards[i].portrait.sprite = characterSprites[i];
                cards[i].nameLabel.text = characterNames[i];
                cards[i].nameLabel.richText=false;
                cards[i].nameLabel.enableAutoSizing=true;
                cards[i].nameLabel.fontSizeMin=16;
                cards[i].nameLabel.fontSizeMax=24;
                cards[i].nameLabel.overflowMode=TextOverflowModes.Ellipsis;
            }
            for (int i = 0; i < slots.Length; i++)
            {
                int p = i;
                slots[i].button.onClick.AddListener(() => Repick(p));
            }
            mapButton.onClick.AddListener(() => { if(!loaded) Load(); else Flow.Go(FlowScreenId.MapSelect); });
        }

        public override void OnEnter() { Load(); }
        private async void Load()
        {
            if(loading) return;
            var token=ScreenToken; loading=true; loaded=false; loadError=null; Refresh(-1);
            try
            {
                if(Flow.useServerAuth)
                {
                    if(Flow.Content.Phase!=Noddsay.Networking.LocalPlayPhase.Selection) Flow.Content.BackToSelection();
                    await Flow.Content.LoadAsync(token);
                }
                if(!IsCurrent(token)) return;
                loaded=true;
                for(int p=0;p<4;p++)
                {
                    int pick=Flow.Match.picks[p];
                    if(!Available(pick) || (Flow.useServerAuth && Flow.Match.characterIds[p]!=Character(pick)?.characterId))
                    { Flow.Match.picks[p]=-1; Flow.Match.characterIds[p]=null; }
                }
                for(int i=0;i<cards.Length;i++)
                    if(Flow.useServerAuth && Character(i)!=null) characterNames[i]=Character(i).name;
                turn=NextEmpty(0);
            }
            catch(OperationCanceledException) { }
            catch(Exception e) { if(IsCurrent(token)) loadError=ServerAuthService.Describe(e); }
            finally { if(IsCurrent(token)) { loading=false; Refresh(-1); } }
        }

        public override void OnExit() { loading=false; }

        private int NextEmpty(int from)
        {
            var picks = Flow.Match.picks;
            for (int k = 0; k < picks.Length; k++)
            {
                int p = (from + k) % picks.Length;
                if (picks[p] < 0) return p;
            }
            return -1;
        }

        private void Pick(int character)
        {
            if(!Available(character)) return;
            var match = Flow.Match;
            int owner = match.OwnerOf(character);
            if (owner >= 0)
            {
                Flow.Toast(MatchSession.PlayerLabel(owner) + "가 이미 고른 캐릭터예요.");
                return;
            }
            if (turn < 0)
            {
                Flow.Toast("모두 골랐어요. 바꾸려면 왼쪽·오른쪽 자리를 눌러요.");
                return;
            }
            match.picks[turn] = character;
            match.characterIds[turn] = Flow.useServerAuth ? Character(character).characterId : characterAssetKeys[character];
            turn = NextEmpty(turn + 1);
            Refresh(character);
        }

        private void Repick(int player)
        {
            if(!loaded) return;
            Flow.Match.picks[player] = -1;
            Flow.Match.characterIds[player] = null;
            turn = player;
            Refresh(-1);
        }

        private void Refresh(int stampedNow)
        {
            var match = Flow.Match;
            for (int c = 0; c < cards.Length; c++)
            {
                cards[c].SetOwner(match.OwnerOf(c), c == stampedNow);
                cards[c].button.interactable=Available(c);
                var definition=Flow.useServerAuth ? Character(c) : null;
                cards[c].nameLabel.text=characterNames[c];
                var hint=cards[c].transform.Find("No")?.GetComponent<TMP_Text>();
                if(hint)
                {
                    hint.richText=false; hint.fontSize=12; hint.overflowMode=TextOverflowModes.Ellipsis;
                    hint.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,48);
                    hint.text=loaded && !Available(c) ? "잠김\n"+(definition?.unlockCondition?.name ?? "선택할 수 없는 캐릭터") : "No."+(c+1);
                }
            }
            for (int p = 0; p < slots.Length; p++)
            {
                int ch = match.picks[p];
                slots[p].Set(p, ch, ch >= 0 ? characterSprites[ch] : null, ch >= 0 ? characterNames[ch] : "", p == turn,
                    MatchSession.TeamOf(p) == 0 ? team1Color : team2Color);
            }
            int count = match.PickedCount;
            bool ready = loaded && count == MatchSession.PlayerCount;
            mapButton.interactable = ready || (!loaded && !loading);
            mapButtonLabel.text = !loaded ? (loading ? "불러오는 중…" : "다시 불러오기") : ready ? "맵 선택하기" : "맵 선택하기 (" + count + "/4명 선택)";
            turnLabel.text = !loaded ? (loadError ?? "캐릭터·맵·업적을 불러오는 중…") : turn >= 0
                ? MatchSession.PlayerLabel(turn) + " 차례예요 · 캐릭터를 눌러 주세요"
                : "모두 골랐어요! 맵을 선택해요";
        }
    }
}
