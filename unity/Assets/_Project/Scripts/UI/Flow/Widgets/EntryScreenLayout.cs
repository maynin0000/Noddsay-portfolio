using UnityEngine;

namespace Noddsay.UI.Flow
{
    /// <summary>Keeps the artwork cropped to fill while the entry UI fits inside any aspect ratio.</summary>
    [ExecuteAlways]
    [RequireComponent(typeof(RectTransform))]
    public sealed class EntryScreenLayout : MonoBehaviour
    {
        public RectTransform content;
        public RectTransform artwork;
        public Vector2 artworkSize = new Vector2(1920, 1080);
        private Vector2 previousSize;

        private void OnEnable() { previousSize = Vector2.zero; Fit(); }
        private void LateUpdate() { Fit(); }

        private void Fit()
        {
            Vector2 size = ((RectTransform)transform).rect.size;
            if (size == previousSize || size.x <= 0 || size.y <= 0) return;
            previousSize = size;
            if (content) content.localScale = Vector3.one * Mathf.Min(size.x / 1280f, size.y / 720f);
            if (artwork)
            {
                float cover = Mathf.Max(size.x / artworkSize.x, size.y / artworkSize.y);
                artwork.sizeDelta = artworkSize * cover;
            }
        }
    }
}
