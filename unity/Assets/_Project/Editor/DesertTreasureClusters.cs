using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Noddsay.Desert;
namespace Noddsay.Editor {
public static class DesertTreasureClusters {
static System.Random rng;
static float R(float a,float b)=>Mathf.Lerp(a,b,(float)rng.NextDouble());
static Bounds BoundsOf(GameObject g){Bounds b=new Bounds();bool first=true;foreach(var r in g.GetComponentsInChildren<Renderer>()){if(!r.enabled||r.name.Contains("_COLL"))continue;if(first){b=r.bounds;first=false;}else b.Encapsulate(r.bounds);}return b;}
static GameObject Place(GameObject source,Transform parent,string name,float s,float side,float width,Material material=null,bool coin=false){
var g=(GameObject)PrefabUtility.InstantiatePrefab(source);g.name=name;g.transform.SetParent(parent);
foreach(var r in g.GetComponentsInChildren<Renderer>()){if(r.name.Contains("_COLL")){r.enabled=false;continue;}var m=r.sharedMaterials;for(int i=0;i<m.Length;i++)m[i]=material?material:DesertUndergroundBuilder.CopyMaterial(m[i]);r.sharedMaterials=m;PrefabUtility.RecordPrefabInstancePropertyModifications(r);}
foreach(var c in g.GetComponentsInChildren<Collider>())c.enabled=false;
if(coin){var b0=BoundsOf(g);var size=b0.size;var axis=size.x<size.y&&size.x<size.z?Vector3.right:size.y<size.z?Vector3.up:Vector3.forward;g.transform.rotation=Quaternion.FromToRotation(axis,Vector3.up)*g.transform.rotation;}
g.transform.rotation=Quaternion.AngleAxis(R(0,360),Vector3.up)*g.transform.rotation;
var b=BoundsOf(g);g.transform.localScale*=width/Mathf.Max(b.size.x,b.size.z);b=BoundsOf(g);
float d=DesertLoopCourse.FromLegacy(s);var right=DesertLoopCourse.Right(d);
float radius=Mathf.Abs(right.x)*b.extents.x+Mathf.Abs(right.z)*b.extents.z;
float offset=Mathf.Sign(side)*Mathf.Clamp(Mathf.Abs(side),3.5f+radius,10.6f-radius);
var p=DesertLoopCourse.At(d)+right*offset;g.transform.position+=new Vector3(p.x-b.center.x,p.y+.14f-b.min.y,p.z-b.center.z);
PrefabUtility.RecordPrefabInstancePropertyModifications(g.transform);return g;
}
public static void Apply(){
if(EditorApplication.isPlaying)throw new System.Exception("Exit Play");
var hall=GameObject.Find("Desert underground | long treasure gallery");if(GameObject.Find("Treasure cave | organic clusters"))throw new System.Exception("Already applied");
rng=new System.Random(11042026);
var root=new GameObject("Treasure cave | organic clusters");Undo.RegisterCreatedObjectUndo(root,"Treasure dressing");root.transform.SetParent(hall.transform);
foreach(Transform t in hall.transform){if(t.name.StartsWith("POLY STYLE |")||t.name.StartsWith("Treasure Set |")||t.name.StartsWith("Basic Treasure Coins |")||t.name=="Scattered royal gem"){Undo.RecordObject(t.gameObject,"Archive regular treasure");t.gameObject.SetActive(false);}}
const string art="Assets/_Project/Art/Maps/DesertCarpet/PharaohCoin/";
var mat=new Material(Shader.Find("Noddsay/Desert/Underground Lit"));mat.name="Pharaoh coin local gold";mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(art+"Color.jpg"));mat.SetColor("_BaseColor",Color.white);mat.SetColor("_EmissionColor",new Color(.06f,.035f,.002f));mat.SetFloat("_Smoothness",.7f);AssetDatabase.CreateAsset(mat,art+"PharaohGold.mat");
var coin=AssetDatabase.LoadAssetAtPath<GameObject>(art+"PharaohCoin.fbx");
var pile=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/REAL_DEDICATED/BasicTreasureCoins/Prefabs/CoinPile_Gold.prefab");
var skull=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Synty/PolygonGeneric/Prefabs/Props/SM_Gen_Prop_Skull_01.prefab");
var gemMaterials=new Material[3];string[] names={"Deep sapphire","Deep emerald","Deep ruby"};
for(int k=0;k<3;k++){gemMaterials[k]=new Material(Shader.Find("Noddsay/Desert/Underground Lit"));Color c=k==0?new Color(.03f,.25f,1):k==1?new Color(.02f,.8f,.35f):new Color(1,.04f,.15f);gemMaterials[k].SetColor("_BaseColor",c);gemMaterials[k].SetColor("_EmissionColor",c*.25f);AssetDatabase.CreateAsset(gemMaterials[k],art+names[k]+".mat");}
for(int cluster=0;cluster<22;cluster++){
float s=78+cluster*7.3f+R(-3,3),side=(cluster%3==0?-1:1)*R(7,8.4f);
string cp="Assets/POLY STYLE - Fantasy Treasure Chest/Fantasy Treasure Chest_URP/Prefabs/Chest/Treasure_Chest_"+(cluster%5+1)+(cluster%2==0?"b":"c")+".prefab";
Place(AssetDatabase.LoadAssetAtPath<GameObject>(cp),root.transform,"Grand treasure chest",s,side,R(2.8f,3.8f));
for(int j=0;j<rng.Next(2,5);j++)Place(pile,root.transform,"Spilled gold mound",s+R(-4,4),side+R(-1,1),R(2.5f,4.4f));
if(cluster%2==0)Place(skull,root.transform,"Ancient guardian skull",s+R(-3,3),side,R(.8f,1.3f));
for(int j=0;j<7;j++)Place(coin,root.transform,"Pharaoh gold coin",s+R(-5,5),Mathf.Sign(side)*R(4.2f,9),R(.45f,.85f),mat,true);
for(int j=0;j<4;j++){float d=DesertLoopCourse.FromLegacy(s+R(-4,4));var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name="Large cut jewel";g.transform.SetParent(root.transform);Object.DestroyImmediate(g.GetComponent<Collider>());float z=R(.45f,.95f);g.transform.localScale=new Vector3(z,z*1.5f,z);g.transform.rotation=Quaternion.Euler(0,R(0,360),45);g.GetComponent<Renderer>().sharedMaterial=gemMaterials[rng.Next(3)];var b=BoundsOf(g);var p=DesertLoopCourse.At(d)+DesertLoopCourse.Right(d)*Mathf.Sign(side)*R(5.3f,9);g.transform.position=new Vector3(p.x,p.y+.15f+b.extents.y,p.z);}
}
for(int i=0;i<60;i++)Place(coin,root.transform,"Loose roadside pharaoh coin",R(62,250),(i%2==0?1:-1)*R(4.1f,5.8f),R(.35f,.65f),mat,true);
EditorSceneManager.MarkSceneDirty(hall.scene);EditorSceneManager.SaveScene(hall.scene);AssetDatabase.SaveAssets();Debug.Log("Organic treasure dressing saved: "+root.transform.childCount+" props");
}
}
}
