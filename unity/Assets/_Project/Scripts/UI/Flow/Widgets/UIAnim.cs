using System.Collections;
using UnityEngine;

namespace Noddsay.UI.Flow
{
    public static class UIAnim
    {
        /// <summary>도장 "쾅": 크게 시작해서 살짝 튕기며 제자리로.</summary>
        public static IEnumerator Stamp(RectTransform target, float baseAngle)
        {
            const float duration = .22f;
            var group = target.GetComponent<CanvasGroup>();
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                float k = t / duration;
                float scale = k < .7f ? Mathf.Lerp(1.9f, .92f, k / .7f) : Mathf.Lerp(.92f, 1f, (k - .7f) / .3f);
                target.localScale = Vector3.one * scale;
                target.localRotation = Quaternion.Euler(0f, 0f, baseAngle + (1f - k) * 10f);
                if (group) group.alpha = Mathf.Clamp01(k * 3f);
                yield return null;
            }
            target.localScale = Vector3.one;
            target.localRotation = Quaternion.Euler(0f, 0f, baseAngle);
            if (group) group.alpha = 1f;
        }

        /// <summary>살짝 커졌다 돌아오는 강조.</summary>
        public static IEnumerator Pop(RectTransform target, float amount = .12f, float duration = .18f)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                target.localScale = Vector3.one * (1f + Mathf.Sin(t / duration * Mathf.PI) * amount);
                yield return null;
            }
            target.localScale = Vector3.one;
        }
    }
}
