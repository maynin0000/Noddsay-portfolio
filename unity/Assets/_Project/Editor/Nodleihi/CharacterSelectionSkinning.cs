using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Closes split skinning seams in the sea king's relaxed preview pose.</summary>
    public static class CharacterSelectionSkinning
    {
        private const string MeshPath = "Assets/_Project/Art/UI/Nodleihi/CharacterSelection/Char06PreviewSkin.asset";
        private const string PrefabPath = "Assets/_Project/Prefabs/Characters/Nodleihi/Models/Char06.prefab";

        public static void Ensure()
        {
            string path = NodleihiCharacterInstaller.ModelPath(6);
            string version = "preview-skin-seams-v1:" + AssetDatabase.GetAssetDependencyHash(path);
            var outputImporter = AssetImporter.GetAtPath(MeshPath);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (existing && outputImporter && outputImporter.userData == version)
            {
                BindPreview(existing);
                return;
            }
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            bool readable = importer.isReadable;
            byte[] importSettings = File.ReadAllBytes(path + ".meta");
            try
            {
                if (!readable) { importer.isReadable = true; importer.SaveAndReimport(); }
                Repair(path);
            }
            finally
            {
                if (!readable)
                {
                    // SaveAndReimport also expands automatic Humanoid metadata; restore it byte for byte.
                    File.WriteAllBytes(path + ".meta", importSettings);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                }
            }
            outputImporter = AssetImporter.GetAtPath(MeshPath);
            outputImporter.userData = version;
            outputImporter.SaveAndReimport();
        }
        private static void Repair(string path)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path)
                .GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh;
            var positions = source.vertices;
            var weights = source.boneWeights;
            if (positions.Length != source.vertexCount || positions.Length == 0 || weights.Length != positions.Length)
                throw new System.InvalidOperationException("Cannot read the complete character preview skin.");
            using (var counts = source.GetBonesPerVertex())
                if (counts.ToArray().Any(count => count > 4))
                    throw new System.InvalidOperationException("Preview seam repair requires a four-weight source mesh.");
            var groups = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < positions.Length; i++)
            {
                var p = positions[i];
                var key = new Vector3Int(Mathf.RoundToInt(p.x*100000), Mathf.RoundToInt(p.y*100000), Mathf.RoundToInt(p.z*100000));
                if (!groups.TryGetValue(key, out var group)) groups.Add(key, group = new List<int>());
                group.Add(i);
            }
            foreach (var group in groups.Values)
            {
                if (group.Count < 2 || group.All(i => weights[i].Equals(weights[group[0]]))) continue;
                var combined = new Dictionary<int, float>();
                foreach (int i in group)
                {
                    var w = weights[i];
                    Accumulate(combined, w.boneIndex0, w.weight0);
                    Accumulate(combined, w.boneIndex1, w.weight1);
                    Accumulate(combined, w.boneIndex2, w.weight2);
                    Accumulate(combined, w.boneIndex3, w.weight3);
                }
                var strongest = combined.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(4).ToArray();
                float sum = strongest.Sum(x => x.Value);
                if (sum <= 0) continue;
                var indices = new int[4]; var values = new float[4];
                for (int i = 0; i < strongest.Length; i++) { indices[i] = strongest[i].Key; values[i] = strongest[i].Value/sum; }
                var common = new BoneWeight
                {
                    boneIndex0=indices[0],boneIndex1=indices[1],boneIndex2=indices[2],boneIndex3=indices[3],
                    weight0=values[0],weight1=values[1],weight2=values[2],weight3=values[3]
                };
                foreach (int i in group) weights[i] = common;
            }
            // Copy vertex positions, UVs, normals, tangents, topology and bind poses unchanged.
            var repaired = Object.Instantiate(source);
            repaired.name = "Char06PreviewSkin";
            repaired.boneWeights = weights;
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (saved)
            {
                EditorUtility.CopySerialized(repaired, saved);
                Object.DestroyImmediate(repaired);
                EditorUtility.SetDirty(saved); AssetDatabase.SaveAssetIfDirty(saved);
            }
            else { AssetDatabase.CreateAsset(repaired, MeshPath); saved = repaired; }
            BindPreview(saved);
        }
        private static void BindPreview(Mesh mesh)
        {
            var prefab = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var skin = prefab.GetComponentInChildren<SkinnedMeshRenderer>();
                if (skin.sharedMesh != mesh)
                {
                    skin.sharedMesh = mesh;
                    PrefabUtility.SaveAsPrefabAsset(prefab, PrefabPath);
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }
        }
        private static void Accumulate(Dictionary<int,float> totals,int bone,float weight)
        {
            if (weight <= 0) return;
            totals.TryGetValue(bone, out float value);
            totals[bone] = value + weight;
        }
    }
}
