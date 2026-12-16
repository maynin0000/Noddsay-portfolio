using System.IO;
using System.Linq;
using System.Text;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static class CharacterSeatInspection
    {
        [MenuItem("noddsay/Characters/Inspect Saved Seats %#F3")]
        public static void Inspect()
        {
            var report = new StringBuilder();
            report.AppendLine("scene=" + SceneManager.GetActiveScene().path);
            foreach (var rider in Object.FindObjectsByType<RaftRider>())
            {
                report.AppendLine(rider.Side + " seat=" + rider.transform.localPosition);
                foreach (var a in rider.GetComponentsInChildren<Animator>(true))
                {
                    report.AppendLine($"{a.name} active={a.gameObject.activeInHierarchy} hidden={SceneVisibilityManager.instance.IsHidden(a.gameObject)} position={a.transform.localPosition} scale={a.transform.localScale}");
                    if (!a.gameObject.activeInHierarchy || !a.isHuman) continue;
                    report.AppendLine("actual geometry=" + Measure(a, rider.transform.parent));
                    report.AppendLine("head geometry=" + Measure(a, rider.transform.parent, HumanBodyBones.Head));
                    report.AppendLine("left foot geometry=" + Measure(a, rider.transform.parent, HumanBodyBones.LeftFoot));
                    report.AppendLine("left leg geometry=" + Measure(a, rider.transform.parent, HumanBodyBones.LeftUpperLeg));
                    foreach (var bone in new[] {HumanBodyBones.Hips,HumanBodyBones.Head,HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,HumanBodyBones.LeftToes})
                    {
                        var t = a.GetBoneTransform(bone);
                        if (t) report.AppendLine(bone + "=" + rider.transform.parent.InverseTransformPoint(t.position));
                    }
                    foreach (var s in a.GetComponentsInChildren<SkinnedMeshRenderer>())
                        report.AppendLine($"skin {s.name} enabled={s.enabled} forceOff={s.forceRenderingOff} layer={s.gameObject.layer} bounds={s.bounds}");
                }
            }
            var boat = Object.FindAnyObjectByType<KeyboardRowingBoat>();
            foreach (var c in boat.GetComponents<Collider>()) report.AppendLine("hull=" + c.bounds);
            Directory.CreateDirectory("Artifacts/CharacterPair");
            File.WriteAllText("Artifacts/CharacterPair/inspection.txt", report.ToString());
            Debug.Log("CHARACTER_SEAT_INSPECTED");
        }

        public static Bounds Measure(Animator animator, Transform space, HumanBodyBones? bodyPart = null)
        {
            var baked = new Mesh();
            Bounds bounds = default;
            bool any = false;
            Transform part = bodyPart.HasValue ? animator.GetBoneTransform(bodyPart.Value) : null;
            // Bake at unit figure scale: Unity's humanoid baking can otherwise include root scale twice.
            Vector3 scale = animator.transform.localScale;
            Matrix4x4 targetMatrix = space.worldToLocalMatrix * animator.transform.localToWorldMatrix;
            try
            {
                animator.transform.localScale = Vector3.one;
                foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(baked, false);
                    Matrix4x4 matrix = targetMatrix * animator.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                    var verts = baked.vertices;
                    var weights = skin.sharedMesh.boneWeights;
                    var bones = skin.bones;
                    for (int i=0; i<verts.Length; i++)
                    {
                        if (part != null)
                        {
                            var w = weights[i];
                            bool Selected(int index) => bones[index] == part || bones[index].IsChildOf(part);
                            float influence = (Selected(w.boneIndex0) ? w.weight0 : 0) + (Selected(w.boneIndex1) ? w.weight1 : 0)
                                + (Selected(w.boneIndex2) ? w.weight2 : 0) + (Selected(w.boneIndex3) ? w.weight3 : 0);
                            if (influence < .5f) continue;
                        }
                        Vector3 point = matrix.MultiplyPoint3x4(verts[i]);
                        if (!any) { bounds = new Bounds(point,Vector3.zero); any=true; } else bounds.Encapsulate(point);
                    }
                }
            }
            finally { animator.transform.localScale = scale; Object.DestroyImmediate(baked); }
            return bounds;
        }
    }
}
