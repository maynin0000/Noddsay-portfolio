using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Plays the authored demonstration whenever its tutorial step becomes visible.</summary>
    [RequireComponent(typeof(MotionGuideSpritePlayer))]
    public sealed class TutorialMotionGuidePlayer : MonoBehaviour
    {
        public MotionGuideAnimationClip[] clips;
        private MotionGuideSpritePlayer player;

        private void OnEnable()
        {
            player = GetComponent<MotionGuideSpritePlayer>();
            // Show both bow views within one step.
            player.Play(clips, Color.white, clips != null && clips.Length > 1 ? 2.5f : 1);
        }

        private void OnDisable() { if (player) player.Stop(); }
    }
}
