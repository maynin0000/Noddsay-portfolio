using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow.Screens
{
    /// <summary>00 스플래시: 로고 + 로딩 바. 다 되면 버튼 없이 01 타이틀로.</summary>
    public sealed class SplashScreen : FlowScreen
    {
        public override FlowScreenId Id => FlowScreenId.Splash;

        public Image loadingFill;
        public TMP_Text loadingLabel;
        [Min(.1f)]
        [Tooltip("로고를 보여주는 최소 시간. 로그인 유지 상태 확인이 끝나야 타이틀로 넘어가요.")]
        public float seconds = 2.2f;

        private Coroutine loading;

        public override void OnEnter()
        {
            if (loading != null) StopCoroutine(loading);
            SetProgress(0);
            loading = StartCoroutine(Load());
        }

        public override void OnExit()
        {
            if (loading != null) StopCoroutine(loading);
            loading = null;
        }

        private IEnumerator Load()
        {
            var restore = Flow.RestoreLoginAsync();
            float elapsed = 0, shown = 0;
            float duration = Mathf.Max(.1f, seconds);
            while (elapsed < duration || !restore.IsCompleted || shown < 1f)
            {
                elapsed += Time.unscaledDeltaTime;
                float target = Mathf.Min(elapsed / duration, restore.IsCompleted ? 1f : .9f);
                shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime);
                SetProgress(shown);
                yield return null;
            }
            SetProgress(1f);
            yield return new WaitForSecondsRealtime(.25f);
            loading = null;
            Flow.Go(FlowScreenId.Title);
        }

        private void SetProgress(float progress)
        {
            if (loadingFill) loadingFill.fillAmount = Mathf.Clamp01(progress);
            if (loadingLabel) loadingLabel.text = "불러오는 중… " + Mathf.FloorToInt(progress * 100f) + "%";
        }
    }
}
