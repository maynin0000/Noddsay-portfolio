using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Nodleihi.Editor
{
    public static class NodleihiVictoryTrophyBuilder
    {
        public const string Folder = "Assets/_Project/Art/Props/Nodleihi/VictoryTrophy";
        public const string PrefabPath = "Assets/_Project/Prefabs/Props/Nodleihi/SharedVictoryTrophy.prefab";
        public static GameObject EnsurePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing) return existing;
            Directory.CreateDirectory(Folder);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var gold = new Material(shader) { name = "Victory Gold" };
            gold.color = new Color(1, .69f, .17f); gold.SetFloat("_Metallic", .65f); gold.SetFloat("_Smoothness", .75f);
            var black = new Material(shader) { name = "Trophy Base" };
            black.color = new Color(.025f, .045f, .06f); black.SetFloat("_Smoothness", .55f);
            AssetDatabase.CreateAsset(gold, Folder + "/VictoryGold.mat");
            AssetDatabase.CreateAsset(black, Folder + "/TrophyBase.mat");
            var cup = new GameObject("SharedVictoryTrophy");
            var meshes = new List<UnityEngine.Mesh>();
            try {
            AddLathe(cup.transform, "Black plinth", new[]{new Vector2(.12f,0),new Vector2(.14f,.03f),new Vector2(.12f,.12f),new Vector2(0,.12f)}, black, meshes);
            AddLathe(cup.transform, "Golden foot and stem", new[]{new Vector2(0,.12f),new Vector2(.15f,.12f),new Vector2(.15f,.15f),new Vector2(.09f,.18f),new Vector2(.045f,.22f),new Vector2(.045f,.3f),new Vector2(.1f,.33f)}, gold, meshes);
            AddLathe(cup.transform, "Golden cup", new[]{new Vector2(.07f,.3f),new Vector2(.12f,.33f),new Vector2(.18f,.39f),new Vector2(.21f,.47f),new Vector2(.23f,.62f),new Vector2(.25f,.65f),new Vector2(.25f,.68f),new Vector2(.22f,.68f),new Vector2(.21f,.62f),new Vector2(.18f,.46f),new Vector2(.1f,.38f),new Vector2(0,.37f)}, gold, meshes);
            for (int side = -1; side <= 1; side += 2) AddHandle(cup.transform, side, gold, meshes);

                for(int i=0;i<meshes.Count;i++) {
                    meshes[i].name = "TrophyPart" + i;
                    AssetDatabase.CreateAsset(meshes[i], Folder + "/TrophyPart" + i + ".asset");
                }
                var prefab = PrefabUtility.SaveAsPrefabAsset(cup, PrefabPath);
                AssetDatabase.SaveAssets();
                return prefab;
            }
            finally { Object.DestroyImmediate(cup); }
        }
    private static void AddLathe(Transform parent,string name,Vector2[] profile,Material material,List<UnityEngine.Mesh> owned)
    {
        const int steps=48;
        var vertices=new List<Vector3>(); var triangles=new List<int>();
        for(int y=0;y<profile.Length;y++)for(int a=0;a<=steps;a++)
        { float t=a*Mathf.PI*2/steps; vertices.Add(new Vector3(Mathf.Cos(t)*profile[y].x,profile[y].y,Mathf.Sin(t)*profile[y].x)); }
        for(int y=0;y<profile.Length-1;y++)for(int a=0;a<steps;a++)
        {int n=y*(steps+1)+a; triangles.AddRange(new[]{n,n+steps+1,n+1,n+1,n+steps+1,n+steps+2});}
        var mesh=new UnityEngine.Mesh {name=name};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();owned.Add(mesh);
        var g=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(parent,false);
        g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<MeshRenderer>().sharedMaterial=material;
    }
    private static void AddHandle(Transform parent,int side,Material material,List<UnityEngine.Mesh> owned)
    {
        const int rings=36,sides=10;var v=new List<Vector3>();var tris=new List<int>();
        for(int i=0;i<=rings;i++)for(int j=0;j<=sides;j++)
        {
            float a=i*Mathf.PI*2/rings,b=j*Mathf.PI*2/sides;
            v.Add(new Vector3(side*(.23f+(.14f+.027f*Mathf.Cos(b))*Mathf.Cos(a)),.5f+(.16f+.027f*Mathf.Cos(b))*Mathf.Sin(a),.027f*Mathf.Sin(b)));
        }
        for(int i=0;i<rings;i++)for(int j=0;j<sides;j++)
        {int n=i*(sides+1)+j; if(side>0)tris.AddRange(new[]{n,n+1,n+sides+1,n+1,n+sides+2,n+sides+1});else tris.AddRange(new[]{n,n+sides+1,n+1,n+1,n+sides+1,n+sides+2});}
        var mesh=new UnityEngine.Mesh();mesh.SetVertices(v);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();owned.Add(mesh);
        var g=new GameObject("Gold handle",typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(parent,false);
        g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<MeshRenderer>().sharedMaterial=material;
    }

    }
}
