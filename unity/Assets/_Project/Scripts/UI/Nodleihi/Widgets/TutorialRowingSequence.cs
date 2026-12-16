using TMPro;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    // The tutorial clock drives the pose, prompt and stroke number together.
    public sealed class TutorialRowingSequence : MonoBehaviour
    {
        private const int StrokesPerDirection = 3;
        public MotionGuideAnimationClip stroke;
        public MotionGuideSpritePlayer player;
        public TMP_Text count;
        public bool backward;
        private int shownStroke = -1;
        public float Duration => StrokesPerDirection * stroke.Duration;

        /// <summary>
        /// Shows the demo at this time and returns true once all three strokes have been shown. The demo never starts a
        /// fourth stroke: after the third it holds the rest pose at "3 / 3" (the camera check waits for the players' own count).
        /// </summary>
        public bool Sample(float elapsed)
        {
            int frames = stroke.frameCount;
            int total = StrokesPerDirection * frames;
            int tick = Mathf.Max(0, Mathf.FloorToInt(elapsed * stroke.framesPerSecond));
            bool finished = tick >= total;
            tick = Mathf.Min(tick, total - 1);
            int repetition = tick / frames;
            int frame = finished ? 0 : tick % frames;
            player.ShowFrame(stroke, backward ? (frames - frame) % frames : frame);
            if (repetition != shownStroke)
            {
                shownStroke = repetition;
                count.text = (repetition + 1) + " / " + StrokesPerDirection;
            }
            return finished;
        }

        private void OnDisable() => shownStroke = -1;
    }
}
