using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Transparent frames in padded atlas pages. No decoder, camera, or gameplay dependency.</summary>
    [CreateAssetMenu(menuName = "Noddsay/UI/Motion Guide Animation")]
    public sealed class MotionGuideAnimationClip : ScriptableObject
    {
        public string viewLabel;
        public Texture2D[] pages;
        [Min(1)] public int frameCount = 72;
        [Min(1)] public float framesPerSecond = 12;
        [Min(0), Tooltip("Start at the demonstrated pose, then loop through preparation and movement.")]
        public int startFrame = 18;
        [Min(1)] public int columns = 4, rows = 4, frameSize = 192;
        [Min(1)] public int contentWidth = 192, contentHeight = 192;
        [Min(0)] public int padding = 2;
        public float Duration => frameCount / Mathf.Max(1, framesPerSecond);
        public float AspectRatio => contentWidth / (float)Mathf.Max(1, contentHeight);

        public bool TryGetFrame(int index, out Texture2D texture, out Rect uv)
        {
            texture = null; uv = default;
            if (pages == null || frameCount < 1 || columns < 1 || rows < 1) return false;
            index = Mathf.Clamp(index, 0, frameCount - 1);
            int perPage = columns * rows, page = index / perPage;
            if (page >= pages.Length || !(texture = pages[page])) return false;
            int local = index % perPage, cell = frameSize + padding * 2;
            int left = (frameSize - contentWidth) / 2, top = (frameSize - contentHeight) / 2;
            float x = local % columns * cell + padding + left + .5f;
            float y = texture.height - (local / columns * cell + padding + top + contentHeight) + .5f;
            uv = new Rect(x / texture.width, y / texture.height,
                (contentWidth - 1f) / texture.width, (contentHeight - 1f) / texture.height);
            return true;
        }
    }
}
