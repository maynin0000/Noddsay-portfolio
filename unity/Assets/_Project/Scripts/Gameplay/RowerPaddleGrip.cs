using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>Fits the paddle handle to a humanoid's reach, then solves both arms to its shaft.</summary>
    internal sealed class RowerPaddleGrip
    {
        private sealed class Arm
        {
            public Transform Upper, Lower, Hand;
            public float UpperLength, LowerLength;
            public Vector3 PalmOffset;
            public Vector3 ElbowHint;
            public Quaternion RestUpperRotation, RestLowerRotation, RestWristRotation;
            public float Reach => UpperLength + LowerLength;
        }

        private readonly Transform rider, torso, paddle;
        private readonly Arm left, right;
        private readonly bool leftSide;
        private readonly Quaternion torsoToBody;
        private readonly PaddleGripAnchor gripAnchor;
        // The carved paddle's narrow shaft spans local Z -1.206 to +.523 metres.
        private const float ShaftCenter = .15f;
        public float LeftError { get; private set; }
        public float RightError { get; private set; }
        public Vector3 LeftTarget { get; private set; }
        public Vector3 RightTarget { get; private set; }

        public RowerPaddleGrip(Animator animator, Transform rider, Transform paddle, bool leftSide)
        {
            this.rider = rider;
            this.paddle = paddle;
            gripAnchor = paddle ? paddle.GetComponentInChildren<PaddleGripAnchor>() : null;
            this.leftSide = leftSide;
            torso = animator.GetBoneTransform(HumanBodyBones.Chest)
                ?? animator.GetBoneTransform(HumanBodyBones.Spine) ?? rider;
            // Bone-local Z is not anatomical forward (the supplied Mixamo chest points sideways).
            // Calibrate once against the seated character, then follow the torso's subsequent motion.
            torsoToBody = Quaternion.Inverse(torso.rotation) * rider.rotation;
            left = MakeArm(animator, true);
            right = MakeArm(animator, false);
        }

        public bool IsValid => paddle && left != null && right != null;

        private Arm MakeArm(Animator animator, bool isLeft)
        {
            Transform upper = animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            Transform lower = animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            Transform hand = animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (!upper || !lower || !hand) return null;
            float a = Vector3.Distance(upper.position, lower.position);
            float b = Vector3.Distance(lower.position, hand.position);
            if (a < .001f || b < .001f) return null;
            Transform knuckle = animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            Vector3 palm = knuckle ? (knuckle.position - hand.position) * .55f
                : (hand.position - lower.position).normalized * (b * .18f);
            return new Arm
            {
                Upper = upper, Lower = lower, Hand = hand, UpperLength = a,
                // Solve to the palm itself, preserving the model's wrist angle instead of twisting its mesh.
                LowerLength = Vector3.Distance(lower.position, hand.position + palm),
                // Store a world-length offset in the wrist's rotation frame, independent of FBX axes and units.
                PalmOffset = Quaternion.Inverse(hand.rotation) * palm,
                ElbowHint = Quaternion.Inverse(rider.rotation) * (lower.position - upper.position).normalized,
                RestUpperRotation = upper.localRotation,
                RestLowerRotation = lower.localRotation,
                RestWristRotation = hand.localRotation
            };
        }

        public void Solve()
        {
            if (!IsValid) return;
            float reach = Mathf.Min(left.Reach, right.Reach);
            float halfSpan = Mathf.Clamp(reach * .34f, .05f, .24f);
            Vector3 shaft = gripAnchor ? gripAnchor.ShaftDirection : paddle.forward;
            // Left rower: left hand towards the blade; right rower: right hand towards the blade.
            Vector3 leftOffset = shaft * (leftSide ? -halfSpan : halfSpan);
            Vector3 rightOffset = -leftOffset;
            Quaternion body = torso.rotation * torsoToBody;
            Vector3 center = gripAnchor ? gripAnchor.Center : (left.Upper.position + right.Upper.position) * .5f
                + body * (Vector3.forward * (reach * .55f) - Vector3.up * (reach * .28f));
            // Legacy figures have no authored grip. A saved shaft anchor is authoritative:
            // move the hands to it, preserving the paddle height and pivot chosen in the scene.
            if (!gripAnchor)
            {
                for (int i = 0; i < 12; i++)
                {
                    center = FitReach(center, leftOffset, left);
                    center = FitReach(center, rightOffset, right);
                }
                paddle.position += center - paddle.TransformPoint(new Vector3(0f, 0f, ShaftCenter));
            }
            LeftTarget = center + leftOffset;
            RightTarget = center + rightOffset;
            SolveArm(left, LeftTarget, body);
            SolveArm(right, RightTarget, body);
            LeftError = Vector3.Distance(left.Hand.position + left.Hand.rotation * left.PalmOffset, LeftTarget);
            RightError = Vector3.Distance(right.Hand.position + right.Hand.rotation * right.PalmOffset, RightTarget);
        }

        private static Vector3 FitReach(Vector3 center, Vector3 wristOffset, Arm arm)
        {
            Vector3 delta = center + wristOffset - arm.Upper.position;
            float distance = delta.magnitude, max = arm.Reach * .97f;
            if (distance > max) center -= delta * ((distance - max) / distance);
            return center;
        }

        private void SolveArm(Arm arm, Vector3 target, Quaternion body)
        {
            arm.Upper.localRotation = arm.RestUpperRotation;
            arm.Lower.localRotation = arm.RestLowerRotation;
            arm.Hand.localRotation = arm.RestWristRotation;
            Vector3 origin = arm.Upper.position;
            Vector3 delta = target - origin;
            float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(arm.UpperLength - arm.LowerLength) + .0001f, arm.Reach - .0001f);
            Vector3 direction = delta.sqrMagnitude > .000001f ? delta.normalized : rider.forward;
            Vector3 pole = Vector3.ProjectOnPlane(body * arm.ElbowHint, direction).normalized;
            if (pole.sqrMagnitude < .001f) pole = Vector3.ProjectOnPlane(body * Vector3.down, direction).normalized;
            float along = (arm.UpperLength * arm.UpperLength + distance * distance - arm.LowerLength * arm.LowerLength) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, arm.UpperLength * arm.UpperLength - along * along));
            Vector3 elbow = origin + direction * along + pole * height;
            Vector3 palm = arm.Hand.position + arm.Hand.rotation * arm.PalmOffset;
            Vector3 currentUpper = arm.Lower.position - origin;
            Vector3 currentNormal = Vector3.Cross(currentUpper, palm - arm.Lower.position).normalized;
            Vector3 desiredUpper = elbow - origin;
            Vector3 desiredNormal = Vector3.Cross(desiredUpper, target - elbow).normalized;
            // Transport the whole anatomical bend plane. Aligning bone directions independently
            // leaves a free upper-arm twist and can turn the elbow inside out despite a perfect hand target.
            if (currentNormal.sqrMagnitude > .01f && desiredNormal.sqrMagnitude > .01f)
                arm.Upper.rotation = Quaternion.LookRotation(desiredUpper, desiredNormal)
                    * Quaternion.Inverse(Quaternion.LookRotation(currentUpper, currentNormal)) * arm.Upper.rotation;
            else
                arm.Upper.rotation = Quaternion.FromToRotation(currentUpper, desiredUpper) * arm.Upper.rotation;
            palm = arm.Hand.position + arm.Hand.rotation * arm.PalmOffset;
            arm.Lower.rotation = Quaternion.FromToRotation(palm - arm.Lower.position, target - arm.Lower.position) * arm.Lower.rotation;
        }
    }
}
