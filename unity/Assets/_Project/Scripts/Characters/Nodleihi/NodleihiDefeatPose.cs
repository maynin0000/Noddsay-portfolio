using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Nodleihi.Characters
{
    /// <summary>Seated, shoulders shaking and both hands covering the face; sampled only on result copies.</summary>
    public sealed class NodleihiDefeatPose : MonoBehaviour
    {
        private readonly Dictionary<string,Transform> bones=new Dictionary<string,Transform>();
        private readonly List<Transform> joints=new List<Transform>();
        private Quaternion[] rotations;
        private Vector3 origin;
        private Quaternion facing;
        private bool tail;
        public bool HasTail=>tail;
        public bool ReferenceSeated { get; set; }
        public Vector3 FacePosition=>bones.TryGetValue("Head",out var head)?head.position+transform.up*.28f:transform.position+Vector3.up;
        public void Initialize(bool hasTail)
        {
            tail=hasTail;origin=transform.localPosition;facing=transform.localRotation;
            foreach(var skin in GetComponentsInChildren<SkinnedMeshRenderer>())
            {skin.updateWhenOffscreen=true;foreach(var joint in skin.bones)if(joint&&!joints.Contains(joint)){joints.Add(joint);bones[joint.name]=joint;}}
            Alias("Spine","mixamorig:Spine");Alias("Head","mixamorig:Head");
            foreach(var s in new[]{"Left","Right"})
            {
                Alias(s+"_UpperArm","mixamorig:"+s+"Arm");Alias(s+"_LowerArm","mixamorig:"+s+"ForeArm");Alias(s+"_Hand","mixamorig:"+s+"Hand");
                Alias(s+"_UpperLeg","mixamorig:"+s+"UpLeg");Alias(s+"_LowerLeg","mixamorig:"+s+"Leg");Alias(s+"_Foot","mixamorig:"+s+"Foot");
            }
            rotations=new Quaternion[joints.Count];for(int i=0;i<joints.Count;i++)rotations[i]=joints[i].localRotation;
        }
        public void Sample(float time)
        {
            if(rotations==null)return;
            for(int i=0;i<joints.Count;i++)joints[i].localRotation=rotations[i];
            float sob=Mathf.Sin(time*9)*2;
            transform.localPosition=origin+Vector3.down*(tail?.10f:.42f);
            transform.localRotation=facing*Quaternion.Euler(0,0,Mathf.Sin(time*3)*1.5f);
            Turn("Spine",18+sob,transform.right);Turn("Head",22-sob*.5f,transform.right); // slumped, head hanging
            if (ReferenceSeated)
            {
                transform.localPosition = origin + Vector3.down * (tail ? .16f : .62f);
                Turn("Spine", -10, transform.right); Turn("Head", -20, transform.right);
            }
            foreach(var side in new[]{"Left_","Right_"})
            {
                float sign=side=="Left_"?-1:1;
                if(!tail){Aim(side+"UpperLeg",side+"LowerLeg",new Vector3(sign*.25f,-.3f,.9f));Aim(side+"LowerLeg",side+"Foot",new Vector3(sign*.1f,-.6f,-.3f));}
                Aim(side+"UpperArm",side+"LowerArm",new Vector3(sign*.20f,-.6f,.75f));
                Aim(side+"LowerArm",side+"Hand",new Vector3(-sign*.25f,.95f,.08f));
                CoverFace(side,FacePosition+transform.forward*.3f+transform.right*(sign*.16f));
                if (ReferenceSeated) CoverFace(side, FacePosition + transform.forward * .40f + transform.right * (sign * .26f) - transform.up * .17f);
            }
        }
        private void CoverFace(string side,Vector3 target)
        {
            if(!bones.TryGetValue(side+"UpperArm",out var upper)||!bones.TryGetValue(side+"LowerArm",out var lower)||!bones.TryGetValue(side+"Hand",out var hand))return;
            Vector3 a=upper.position,delta=target-a;float first=Vector3.Distance(a,lower.position),second=Vector3.Distance(lower.position,hand.position);
            if(first<.001f||second<.001f||delta.sqrMagnitude<1e-6f)return;
            float distance=Mathf.Clamp(delta.magnitude,Mathf.Abs(first-second)+.001f,first+second-.001f);
            Vector3 direction=delta.normalized;
            float along=(first*first-second*second+distance*distance)/(2*distance),height=Mathf.Sqrt(Mathf.Max(0,first*first-along*along));
            Vector3 pole=Vector3.ProjectOnPlane(-transform.up+transform.right*(side=="Left_"?-1:1),direction).normalized;
            Vector3 elbow=a+direction*along+pole*height;
            upper.rotation=Quaternion.FromToRotation(lower.position-a,elbow-a)*upper.rotation;
            lower.rotation=Quaternion.FromToRotation(hand.position-lower.position,a+direction*distance-lower.position)*lower.rotation;
        }
        private void Alias(string name,string imported){if(!bones.ContainsKey(name)&&bones.TryGetValue(imported,out var b))bones[name]=b;}
        private void Turn(string name,float angle,Vector3 axis){if(bones.TryGetValue(name,out var b))b.rotation=Quaternion.AngleAxis(angle,axis)*b.rotation;}
        private void Aim(string name,string end,Vector3 direction)
        {if(bones.TryGetValue(name,out var a)&&bones.TryGetValue(end,out var b)){var from=b.position-a.position;if(from.sqrMagnitude>1e-6f)a.rotation=Quaternion.FromToRotation(from,transform.TransformDirection(direction.normalized))*a.rotation;}}
    }
}
