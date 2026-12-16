using System;
using System.IO;
using System.Linq;
using Noddsay.UI.Flow.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow.Screens
{
    /// <summary>
    /// 08 결과: 우승팀 · 순위 · 케미 한마디 · 게임 중 사진.
    /// 사진은 이 화면에서만 받을 수 있고, 화면을 나가면 메모리에서 지워져요.
    /// 다시하기 → 카메라 확인, 선택으로 → 기존 선택을 유지한 캐릭터 선택.
    /// </summary>
    public sealed class ResultScreen : FlowScreen
    {
        public override FlowScreenId Id => FlowScreenId.Result;

        public TMP_Text winnerTeamLabel;
        public TMP_Text winnerTimeLabel;
        public TMP_Text[] rankTeamLabels = new TMP_Text[2];
        public TMP_Text[] rankTimeLabels = new TMP_Text[2];
        public TMP_Text chemistryLabel;
        public RawImage photo;
        public GameObject noPhoto;
        public TMP_Text photoCaption;
        public TMP_Text photoMeta;
        public TMP_Text pageLabel;
        public Button prevButton;
        public Button nextButton;
        public Button downloadButton;
        public Button retryButton;
        public Button homeButton;
        [Tooltip("2D 모드에서만 보이는 가짜 배경(바다·집). 실제 맵 위에서는 꺼요.")]
        public GameObject scenery;

        private int page;
        private bool saving;
        private string progressStatus;
        public string ProgressStatus => progressStatus;

        protected override void OnBind()
        {
            prevButton.onClick.AddListener(() => ShowPage(page - 1));
            nextButton.onClick.AddListener(() => ShowPage(page + 1));
            downloadButton.onClick.AddListener(Download);
            retryButton.onClick.AddListener(()=>Flow.RetryRound());
            retryButton.GetComponentInChildren<TMP_Text>().text="다시하기";
            homeButton.onClick.AddListener(()=>Flow.ReturnToSelection());
            homeButton.GetComponentInChildren<TMP_Text>().text="선택으로";
        }

        public override void OnEnter()
        {
            var stage = Flow.Stage;
            if (scenery) scenery.SetActive(stage == null || !stage.IsLoaded);
            if (stage != null && stage.IsLoaded) stage.SetSplit(false); // 결과 화면은 1팀 카메라 하나로 넓게
            var match = Flow.Match;
            int winner = match.winnerTeam < 0 ? 0 : match.winnerTeam;
            int loser = 1 - winner;
            winnerTeamLabel.text = MatchSession.TeamName(winner);
            winnerTimeLabel.text = "완주 " + MatchSession.FormatTime(match.finishTimes[winner]);
            rankTeamLabels[0].text = MatchSession.TeamLabel(winner);
            rankTimeLabels[0].text = MatchSession.FormatTime(match.finishTimes[winner]);
            rankTeamLabels[1].text = MatchSession.TeamLabel(loser);
            rankTimeLabels[1].text = match.finishTimes[loser] < 0f ? "완주 못 함" : MatchSession.FormatTime(match.finishTimes[loser]);
            chemistryLabel.text = "1팀 케미  " + Chemistry(match.syncRates[0]) + "\n2팀 케미  " + Chemistry(match.syncRates[1]);
            ShowPage(0);
            SaveProgress();
        }

        /// <summary>화면을 나가면 사진을 지우고 강 맵도 내려요. 나중에 다시 보기 없음.</summary>
        public override void OnExit()
        {
            Flow.Match.ClearPhotos();
            if (Flow.Stage != null) Flow.Stage.Unload();
        }

        private static string Chemistry(float rate)
        {
            if (rate >= .8f) return "“눈빛만 봐도 통하는 사이!”";
            if (rate >= .55f) return "“조금만 더 맞추면 완벽해요!”";
            return "“다음 판엔 박자부터 맞춰 봐요!”";
        }

        private void ShowPage(int index)
        {
            var photos = Flow.Match.photos;
            bool any = photos.Count > 0;
            page = any ? Mathf.Clamp(index, 0, photos.Count - 1) : 0;
            photo.gameObject.SetActive(any);
            noPhoto.SetActive(!any);
            prevButton.interactable = any && page > 0;
            nextButton.interactable = any && page < photos.Count - 1;
            downloadButton.interactable = any;
            pageLabel.text = any ? (page + 1) + " / " + photos.Count + "장" : "0장";
            if (!any)
            {
                photoCaption.text = "찍힌 사진이 없어요";
                photoMeta.text = "";
                return;
            }
            var shot = photos[page];
            photo.texture = shot.texture;
            photoCaption.text = "찰칵! " + shot.zoneName;
            photoMeta.text = Flow.Match.mapName + " · " + shot.zoneName + " 통과!   " + shot.takenAt.ToString("yyyy.MM.dd");
        }

        private void Download()
        {
            var photos = Flow.Match.photos;
            if (photos.Count == 0) return;
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Noddsay");
                Directory.CreateDirectory(dir);
                var shot = photos[page];
                string file = Path.Combine(dir, "noddsay_" + shot.takenAt.ToString("yyyyMMdd_HHmmss") + "_" + (page + 1) + ".png");
                File.WriteAllBytes(file, shot.texture.EncodeToPNG());
                Flow.Toast("사진을 저장했어요: " + file);
                Application.OpenURL("file:///" + dir.Replace('\\', '/'));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[UIFlow] 사진 저장 실패: " + e.Message);
                Flow.Toast("사진을 저장하지 못했어요.");
            }
        }

        private async void SaveProgress()
        {
            if(!Flow.useServerAuth) { progressStatus="화면 미리보기 · 업적 저장 안 함"; return; }
            var token=ScreenToken;
            saving=true; progressStatus="업적을 저장하는 중…";
            try
            {
                await Flow.Content.SavePendingAsync(token);
                if(!IsCurrent(token)) return;
                RefreshProgressStatus();
            }
            catch(OperationCanceledException) { }
            catch(Exception e) { if(IsCurrent(token)) RefreshProgressStatus(e); }
            finally { if(IsCurrent(token)) saving=false; }
        }
        private void RefreshProgressStatus(Exception error = null)
        {
            var content=Flow.Content;
            var receipt=content.LastReceipt;
            if(content.Simulated) progressStatus="화면 미리보기 · 이번 경기 업적 저장 안 함";
            else if(content.LastRejectionCode != null)
                progressStatus="이번 경기는 저장할 수 없어요.\n"+ServerAuthService.Describe(
                    new Noddsay.Networking.ApiException(422,new Noddsay.Networking.ApiError { code=content.LastRejectionCode }));
            else if(receipt != null)
            {
                progressStatus="이번 경기 업적 저장 완료";
                var names=content.Characters.characters.Where(c=>receipt.unlockedCharacterIds.Contains(c.characterId)).Select(c=>c.name);
                if(names.Any()) progressStatus+="\n캐릭터 해금: "+string.Join(", ",names);
                progressStatus+="\n달성 업적 "+receipt.achievements.Count(a=>a.achievedAt!=null)+"개";
            }
            else progressStatus=error != null ? ServerAuthService.Describe(error) : "이번 경기 업적 저장을 확인하지 못했어요.";
            if(content.LastSaveRejectedCount > 0)
                progressStatus+="\n저장 불가 "+content.LastSaveRejectedCount+"판을 재시도 목록에서 제외했어요.";
            if(content.PendingCount > 0)
                progressStatus+="\n미저장 "+content.PendingCount+"판은 다시 시도할 수 있어요. 앱 종료·로그아웃 시 사라져요.";
        }
        private void OnGUI()
        {
            if(!gameObject.activeInHierarchy) return;
            GUILayout.BeginArea(new Rect(Screen.width-400,12,388,230));
            GUILayout.Label(progressStatus ?? "");
            if(Flow.Content?.PendingCount>0)
            {
                GUI.enabled=!saving;
                if(GUILayout.Button("미저장 "+Flow.Content.PendingCount+"판 다시 저장")) SaveProgress();
                GUI.enabled=true;
            }
            GUILayout.EndArea();
        }
    }
}
