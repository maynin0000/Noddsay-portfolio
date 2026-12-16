using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Noddsay.Desert;
using System.Collections.Generic;
namespace Noddsay.Editor {
public static class DesertEntranceSand {
const string Folder="Assets/_Project/Art/Maps/DesertCarpet/Underground/Cavern/";
public static void Apply(){
if(EditorApplication.isPlaying)throw new System.InvalidOperationException("Exit Play.");
var go=GameObject.Find("Cavern rock dome");var filter=go.GetComponent<MeshFilter>();var renderer=go.GetComponent<MeshRenderer>();
if(AssetDatabase.GetAssetPath(filter.sharedMesh).EndsWith("CavernDomeEntranceBlend.asset"))throw new System.InvalidOperationException("Entrance transition already applied.");
var mesh=Object.Instantiate(filter.sharedMesh);mesh.name="Cavern dome with continuous entrance sand";
var v=mesh.vertices;var uv=new Vector2[v.Length];var route=new Vector2[v.Length];var floors=new HashSet<int>();
foreach(int s in new[]{0,2})foreach(int i in mesh.GetTriangles(s))floors.Add(i);
foreach(int vertex in floors){
Vector3 world=go.transform.TransformPoint(v[vertex]);float best=float.MaxValue,distance=0,legacy=45,across=0;
for(int i=0;i<DesertLoopCourse.Samples;i++){
if(DesertLoopCourse.LegacyDistances[i+1]<45||DesertLoopCourse.LegacyDistances[i]>265)continue;
Vector3 a=DesertLoopCourse.Points[i],delta=DesertLoopCourse.Points[i+1]-a;
float t=Mathf.Clamp01(((world.x-a.x)*delta.x+(world.z-a.z)*delta.z)/(delta.x*delta.x+delta.z*delta.z));
Vector3 p=a+delta*t;float sq=(new Vector2(world.x-p.x,world.z-p.z)).sqrMagnitude;
if(sq>=best)continue;best=sq;distance=Mathf.Lerp(DesertLoopCourse.Distances[i],DesertLoopCourse.Distances[i+1],t);legacy=Mathf.Lerp(DesertLoopCourse.LegacyDistances[i],DesertLoopCourse.LegacyDistances[i+1],t);across=Vector3.Dot(world-p,DesertLoopCourse.Right(distance));
}
legacy=Mathf.Clamp(legacy,45,265);float width=DesertLoopCourse.Width(distance);
uv[vertex]=new Vector2(.5f+across/(2*width),distance/20);route[vertex]=new Vector2(legacy,across/width);
float outside=1-Mathf.SmoothStep(0,1,Mathf.Min(legacy-45,265-legacy)/20);
v[vertex]-=Vector3.up*.045f*outside;
}
mesh.vertices=v;mesh.uv2=uv;mesh.SetUVs(2,new List<Vector2>(route));mesh.RecalculateNormals();mesh.RecalculateBounds();
AssetDatabase.CreateAsset(mesh,Folder+"CavernDomeEntranceBlend.asset");Undo.RecordObject(filter,"Blend cave entrance floor");filter.sharedMesh=mesh;
var materials=renderer.sharedMaterials;var exterior=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Maps/DesertCarpet/PackedTrackSand.mat");
for(int j=0;j<materials.Length;j++){if(j==1)continue;var old=materials[j];var m=new Material(exterior){name=old.name+" gradual entrance"};m.shader=Shader.Find("Noddsay/Desert/Cavern Sand Transition");m.SetColor("_RoomColor",old.GetColor("_BaseColor"));m.SetFloat("_Ambient",old.GetFloat("_Ambient"));AssetDatabase.CreateAsset(m,Folder+"EntranceSand"+j+".mat");materials[j]=m;}
Undo.RecordObject(renderer,"Smooth sand shading");renderer.sharedMaterials=materials;EditorSceneManager.MarkSceneDirty(go.scene);EditorSceneManager.SaveScene(go.scene);AssetDatabase.SaveAssets();Debug.Log("Cave sand transition applied to "+floors.Count+" floor vertices; walls and collision retained.");
}}}

