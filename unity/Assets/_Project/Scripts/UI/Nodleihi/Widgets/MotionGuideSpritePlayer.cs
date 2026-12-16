using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Shared unscaled clock, frame changes only; repeated presenter updates do not restart playback.</summary>
    [RequireComponent(typeof(RawImage))]
    public sealed class MotionGuideSpritePlayer : MonoBehaviour
    {
        public RawImage image;
        private MotionGuideAnimationClip[] clips;
        private double started;
        private MotionGuideAnimationClip shownClip;
        private int shownFrame = -1;
        private AspectRatioFitter aspect;
        private float playbackSpeed = 1;
        public bool IsPlaying => isActiveAndEnabled && image && image.enabled && clips != null;
        public MotionGuideAnimationClip CurrentClip => shownClip;
        public int CurrentFrame => shownFrame;
        public double StartedAt => started;

        private void Awake()
        {
            PrepareImage();
            aspect = GetComponent<AspectRatioFitter>(); image.raycastTarget = false;
        }
        private void PrepareImage()
        {
            if (!image) image = GetComponent<RawImage>();
            // Lift the baked atlas alpha slightly while retaining the original colours and soft edges.
            if (image.material == image.defaultMaterial)
                image.material = Resources.Load<Material>("Nodleihi/MotionGuideOpacity");
        }
        public bool Play(MotionGuideAnimationClip[] sequence, Color tint, float speed = 1)
        {
            PrepareImage();
            playbackSpeed = Mathf.Max(.01f, speed);
            if (sequence == null || sequence.Length == 0) { Stop(); return false; }
            if (!ReferenceEquals(clips, sequence))
            {
                clips = sequence; started = Time.unscaledTimeAsDouble;
                shownClip = null; shownFrame = -1;
            }
            image.color = tint; image.raycastTarget = false;
            gameObject.SetActive(true);
            DrawFrame(Time.unscaledTimeAsDouble - started);
            return image.enabled;
        }
        private void Update() { if (clips != null) DrawFrame(Time.unscaledTimeAsDouble - started); }
        private void DrawFrame(double elapsed)
        {
            elapsed *= playbackSpeed;
            double total = 0;
            foreach (var clip in clips) if (clip) total += clip.Duration;
            if (total <= 0) { image.enabled = false; return; }
            elapsed %= total;
            foreach (var clip in clips)
            {
                if (!clip) continue;
                if (elapsed >= clip.Duration) { elapsed -= clip.Duration; continue; }
                int frame = ((int)(elapsed * clip.framesPerSecond) + clip.startFrame) % clip.frameCount;
                ShowFrame(clip, frame);
                return;
            }
        }
        public void ShowFrame(MotionGuideAnimationClip clip, int frame)
        {
            if (shownClip == clip && shownFrame == frame) return;
            if (!clip.TryGetFrame(frame, out var texture, out var uv)) { image.enabled = false; return; }
            if (shownClip != clip)
            {
                if (!aspect) aspect = GetComponent<AspectRatioFitter>();
                if (aspect) aspect.aspectRatio = clip.AspectRatio;
            }
            shownClip = clip; shownFrame = frame;
            image.texture = texture; image.uvRect = uv; image.enabled = true;
        }
        public void Stop()
        {
            clips = null; shownClip = null; shownFrame = -1;
            if (image) { image.texture = null; image.enabled = false; }
        }
        private void OnDisable() => Stop();
    }
}
