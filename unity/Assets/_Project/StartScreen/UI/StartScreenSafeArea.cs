using UnityEngine;

namespace Noddsay.StartScreen
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class StartScreenSafeArea : MonoBehaviour
    {
        private Rect previousSafe;
        private Vector2Int previousSize;
        private void OnEnable() => Apply();
        private void Update()
        {
            if (previousSafe != Screen.safeArea || previousSize.x != Screen.width || previousSize.y != Screen.height) Apply();
        }
        private void Apply()
        {
            if (Screen.width < 1 || Screen.height < 1) return;
            previousSafe = Screen.safeArea;
            previousSize = new Vector2Int(Screen.width, Screen.height);
            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(previousSafe.xMin / Screen.width, previousSafe.yMin / Screen.height);
            rt.anchorMax = new Vector2(previousSafe.xMax / Screen.width, previousSafe.yMax / Screen.height);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
