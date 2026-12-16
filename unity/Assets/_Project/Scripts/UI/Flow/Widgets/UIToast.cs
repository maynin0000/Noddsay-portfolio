using System.Collections;
using TMPro;
using UnityEngine;

namespace Noddsay.UI.Flow
{
    /// <summary>화면 아래쪽에 잠깐 떴다 사라지는 안내 문구.</summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class UIToast : MonoBehaviour
    {
        public TMP_Text label;
        public float seconds = 1.8f;
        private CanvasGroup group;
        private Coroutine running;

        private void Awake()
        {
            group = GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
        }

        public void Show(string message)
        {
            if (!group) Awake();
            label.text = message;
            if (running != null) StopCoroutine(running);
            running = StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            for (float t = 0f; t < .15f; t += Time.unscaledDeltaTime) { group.alpha = t / .15f; yield return null; }
            group.alpha = 1f;
            yield return new WaitForSecondsRealtime(seconds);
            for (float t = 0f; t < .3f; t += Time.unscaledDeltaTime) { group.alpha = 1f - t / .3f; yield return null; }
            group.alpha = 0f;
            running = null;
        }
    }
}
