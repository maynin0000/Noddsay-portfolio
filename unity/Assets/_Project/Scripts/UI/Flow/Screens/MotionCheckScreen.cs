using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Noddsay.UI.Flow.Screens
{
    /// <summary>
    /// 06 카메라 및 모션 연결 확인. 사람마다 원 그리기를 확인하고(빨강 → 초록),
    /// 두 팀 모두 완료되면 3·2·1 카운트다운 후 07 게임 플레이로.
    /// 샌드박스: 숫자 1~4 키 또는 자리를 눌러 "원 그리기 완료" 처리. 실제로는 MarkCircleDone(player)를 모션 인식이 불러요.
    /// </summary>
    public sealed class MotionCheckScreen : FlowScreen
    {
        public override FlowScreenId Id => FlowScreenId.MotionCheck;

        public Button[] playerButtons = new Button[4];
        public Graphic[] playerChips = new Graphic[4];
        public TMP_Text[] playerLabels = new TMP_Text[4];
        public TMP_Text[] teamStatusLabels = new TMP_Text[2];
        public Graphic[] teamStatusChips = new Graphic[2];
        public TMP_Text headerLabel;
        public GameObject promptGroup;
        public GameObject allDoneBanner;
        public TMP_Text countdownLabel;
        public Button cameraToggle;
        public Button backButton;
        public TMP_Text cameraToggleLabel;
        [Tooltip("2D 모드에서만 보이는 가짜 배경. 실제 맵이 로드되면 꺼요.")]
        public GameObject scenery;

        public Color pendingColor = new Color(.86f, .2f, .2f);
        public Color doneColor = new Color(.15f, .62f, .33f);

        private readonly bool[] done = new bool[4];
        private bool counting;

        protected override void OnBind()
        {
            backButton.onClick.AddListener(Flow.ReturnToMapSelection);
            for (int i = 0; i < playerButtons.Length; i++)
            {
                int p = i;
                playerButtons[i].onClick.AddListener(() => { if(Flow.IsSimulation) MarkCircleDone(p); });
            }
            cameraToggle.onClick.AddListener(() =>
            {
                WebcamView.SetCameraOn(!WebcamView.CameraOn);
                RefreshCamera();
            });
        }

        public override void OnEnter()
        {
            var stage = Flow.Stage;
            if (stage != null && !stage.IsLoaded && !stage.IsLoading) StartCoroutine(LoadStage(stage));
            else if (stage != null && stage.IsLoaded) { stage.ResetBoats(); stage.SetSplit(true); }
            if (scenery) scenery.SetActive(stage == null || !stage.IsLoaded);
            for (int i = 0; i < done.Length; i++) done[i] = false;
            counting = false;
            promptGroup.SetActive(true);
            allDoneBanner.SetActive(false);
            countdownLabel.gameObject.SetActive(false);
            Refresh();
            RefreshCamera();
        }

        private IEnumerator LoadStage(RiverStage stage)
        {
            yield return stage.LoadRoutine();
            if (scenery) scenery.SetActive(!stage.IsLoaded);
        }

        /// <summary>모션 인식이 "원 그리기"를 확인하면 불러요.</summary>
        public void MarkCircleDone(int player)
        {
            if (counting || player < 0 || player >= done.Length || (!Flow.IsSimulation && !Flow.TrackingReady)) return;
            done[player] = true;
            Refresh();
            if (System.Array.TrueForAll(done, d => d)) StartCoroutine(Countdown());
        }

        private void Update()
        {
            if(!Flow.IsSimulation)
            {
                if(!Flow.TrackingReady)
                {
                    System.Array.Clear(done,0,done.Length);
                    if(counting) { StopAllCoroutines(); counting=false; promptGroup.SetActive(true); allDoneBanner.SetActive(false); countdownLabel.gameObject.SetActive(false); }
                    Refresh();
                }
                return;
            }
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) MarkCircleDone(0);
            if (kb.digit2Key.wasPressedThisFrame) MarkCircleDone(1);
            if (kb.digit3Key.wasPressedThisFrame) MarkCircleDone(2);
            if (kb.digit4Key.wasPressedThisFrame) MarkCircleDone(3);
        }

        public override void OnExit() { StopAllCoroutines(); counting=false; }

        private void Refresh()
        {
            int teamsDone = 0;
            for (int p = 0; p < done.Length; p++)
            {
                playerChips[p].color = done[p] ? doneColor : pendingColor;
                playerLabels[p].text = MatchSession.PlayerLabel(p) + (done[p] ? "  확인 완료" : "  원을 그려 주세요");
            }
            for (int t = 0; t < 2; t++)
            {
                bool ok = done[t * 2] && done[t * 2 + 1];
                if (ok) teamsDone++;
                teamStatusLabels[t].text = MatchSession.TeamLabel(t) + "   " + (ok ? "완료" : "확인 중");
                teamStatusChips[t].color = ok ? doneColor : pendingColor;
            }
            headerLabel.text = Flow.Match.mapName + "  ·  연결 확인 " + teamsDone + " / 2팀";
        }

        private void RefreshCamera() { cameraToggleLabel.text = WebcamView.CameraOn ? "카메라 끄기" : "카메라 켜기"; }

        private IEnumerator Countdown()
        {
            counting = true;
            promptGroup.SetActive(false);
            allDoneBanner.SetActive(true);
            yield return new WaitForSeconds(.9f);
            allDoneBanner.SetActive(false);
            countdownLabel.gameObject.SetActive(true);
            var rect = (RectTransform)countdownLabel.transform;
            string[] steps = { "3", "2", "1", "출발!" };
            foreach (var step in steps)
            {
                countdownLabel.text = step;
                StartCoroutine(UIAnim.Pop(rect, .35f, .3f));
                yield return new WaitForSeconds(step.Length > 1 ? .6f : .8f);
            }
            if(!Flow.BeginRound())
            {
                counting=false; System.Array.Clear(done,0,done.Length);
                promptGroup.SetActive(true); countdownLabel.gameObject.SetActive(false); Refresh();
            }
        }
    }
}
