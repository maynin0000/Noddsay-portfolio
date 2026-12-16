using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Editor
{
    /// <summary>Applies the river's gentle leaf wind without changing Synty source materials.</summary>
    public static class JungleRiverFoliageMaterials
    {
        public const string MaterialDirectory = "Assets/_Project/Art/Maps/JungleRiver/Materials/Foliage";
        private const string VendorDirectory = "Assets/Synty/";
        private const string FoliageShaderPath = "Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph";

        /// <summary>
        /// Call after placing the environment and before saving its scene. All LOD renderers
        /// share one persistent project material per source, including after another rebuild.
        /// The shader's local direction keeps Edit mode safe when weather globals are unset.
        /// </summary>
        public static void Apply(Transform environmentRoot, bool recordUndo = true)
        {
            if (environmentRoot == null) throw new ArgumentNullException(nameof(environmentRoot));
            if (EditorUtility.IsPersistent(environmentRoot))
                throw new ArgumentException("Apply foliage wind to a scene instance, not a source prefab.", nameof(environmentRoot));

            var replacements = new Dictionary<Material, Material>();
            foreach (Renderer renderer in environmentRoot.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material source = materials[i];
                    if (source == null || source.shader == null ||
                        AssetDatabase.GetAssetPath(source.shader) != FoliageShaderPath) continue;

                    string sourcePath = AssetDatabase.GetAssetPath(source);
                    if (sourcePath.StartsWith(MaterialDirectory + "/", StringComparison.Ordinal))
                    {
                        // Applying twice must not create a second generation of material copies.
                        if (!replacements.ContainsKey(source))
                        {
                            ConfigureLeafWind(source, recordUndo);
                            replacements.Add(source, source);
                        }
                        continue;
                    }
                    if (!sourcePath.StartsWith(VendorDirectory, StringComparison.Ordinal)) continue;

                    if (!replacements.TryGetValue(source, out Material replacement))
                    {
                        replacement = GetOrCreateMaterial(source, sourcePath);
                        ConfigureLeafWind(replacement, recordUndo);
                        replacements.Add(source, replacement);
                    }
                    materials[i] = replacement;
                    changed = true;
                }

                if (!changed) continue;
                if (recordUndo) Undo.RecordObject(renderer, "Apply gentle jungle wind");
                renderer.sharedMaterials = materials;
                EditorUtility.SetDirty(renderer);
                if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }

        private static Material GetOrCreateMaterial(Material source, string sourcePath)
        {
            EnsureFolder(MaterialDirectory);
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long localId))
                throw new InvalidOperationException("Cannot identify source foliage material: " + sourcePath);

            // The readable source name plus GUID/local ID distinguishes source materials
            // and lets rebuilds reuse each asset without replacing its generated GUID.
            string name = source.name + "_RiverCalm_" + guid.Substring(0, 8) + "_" + localId;
            string path = MaterialDirectory + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;

            material = new Material(source)
            {
                name = name
            };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void ConfigureLeafWind(Material material, bool recordUndo)
        {
            if (recordUndo) Undo.RecordObject(material, "Apply gentle jungle wind");
            // Synty's vertex colors encode R = height, G = leaf-tip fade, B = leaf mask.
            // Its gale bend is independent of the Strong Wind and Wind Twist switches;
            // disabling those switches alone still bends the trunk around its pivot.
            SetFloat(material, "_Use_Vertex_Color_Wind", 1);
            // WeatherControl only updates globals in Play or when gizmos draw.
            // With an unset global direction the vendor graph normalizes a zero
            // rotation axis, hiding foliage even when gale bend is zero. Its
            // local fallback direction is (1, 0, 0) and needs no editor callbacks.
            SetFloat(material, "_Use_Global_Weather_Controller", 0);
            SetFloat(material, "_Gale_Bend", 0);
            SetFloat(material, "_Enable_Strong_Wind", 0);
            SetFloat(material, "_Strong_Wind_Strength", 0);
            SetFloat(material, "_Enable_Wind_Twist", 0);
            SetFloat(material, "_Wind_Twist_Strength", 0);

            // Keep the authored leaf-tip and height masks. No whole-tree translation or
            // rotation remains; these small normal offsets leave bare stems and roots still.
            SetFloat(material, "_Enable_Light_Wind", 1);
            SetFloat(material, "_Light_Wind_Strength", 0.12f);
            SetFloat(material, "_Light_Wind_Y_Strength", 0.12f);
            SetFloat(material, "_Light_Wind_Y_Offset", 0);
            SetFloat(material, "_Light_Wind_Use_Leaf_Fade", 1);
            SetFloat(material, "_Enable_Breeze", 1);
            SetFloat(material, "_Breeze_Strength", 0.06f);
        }

        private static void SetFloat(Material material, string property, float value)
        {
            if (!material.HasProperty(property))
                throw new InvalidOperationException("Expected Synty foliage property is missing: " + property);
            if (Mathf.Approximately(material.GetFloat(property), value)) return;
            material.SetFloat(property, value);
            EditorUtility.SetDirty(material);
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
