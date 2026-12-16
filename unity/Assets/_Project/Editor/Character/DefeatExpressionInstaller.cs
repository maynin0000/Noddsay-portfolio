using System;
using System.IO;
using Noddsay.Nodleihi.Characters;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Produces result-only meshes with a closed, downturned mouth; preserves the original UVs, rig and materials.</summary>
    public static class DefeatExpressionInstaller
    {
        public const string Folder = "Assets/_Project/Art/Characters/Nodleihi/Expressions";

        [MenuItem("noddsay/Characters/Update Result Sad Expressions")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play before updating character expression assets.");
            Directory.CreateDirectory(Folder);
            // Initial art calibration; subsequent edits use each character definition's authored region.
            Vector3[] centers = { new Vector3(0,1.40f,.65f),new Vector3(0,1.45f,.66f),new Vector3(0,1.38f,.69f),
                new Vector3(-.04f,1.40f,.45f),new Vector3(-.03f,1.56f,.60f),new Vector3(0,1.82f,.55f),new Vector3(0,1.365f,.54f),new Vector3(0,1.555f,.47f) };
            Vector3[] sizes = { new Vector3(.34f,.25f,.24f),new Vector3(.40f,.23f,.26f),new Vector3(.23f,.13f,.23f),
                new Vector3(.38f,.23f,.30f),new Vector3(.27f,.22f,.20f),new Vector3(.62f,.18f,.32f),new Vector3(.32f,.13f,.16f),new Vector3(.24f,.12f,.18f) };
            for (int i=0; i<8; i++)
            {
                var d=AssetDatabase.LoadAssetAtPath<NodleihiCharacter>("Assets/_Project/Settings/Characters/Nodleihi/Character"+(i+1).ToString("00")+".asset");
                if (!d || !d.modelPrefab) throw new InvalidOperationException("Missing character definition " + i);
                if (d.defeatMouthRegion.size.sqrMagnitude < .0001f) d.defeatMouthRegion=new Bounds(centers[i],sizes[i]);
                var model=Object.Instantiate(d.modelPrefab);
                try
                {
                    var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();
                    var source=skin.sharedMesh;
                    string path=Folder+"/"+d.characterId+"-sad.asset";
                    var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    bool newAsset = !mesh;
                    if (newAsset) mesh=new Mesh(); else mesh.Clear(false);
                    mesh.name=d.characterId+"-sad";mesh.indexFormat=source.indexFormat;
                    // A clone inherits an FBX's non-readable flag. Build a fresh readable mesh so edits
                    // serialize vertex data correctly in both the Editor and a player build.
                    var v=source.vertices;var b=d.defeatMouthRegion;int changed=0;
                    var weights=source.boneWeights;var bind=source.bindposes;var matrices=new Matrix4x4[bind.Length];
                    for(int bone=0;bone<bind.Length;bone++) matrices[bone]=model.transform.worldToLocalMatrix*skin.bones[bone].localToWorldMatrix*bind[bone];
                    for (int n=0;n<v.Length;n++)
                    {
                        var toModel=model.transform.worldToLocalMatrix*skin.transform.localToWorldMatrix;
                        var p=toModel.MultiplyPoint3x4(v[n]);
                        if (!b.Contains(p)) continue;
                        var q=p-b.center;
                        float x=Mathf.Abs(q.x)/b.extents.x,y=Mathf.Abs(q.y)/b.extents.y,z=Mathf.Abs(q.z)/b.extents.z;
                        float blend=(1-Mathf.SmoothStep(.70f,1,x))*(1-Mathf.SmoothStep(.75f,1,y))*(1-Mathf.SmoothStep(.7f,1,z));
                        // The beard hides the sea king's mouth: inner brow ends rise instead of drawing a mouth on his beard.
                        float target=i==5?p.y+(.07f-.15f*x):b.center.y+b.size.y*(.12f-.55f*x*x)+q.y*.18f;
                        p.y=Mathf.Lerp(p.y,target,blend);
                        if (blend > .001f) changed++;
                        v[n]=toModel.inverse.MultiplyPoint3x4(p);
                    }
                    if (changed < 4) { Object.DestroyImmediate(mesh); throw new InvalidOperationException(d.name+" expression region misses the face."); }
                    // Imported smooth normals cross UV seams; a global RecalculateNormals creates hard facets.
                    mesh.vertices=v;mesh.normals=source.normals;mesh.tangents=source.tangents;
                    mesh.colors=source.colors;mesh.boneWeights=weights;mesh.bindposes=bind;
                    for(int channel=0;channel<8;channel++)
                    {
                        var uv=new System.Collections.Generic.List<Vector4>();source.GetUVs(channel,uv);
                        if(uv.Count>0)mesh.SetUVs(channel,uv);
                    }
                    mesh.subMeshCount=source.subMeshCount;
                    for(int sub=0;sub<source.subMeshCount;sub++)mesh.SetIndices(source.GetIndices(sub),source.GetTopology(sub),sub,false);
                    mesh.RecalculateBounds();
                    if(newAsset)AssetDatabase.CreateAsset(mesh,path);
                    else EditorUtility.SetDirty(mesh);
                    d.defeatExpressionMesh=mesh;
                    EditorUtility.SetDirty(d);Debug.Log("[DefeatExpression] "+d.name+": "+changed+" facial vertices; source model preserved.");
                }
                finally{Object.DestroyImmediate(model);}
            }
            AssetDatabase.SaveAssets();
            foreach(var file in Directory.GetFiles(Folder,"*.asset"))AssetDatabase.ImportAsset(file.Replace('\\','/'),ImportAssetOptions.ForceUpdate);
        }
        private static Matrix4x4 SkinMatrix(BoneWeight weights,Matrix4x4[] bones)
        {
            var matrix=Matrix4x4.zero;
            for(int j=0;j<16;j++) matrix[j]=bones[weights.boneIndex0][j]*weights.weight0+bones[weights.boneIndex1][j]*weights.weight1
                +bones[weights.boneIndex2][j]*weights.weight2+bones[weights.boneIndex3][j]*weights.weight3;
            return matrix;
        }
    }
}
