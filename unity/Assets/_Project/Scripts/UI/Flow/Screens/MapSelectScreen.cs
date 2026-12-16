using System;
using System.Linq;
using Noddsay.UI.Flow.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow.Screens
{
    public sealed class MapSelectScreen : FlowScreen
    {
        public override FlowScreenId Id => FlowScreenId.MapSelect;
        public Button riverCard, desertCard, backButton, settingsButton, startButton;
        public TMP_Text selectedMapLabel, bestRecordLabel, courseLabel;
        public string mockBestRecord;
        private int selected;
        private bool busy;
        protected override void OnBind()
        {
            riverCard.onClick.AddListener(NextMap);
            desertCard.gameObject.SetActive(false);
            backButton.onClick.AddListener(()=>Flow.Go(FlowScreenId.CharacterSelect));
            settingsButton.gameObject.SetActive(false);
            var countCaption=bestRecordLabel.transform.parent.Find("BestCaption")?.GetComponent<TMP_Text>();
            if(countCaption) countCaption.text="전체 맵";
            var courseCaption=courseLabel.transform.parent.Find("CourseCaption")?.GetComponent<TMP_Text>();
            if(courseCaption) courseCaption.text="맵 변경";
            selectedMapLabel.richText=false; selectedMapLabel.enableAutoSizing=true;
            selectedMapLabel.fontSizeMin=14; selectedMapLabel.fontSizeMax=30;
            selectedMapLabel.overflowMode=TextOverflowModes.Ellipsis;
            courseLabel.fontSize=18; courseLabel.overflowMode=TextOverflowModes.Ellipsis;
            startButton.onClick.AddListener(Prepare);
        }
        public override void OnEnter()
        {
            busy=false;
            if(Flow.useServerAuth)
                selected=Math.Max(0,Array.FindIndex(Flow.Content.Maps?.maps ?? Array.Empty<Noddsay.Networking.Dtos.GameMap>(),m=>m.mapId==Flow.Match.mapId));
            Refresh();
        }
        private void NextMap()
        {
            if(busy) return;
            if(Flow.useServerAuth && Flow.Content.Maps?.maps.Length>0) selected=(selected+1)%Flow.Content.Maps.maps.Length;
            Refresh();
        }
        private void Refresh()
        {
            var maps=Flow.Content?.Maps?.maps;
            bool available=!Flow.useServerAuth || maps?.Length>0;
            bestRecordLabel.text=(Flow.useServerAuth ? maps?.Length ?? 0 : 1)+"개";
            startButton.interactable=available && !busy;
            riverCard.interactable=available && !busy;
            if(!available)
            {
                Flow.Match.mapId=null; selectedMapLabel.text="등록된 맵이 없어요";
                courseLabel.text="돌아가서 다시 불러오기"; return;
            }
            if(Flow.useServerAuth)
            {
                selected=Math.Min(selected,maps.Length-1); var map=maps[selected];
                Flow.Match.mapId=map.mapId; Flow.Match.mapName=map.name;
                selectedMapLabel.text=map.name+" ("+(selected+1)+"/"+maps.Length+")";
                courseLabel.text="카드를 눌러 선택";
                var title=riverCard.GetComponentsInChildren<TMP_Text>().FirstOrDefault(t=>t.name=="Title" || t.name=="Name");
                if(title) { title.richText=false; title.enableAutoSizing=true; title.fontSizeMin=18; title.fontSizeMax=32; title.overflowMode=TextOverflowModes.Ellipsis; title.text=map.name; }
            }
            else { Flow.Match.mapId="river"; Flow.Match.mapName="강"; selectedMapLabel.text="강 · 화면 미리보기"; courseLabel.text="업적은 저장되지 않아요."; }
        }
        private async void Prepare()
        {
            if(busy || !startButton.interactable) return;
            var token=ScreenToken; busy=true; Refresh();
            try
            {
                await Flow.PrepareAsync(token);
                if(IsCurrent(token)) Flow.Go(FlowScreenId.MotionCheck);
            }
            catch(OperationCanceledException) { }
            catch(Exception e) { if(IsCurrent(token)) Flow.Toast(ServerAuthService.Describe(e)); }
            finally { if(IsCurrent(token)) { busy=false; Refresh(); } }
        }
    }
}
