using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Core;
using TMPro;
using UnityEngine;

namespace Noddsay.Entry
{
    // 00 Splash: logo and loading bar while a kept login is restored, then fades into the title.
    public sealed class SplashView : MonoBehaviour
    {
        public CanvasGroup group;
        public RectTransform progressFill;
        public TextMeshProUGUI progressLabel;
        [Min(.5f)] public float minimumSeconds = 2f;
        [Min(0f)] public float fadeSeconds = .45f;
        private EntryFlow flow;
        private readonly CancellationTokenSource cancel = new CancellationTokenSource();

        public void Init(EntryFlow owner) => flow = owner;
        public void Play() => StartCoroutine(Run());

        private IEnumerator Run()
        {
            Task<bool> restore = RestoreQuietly();
            float elapsed = 0f, shown = 0f;
            group.alpha = 1f;
            while (elapsed < minimumSeconds || !restore.IsCompleted || shown < .999f)
            {
                elapsed += Time.unscaledDeltaTime;
                // Hold at 90% until the login check finishes so the bar never claims to be done early.
                float target = Mathf.Min(elapsed / minimumSeconds, restore.IsCompleted ? 1f : .9f);
                shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime * 1.5f);
                SetProgress(shown);
                yield return null;
            }
            // Showing the title deactivates this object, so the fade runs on the flow instead.
            flow.Show(EntryScreen.Title);
            gameObject.SetActive(true);
            flow.StartCoroutine(FadeOut());
        }

        private IEnumerator FadeOut()
        {
            for (float t = 0; t < fadeSeconds; t += Time.unscaledDeltaTime)
            {
                group.alpha = 1f - t / fadeSeconds;
                yield return null;
            }
            group.alpha = 0f;
            gameObject.SetActive(false);
        }

        private async Task<bool> RestoreQuietly()
        {
            try { return await AppSession.RestoreAsync(cancel.Token); }
            // Offline or expired sessions just fall back to the login screen.
            catch (System.Exception) { return false; }
        }

        private void SetProgress(float value)
        {
            progressFill.anchorMax = new Vector2(value, 1f);
            progressLabel.text = $"불러오는 중… {Mathf.RoundToInt(value * 100f)}%";
        }

        private void OnDestroy()
        {
            cancel.Cancel();
            cancel.Dispose();
        }
    }
}
