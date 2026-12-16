using UnityEngine;
using Noddsay.Gameplay;

namespace Noddsay.Desert
{
    // Runs after the carpet has posed its paddles, so the hands are solved onto the paddle where it is this frame.
    [DefaultExecutionOrder(10)]
    public sealed class DesertCarpetRider : MonoBehaviour
    {
        public DesertCarpetController carpet;
        public bool left;
        [SerializeField, Range(0f, 40f), Tooltip("Torso lean: forward reaching to the catch, back at the end of the drive.")]
        private float strokeLean = 16f;
        [SerializeField, Range(0f, 30f), Tooltip("Torso turn toward the paddle side at the catch.")]
        private float strokeTwist = 10f;
        private Animator animator;
        private Transform spine, chest, upperArm, lowerArm;
        private Quaternion spinePose, chestPose, armPose, elbowPose;
        private RowerPaddleGrip grip;
        public float GripError => grip == null ? 0 : Mathf.Max(grip.LeftError, grip.RightError);

        private void Start()
        {
            animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman) return;
            animator.Update(0f);
            animator.speed = 0;
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            upperArm = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            lowerArm = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            spinePose = spine.localRotation; armPose = upperArm.localRotation; elbowPose = lowerArm.localRotation;
            if (chest != null) chestPose = chest.localRotation;
            grip = new RowerPaddleGrip(animator, transform, left ? carpet.leftPaddle : carpet.rightPaddle, left);
        }

        private void LateUpdate()
        {
            if (spine == null || carpet == null) return;
            // -1 reaching to the catch, +1 at the end of the drive: lean in and turn toward the paddle, then sit back.
            float swing = left ? carpet.LeftSwing : carpet.RightSwing;
            // Reach in fully at the catch; only settle back a little at the finish so the hands keep the shaft.
            float reach = swing < 0 ? swing : swing * 0.25f;
            Vector3 across = carpet.transform.right, up = carpet.transform.up;
            float turn = -Mathf.Min(0f, swing) * strokeTwist * 0.5f * (left ? -1 : 1);
            var bend = Quaternion.AngleAxis(turn, up) * Quaternion.AngleAxis(-reach * strokeLean * 0.5f, across);
            spine.localRotation = spinePose;
            spine.rotation = bend * spine.rotation;
            if (chest != null)
            {
                chest.localRotation = chestPose;
                chest.rotation = bend * chest.rotation;
            }
            if (grip == null || !grip.IsValid)
            {
                // No paddle to hold: swing the arms on their own as before.
                float pulse = left ? carpet.LeftPulse : carpet.RightPulse;
                upperArm.localRotation = armPose * Quaternion.Euler(-pulse * 25, 0, 0);
                lowerArm.localRotation = elbowPose * Quaternion.Euler(-pulse * 18, 0, 0);
            }
            foreach (bool isLeft in new[] { true, false })
            {
                var upper = animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                var lower = animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                var foot = animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                Vector3 forward = carpet.transform.forward;
                upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, forward) * upper.rotation;
                lower.rotation = Quaternion.FromToRotation(foot.position - lower.position, forward) * lower.rotation;
            }
            grip?.Solve();
        }
    }
}
