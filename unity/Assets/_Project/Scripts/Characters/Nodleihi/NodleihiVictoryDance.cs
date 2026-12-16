using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Nodleihi.Characters
{
    /// <summary>Eight-beat victory groove with planted-foot IK, weight transfer and counter-rotating torso.</summary>
    public sealed class NodleihiVictoryDance : MonoBehaviour
    {
        private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        private Transform[] joints;
        private Quaternion[] restRotations;
        private Vector3[] restPositions;
        private Vector3 origin, scale;
        private Quaternion facing;
        private bool tail;
        private readonly Vector3[] feet = new Vector3[2];
        private readonly Quaternion[] footRotations = new Quaternion[2];
        public bool HasLegIK { get; private set; }
        /// <summary>The close-up result stage uses a larger cheer; the ranking podium keeps its planted groove.</summary>
        public bool ReferenceCheer { get; set; }

        public void Initialize(bool hasTail)
        {
            tail = hasTail; origin = transform.localPosition; facing = transform.localRotation; scale = transform.localScale;
            var unique = new List<Transform>();
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.updateWhenOffscreen = true;
                foreach (var bone in skin.bones)
                    if (bone && !unique.Contains(bone)) { unique.Add(bone); bones[bone.name] = bone; }
            }
            Alias("Hips", "mixamorig:Hips"); Alias("Spine", "mixamorig:Spine");
            Alias("Chest", "mixamorig:Spine1"); Alias("Head", "mixamorig:Head");
            foreach (var side in new[] { "Left", "Right" })
            {
                Alias(side + "_UpperArm", "mixamorig:" + side + "Arm");
                Alias(side + "_LowerArm", "mixamorig:" + side + "ForeArm");
                Alias(side + "_Hand", "mixamorig:" + side + "Hand");
                Alias(side + "_UpperLeg", "mixamorig:" + side + "UpLeg");
                Alias(side + "_LowerLeg", "mixamorig:" + side + "Leg");
                Alias(side + "_Foot", "mixamorig:" + side + "Foot");
            }
            joints = unique.ToArray(); restRotations = new Quaternion[joints.Length]; restPositions = new Vector3[joints.Length];
            for (int i = 0; i < joints.Length; i++) { restRotations[i] = joints[i].localRotation; restPositions[i] = joints[i].localPosition; }
            HasLegIK = !tail;
            for (int side = 0; side < 2; side++)
            {
                string prefix = side == 0 ? "Left_" : "Right_";
                if (!bones.TryGetValue(prefix + "Foot", out var foot)) { HasLegIK = false; continue; }
                feet[side] = transform.InverseTransformPoint(foot.position);
                footRotations[side] = Quaternion.Inverse(transform.rotation) * foot.rotation;
                HasLegIK &= bones.ContainsKey(prefix + "UpperLeg") && bones.ContainsKey(prefix + "LowerLeg");
            }
        }

        public void Sample(float seconds)
        {
            if (joints == null) return;
            for (int i = 0; i < joints.Length; i++) { joints[i].localRotation = restRotations[i]; joints[i].localPosition = restPositions[i]; }
            const float bpm = 112;
            float beat = seconds * bpm / 60f;
            float phrase = Mathf.Repeat(beat, 8);
            float groove = Mathf.Sin(beat * Mathf.PI);
            float down = .5f + .5f * Mathf.Cos(beat * Mathf.PI * 2);
            float accent = Mathf.Sin(Mathf.PI * Mathf.Clamp01((phrase - 4) / 3));
            float cheer = Mathf.Pow(Mathf.Max(0, Mathf.Sin(beat * Mathf.PI)), 2);
            // Hips sink on the beat, while the chest/head lag slightly behind the weight transfer.
            transform.localPosition = origin + new Vector3(groove * .11f, tail ? -.025f * down : -.10f - .075f * down, .035f * Mathf.Sin(beat * Mathf.PI * 2));
            transform.localRotation = facing * Quaternion.Euler(3 + down * 3, groove * 17, -groove * 3);
            if (ReferenceCheer)
            {
                transform.localPosition = origin + new Vector3(groove * .09f, tail ? cheer * .08f : -.08f + cheer * .20f, 0);
                transform.localRotation = facing * Quaternion.Euler(-3, groove * 9, groove * 7);
            }
            Turn("Hips", groove * 5, transform.up);
            Turn("Spine", 4 + down * 6, transform.right);
            Turn("Chest", -groove * 12, transform.up);
            Turn("Chest", Mathf.Sin(beat * Mathf.PI + .4f) * 5, transform.forward);
            Turn("Head", -groove * 7, transform.up);
            Turn("Head", -3 - down * 3, transform.right);

            for (int side = 0; side < 2; side++)
            {
                string prefix = side == 0 ? "Left_" : "Right_";
                float sign = side == 0 ? -1 : 1;
                float pump = Mathf.Sin(beat * Mathf.PI + side * Mathf.PI + .3f);
                // Bent elbows stay away from the body; fists push forward on alternate beats.
                float raised = accent * Mathf.Max(0, pump);
                Aim(prefix + "UpperArm", prefix + "LowerArm", new Vector3(sign * (.55f + .15f * raised), -.65f + raised * 1.25f, .35f + .2f * pump));
                Aim(prefix + "LowerArm", prefix + "Hand", new Vector3(sign * (.22f - .18f * pump), .45f + .55f * raised, .9f - .35f * pump));
                if (ReferenceCheer)
                {
                    Aim(prefix + "UpperArm", prefix + "LowerArm", new Vector3(sign * .80f, .45f + cheer * .45f, .18f));
                    Aim(prefix + "LowerArm", prefix + "Hand", new Vector3(-sign * .20f, .95f, .30f));
                }
                Turn(prefix + "Hand", pump * 12, transform.forward);
                if (!HasLegIK) continue;
                // One foot remains planted as the other makes a small side/forward tap.
                float local = Mathf.Repeat(beat + (side == 0 ? 0 : 1), 2);
                float lift = local < 1 ? Mathf.Pow(Mathf.Sin(local * Mathf.PI), 2) : 0;
                Vector3 offset = new Vector3(sign * .10f * lift, .10f * lift, .13f * lift * (phrase < 4 ? 1 : -1));
                if (ReferenceCheer) offset = new Vector3(sign * .12f * lift, .48f * lift, .38f * lift);
                Quaternion worldFacing = transform.parent.rotation * facing;
                Vector3 anchor = transform.parent.TransformPoint(origin);
                Vector3 target = anchor + worldFacing * (Vector3.Scale(feet[side], scale) + offset);
                SolveLeg(prefix, target, worldFacing * Vector3.forward);
                bones[prefix + "Foot"].rotation = worldFacing * footRotations[side] * Quaternion.AngleAxis(lift * 10, Vector3.right);
            }
            if (tail)
            {
                // Keep the mermaid's tail on the deck; sway the lower tail rather than taking steps.
                Turn("Left_UpperLeg", groove * 8, transform.forward);
                Turn("Right_UpperLeg", groove * 8, transform.forward);
            }
        }

        /// <summary>Constrain the inside arm to the shared handle after sampling the dance.</summary>
        public float MaximumGripHeight(bool leftHand)
        {
            string side = leftHand ? "Left_" : "Right_";
            if (!bones.TryGetValue(side + "UpperArm", out var upper) ||
                !bones.TryGetValue(side + "LowerArm", out var lower) ||
                !bones.TryGetValue(side + "Hand", out var hand)) return float.PositiveInfinity;
            return upper.position.y + .8f * (Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position));
        }

        public bool HoldTrophy(bool leftHand, Vector3 target)
        {
            string side = leftHand ? "Left_" : "Right_";
            if (!bones.TryGetValue(side + "UpperArm", out var upper) ||
                !bones.TryGetValue(side + "LowerArm", out var lower) ||
                !bones.TryGetValue(side + "Hand", out var hand)) return false;
            Vector3 a = upper.position;
            float first = Vector3.Distance(a, lower.position), second = Vector3.Distance(lower.position, hand.position);
            Vector3 delta = target - a;
            if (first < .0001f || second < .0001f || delta.sqrMagnitude < .000001f) return false;
            // Shorter characters step inward rather than stretching their arms or detaching from the handle.
            float reach = (first + second) * .98f;
            float horizontalReach = Mathf.Sqrt(Mathf.Max(0, reach * reach - delta.y * delta.y));
            Vector3 horizontal = new Vector3(delta.x, 0, delta.z);
            if (horizontal.magnitude > horizontalReach)
            {
                transform.position += horizontal.normalized * (horizontal.magnitude - horizontalReach);
                a = upper.position;
                delta = target - a;
            }
            Vector3 direction = delta.normalized;
            float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(first - second) + .001f, first + second - .001f);
            float along = (first * first - second * second + distance * distance) / (2 * distance);
            float height = Mathf.Sqrt(Mathf.Max(0, first * first - along * along));
            Vector3 pole = Vector3.ProjectOnPlane(transform.TransformDirection(new Vector3(leftHand ? -.5f : .5f, -1, .5f)), direction).normalized;
            Vector3 elbow = a + direction * along + pole * height;
            upper.rotation = Quaternion.FromToRotation(lower.position - a, elbow - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, a + direction * distance - lower.position) * lower.rotation;
            return true;
        }

        private void SolveLeg(string prefix, Vector3 target, Vector3 bendForward)
        {
            var upper = bones[prefix + "UpperLeg"]; var lower = bones[prefix + "LowerLeg"]; var end = bones[prefix + "Foot"];
            Vector3 a = upper.position;
            float first = Vector3.Distance(a, lower.position), second = Vector3.Distance(lower.position, end.position);
            Vector3 delta = target - a;
            if (first < .0001f || second < .0001f || delta.sqrMagnitude < .000001f) return;
            float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(first - second) + .0001f, first + second - .0001f);
            Vector3 direction = delta.normalized;
            float along = (first * first - second * second + distance * distance) / (2 * distance);
            float height = Mathf.Sqrt(Mathf.Max(0, first * first - along * along));
            Vector3 pole = Vector3.ProjectOnPlane(bendForward, direction).normalized;
            Vector3 knee = a + direction * along + pole * height;
            upper.rotation = Quaternion.FromToRotation(lower.position - a, knee - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, a + direction * distance - lower.position) * lower.rotation;
        }
        private void Alias(string name, string imported)
        { if (!bones.ContainsKey(name) && bones.TryGetValue(imported, out var bone)) bones[name] = bone; }
        private void Turn(string name, float angle, Vector3 axis)
        { if (bones.TryGetValue(name, out var b)) b.rotation = Quaternion.AngleAxis(angle, axis) * b.rotation; }
        private void Aim(string name, string next, Vector3 direction)
        {
            if (!bones.TryGetValue(name, out var joint) || !bones.TryGetValue(next, out var end)) return;
            var from = end.position - joint.position;
            if (from.sqrMagnitude > .000001f) joint.rotation = Quaternion.FromToRotation(from, transform.TransformDirection(direction.normalized)) * joint.rotation;
        }
    }
}
