using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Linq;
using System.Collections.Generic;
using Noddsay.Desert;
namespace Noddsay.Editor
{
    public static class DesertOrnateChests
    {
        private static Bounds BoundsOf(GameObject g)
        {
            var rs=g.GetComponentsInChildren<Renderer>().Where(r=>r.enabled && !(r is ParticleSystemRenderer)).ToArray();
            var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);return b;
        }
        public static void Apply()
        {
            if(EditorApplication.isPlaying || GameObject.Find("Featured open jewel chests"))throw new System.InvalidOperationException("Exit Play; add once.");
            var cave=GameObject.Find("Desert underground | grand treasure cavern");
            var occupied=Object.FindObjectsByType<Transform>().Where(t=>t.name.ToLower().Contains("chest") && t.GetComponentsInChildren<Renderer>().Length>0 && t.childCount<10).Select(t=>BoundsOf(t.gameObject)).ToList();
            var parent=new GameObject("Featured open jewel chests");parent.transform.SetParent(cave.transform);Undo.RegisterCreatedObjectUndo(parent,"Add ornate open chests");
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/POLY STYLE - Fantasy Treasure Chest/Fantasy Treasure Chest_URP/Prefabs/Chest/Treasure_Chest_5b.prefab");
            int placed=0;
            foreach(float preferred in new[]{90f,126f,169f,219f})
            {
                var g=(GameObject)PrefabUtility.InstantiatePrefab(source);g.name="Featured | open pink and gold jewel chest";g.transform.SetParent(parent.transform);
                foreach(var c in g.GetComponentsInChildren<Collider>())c.enabled=false;
                foreach(var r in g.GetComponentsInChildren<Renderer>()){var mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++)mats[i]=DesertUndergroundBuilder.CopyMaterial(mats[i]);r.sharedMaterials=mats;PrefabUtility.RecordPrefabInstancePropertyModifications(r);}
                var original=BoundsOf(g);g.transform.localScale*=4f/Mathf.Max(original.size.x,original.size.z);
                bool found=false;
                for(int trial=0;trial<80 && !found;trial++)
                {
                    float l=preferred+(trial/4)*.85f-6;
                    int side=trial%2==0?-1:1;
                    float offset=trial%4<2?8.1f:10.4f;
                    float d=DesertLoopCourse.FromLegacy(l);
                    var right=DesertLoopCourse.Right(d);
                    var facing=(-right*side-Vector3.ProjectOnPlane(DesertLoopCourse.Tangent(d),Vector3.up)*.35f).normalized;
                    // This imported chest opens towards its local -Z.
                    g.transform.rotation=Quaternion.LookRotation(-facing);
                    var b=BoundsOf(g);var p=DesertLoopCourse.At(d)+right*(side*offset);
                    g.transform.position+=new Vector3(p.x-b.center.x,p.y+.12f-b.min.y,p.z-b.center.z);
                    b=BoundsOf(g);var probe=b;probe.Expand(.65f);
                    if(occupied.Any(o=>o.Intersects(probe)))continue;
                    found=true;occupied.Add(b);
                }
                if(!found){Object.DestroyImmediate(g);continue;}
                var local=new Bounds();bool first=true;
                foreach(var f in g.GetComponentsInChildren<MeshFilter>())
                {
                    var b=f.sharedMesh.bounds;
                    for(int k=0;k<8;k++){var p=b.center+Vector3.Scale(b.extents,new Vector3((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1));p=g.transform.InverseTransformPoint(f.transform.TransformPoint(p));if(first){local=new Bounds(p,Vector3.zero);first=false;}else local.Encapsulate(p);}
                }
                var collider=g.AddComponent<BoxCollider>();collider.center=local.center;collider.size=local.size;
                var glow=new GameObject("Warm treasure reflection");glow.transform.SetParent(g.transform);
                glow.transform.position=BoundsOf(g).center-g.transform.forward*2+Vector3.up*2;
                var light=glow.AddComponent<Light>();light.type=LightType.Point;light.color=new Color(1,.78f,.46f);light.intensity=5;light.range=7;
                PrefabUtility.RecordPrefabInstancePropertyModifications(g.transform);placed++;
            }
            EditorSceneManager.MarkSceneDirty(cave.scene);EditorSceneManager.SaveScene(cave.scene);
            Debug.Log("Featured open jewel chests added: "+placed);
        }
    }
}

