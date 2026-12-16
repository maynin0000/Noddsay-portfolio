using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Imports the locally authored Blender item library while preserving gameplay prefab roots.</summary>
    public static class ItemBlenderBridge
    {
        private const string ImportFolder = "Assets/_Project/Art/Models/Items/Blender";
        private const string CacheFolder = ImportFolder + "/UnityMeshes";
        private static readonly string[] AppliedItems = ItemAssetBuilder.ModelNames;

        [Serializable] public sealed class Bundle
        {
            public int schemaVersion = 1;
            public string coordinateSystem = "Unity local, Y up, forward +Z";
            public string colorSpace = "UnityGamma";
            public Item[] items;
            public Surface[] materials;
        }
        [Serializable] public sealed class Item { public string name; public Part[] parts; }
        [Serializable] public sealed class Part
        {
            public string name, material;
            public Vector3[] vertices;
            public Color[] colors;
            public bool castShadows, receiveShadows;
            public bool flipFaces;
        }
        [Serializable] public sealed class Surface
        {
            public string name, shader;
            public string baseMap;
            public Color baseColor, emission;
            public float metallic, smoothness;
            public float reflection = .4f, edgeGlow = .32f, highlight = .14f, roughness = .22f;
            public bool glass;
        }

        private static string SourcePath => Path.GetFullPath(Path.Combine(Application.dataPath, "../SourceArt/Items/reference-items-final.import.json"));

        public static bool HasNativeLibrary
        {
            get
            {
                if (!File.Exists(SourcePath)) return false;
                foreach (string name in AppliedItems)
                    if (!File.Exists(ImportFolder + "/" + name + ".fbx")) return false;
                return true;
            }
        }

        [MenuItem("noddsay/Items/Blender/Apply All Four Native FBX")]
        private static void ApplyMenu() => ApplyImportedModels();

        public static void ApplyImportedModels()
        {
            CheckEditMode();
            if (!File.Exists(SourcePath)) throw new FileNotFoundException("Build the native Blender item library or export local mesh sources first.", SourcePath);
            Bundle sources = JsonUtility.FromJson<Bundle>(File.ReadAllText(SourcePath));
            if (sources == null || sources.items == null || sources.materials == null)
                throw new InvalidOperationException("Invalid Blender item import manifest: " + SourcePath);
            foreach (string itemName in AppliedItems)
            {
                if (Array.Find(sources.items, item => item.name == itemName) == null)
                    throw new InvalidOperationException("Missing Blender source record: " + itemName);
                string modelPath = ImportFolder + "/" + itemName + ".fbx";
                if (!File.Exists(modelPath)) throw new FileNotFoundException("Run the native Blender script to export all four models first.", modelPath);
            }
            EnsureFolder(ImportFolder); EnsureFolder(CacheFolder); EnsureFolder(ItemAssetBuilder.MaterialFolder);
            bool linearColors = string.Equals(sources.colorSpace, "Linear", StringComparison.OrdinalIgnoreCase);
            foreach (Surface surface in sources.materials) UpdateMaterial(surface, linearColors);
            foreach (string itemName in AppliedItems)
            {
                Item source = Array.Find(sources.items, item => item.name == itemName);
                if (source == null) throw new InvalidOperationException("Missing Blender source record: " + itemName);
                string modelPath = ImportFolder + "/" + itemName + ".fbx";
                if (!File.Exists(modelPath)) throw new FileNotFoundException("Run the local Blender script first.", modelPath);
                AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
                if (importer == null) throw new InvalidOperationException("FBX importer unavailable: " + modelPath);
                importer.globalScale = 1f;
                importer.useFileScale = true;
                importer.bakeAxisConversion = true;
                importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.CalculateMikk;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.isReadable = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                // Remove obsolete remaps left by earlier model iterations. Only the
                // materials used by this particular model belong in its importer.
                foreach (var remap in importer.GetExternalObjectMap())
                    if (remap.Key.type == typeof(Material)) importer.RemoveRemap(remap.Key);
                var usedMaterials = new HashSet<string>();
                foreach (Part part in source.parts) usedMaterials.Add(part.material);
                foreach (string materialName in usedMaterials)
                {
                    Material material = ExistingMaterial(materialName);
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), materialName), material);
                }
                importer.SaveAndReimport();
                ApplyOne(source, modelPath);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("BLENDER_ITEMS_APPLIED: all four native models and materials; existing prefab root components and pickup colliders preserved.");
        }

        private static void ApplyOne(Item source, string modelPath)
        {
            GameObject importedAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (importedAsset == null) throw new InvalidOperationException("Could not load imported model: " + modelPath);
            GameObject imported = Object.Instantiate(importedAsset);
            imported.hideFlags = HideFlags.HideAndDontSave;
            GameObject contents = null;
            try
            {
                var filters = imported.GetComponentsInChildren<MeshFilter>(true);
                if (filters.Length == 0) throw new InvalidOperationException("FBX contains no meshes: " + modelPath);
                ValidateBounds(source, filters);
                ValidateGlyphColors(source, filters);
                string prefabPath = ItemAssetBuilder.PrefabFolder + "/" + source.name + ".prefab";
                contents = PrefabUtility.LoadPrefabContents(prefabPath);
                Transform oldVisual = contents.transform.Find("Visual");
                if (oldVisual == null) throw new InvalidOperationException("Refusing to replace an item without Visual: " + source.name);
                var visual = new GameObject("Blender Visual staging");
                visual.transform.SetParent(contents.transform, false);
                foreach (MeshFilter filter in filters)
                {
                    Renderer sourceRenderer = filter.GetComponent<Renderer>();
                    if (sourceRenderer == null || filter.sharedMesh == null) continue;
                    Part sourcePart = Array.Find(source.parts, entry => entry.name == filter.name);
                    bool flipFaces = sourcePart != null && sourcePart.flipFaces;
                    Mesh mesh = Object.Instantiate(filter.sharedMesh);
                    mesh.name = source.name + "_Blender_" + SafeName(filter.name);
                    // Flatten FBX transform wrappers into Unity-local geometry. Colors encode
                    // Unity-local glyph-facing directions and must not be transformed or gamma converted.
                    Matrix4x4 matrix = filter.transform.localToWorldMatrix;
                    Matrix4x4 normalMatrix = matrix.inverse.transpose;
                    Vector3[] vertices = mesh.vertices, normals = mesh.normals;
                    for (int i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                    for (int i = 0; i < normals.Length; i++)
                        normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized * (flipFaces ? -1f : 1f);
                    mesh.vertices = vertices;
                    // Blender displays both sides of a lining by default. Its concave
                    // inner surface needs inward winding and normals for URP backface culling.
                    if ((matrix.determinant < 0f) ^ flipFaces)
                    {
                        for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                        {
                            int[] indices = mesh.GetTriangles(submesh);
                            for (int index = 0; index < indices.Length; index += 3)
                            {
                                int swap = indices[index + 1]; indices[index + 1] = indices[index + 2]; indices[index + 2] = swap;
                            }
                            mesh.SetTriangles(indices, submesh);
                        }
                    }
                    if (normals.Length == vertices.Length) mesh.normals = normals; else mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    mesh.RecalculateTangents();
                    string cachePath = CacheFolder + "/" + mesh.name + ".asset";
                    Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(cachePath);
                    if (saved == null) { AssetDatabase.CreateAsset(mesh, cachePath); saved = mesh; }
                    else
                    {
                        // Native mesh setters refresh the GPU buffers; CopySerialized can
                        // leave an existing mesh's rendered data stale until an editor restart.
                        saved.Clear(false);
                        saved.indexFormat = mesh.indexFormat;
                        saved.vertices = mesh.vertices;
                        saved.normals = mesh.normals;
                        saved.tangents = mesh.tangents;
                        saved.uv = mesh.uv;
                        saved.uv2 = mesh.uv2;
                        saved.colors = mesh.colors;
                        saved.subMeshCount = mesh.subMeshCount;
                        for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                            saved.SetTriangles(mesh.GetTriangles(submesh), submesh, false);
                        saved.RecalculateBounds();
                        Object.DestroyImmediate(mesh);
                    }
                    saved.UploadMeshData(false);
                    EditorUtility.SetDirty(saved);
                    AssetDatabase.SaveAssetIfDirty(saved);
                    var part = new GameObject(filter.name);
                    part.transform.SetParent(visual.transform, false);
                    part.AddComponent<MeshFilter>().sharedMesh = saved;
                    MeshRenderer renderer = part.AddComponent<MeshRenderer>();
                    Material[] materials = sourceRenderer.sharedMaterials;
                    for (int m = 0; m < materials.Length; m++)
                    {
                        if (materials[m] == null) throw new InvalidOperationException("FBX material missing on " + filter.name);
                        materials[m] = ExistingMaterial(materials[m].name);
                    }
                    renderer.sharedMaterials = materials;
                    renderer.shadowCastingMode = sourcePart != null && !sourcePart.castShadows ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    renderer.receiveShadows = sourcePart == null || sourcePart.receiveShadows;
                }
                Object.DestroyImmediate(oldVisual.gameObject);
                visual.name = "Visual";
                // Match the established map pickup footprint without changing its trigger.
                // Bounds above are validated against the unscaled Blender export first.
                visual.transform.localScale = Vector3.one * (source.name == "MysteryItemBox" ? ItemAssetBuilder.MysteryBoxVisualScale : 1f);
                PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
                Debug.Log("Applied Blender geometry to " + source.name + " with preserved vertex colours; visual scale " + visual.transform.localScale.x + ".");
            }
            finally
            {
                if (contents != null) PrefabUtility.UnloadPrefabContents(contents);
                Object.DestroyImmediate(imported);
            }
        }

        private static void ValidateBounds(Item source, MeshFilter[] filters)
        {
            Bounds expected = default, actual = default;
            bool firstExpected = true, firstActual = true;
            foreach (Part part in source.parts) foreach (Vector3 vertex in part.vertices)
            {
                if (firstExpected) { expected = new Bounds(vertex, Vector3.zero); firstExpected = false; }
                else expected.Encapsulate(vertex);
            }
            foreach (MeshFilter filter in filters) foreach (Vector3 vertex in filter.sharedMesh.vertices)
            {
                Vector3 point = filter.transform.localToWorldMatrix.MultiplyPoint3x4(vertex);
                if (firstActual) { actual = new Bounds(point, Vector3.zero); firstActual = false; }
                else actual.Encapsulate(point);
            }
            float tolerance = Mathf.Max(.02f, expected.size.magnitude * .01f);
            if (firstExpected || firstActual || Vector3.Distance(expected.min, actual.min) > tolerance || Vector3.Distance(expected.max, actual.max) > tolerance)
                throw new InvalidOperationException("FBX coordinate/scale mismatch for " + source.name + ": expected " + expected + ", imported " + actual + ". Original prefab was not replaced.");
            Debug.Log("FBX coordinates validated for " + source.name + ": " + actual);
        }

        private static void ValidateGlyphColors(Item source, MeshFilter[] filters)
        {
            foreach (MeshFilter filter in filters)
            {
                Part expected = Array.Find(source.parts, entry => entry.name == filter.name);
                if (expected == null || expected.material.IndexOf("Glyph", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var palette = new List<Color>();
                foreach (Color color in expected.colors)
                    if (!palette.Contains(color)) palette.Add(color);
                Color[] actual = filter.sharedMesh.colors;
                if (palette.Count == 0 || actual.Length != filter.sharedMesh.vertexCount)
                    throw new InvalidOperationException("FBX lost the outward-facing glyph mask on " + filter.name);
                foreach (Color color in actual)
                {
                    bool match = false;
                    foreach (Color original in palette)
                    {
                        float error = Mathf.Max(Mathf.Abs(color.r - original.r), Mathf.Abs(color.g - original.g), Mathf.Abs(color.b - original.b));
                        if (error <= 2f / 255f) { match = true; break; }
                    }
                    if (!match) throw new InvalidOperationException("FBX converted glyph mask colors instead of preserving linear values on " + filter.name);
                }
            }
        }

        private static void UpdateMaterial(Surface surface, bool linearColors)
        {
            if (string.IsNullOrEmpty(surface.name)) throw new InvalidOperationException("Blender material record has no name.");
            bool crystal = surface.name == "Ref_ClearAquaGlass";
            bool glyph = surface.name == "Ref_BoxGlyphGold" || surface.name == "Ref_BoxGlyphGlow";
            string shaderName = crystal ? "Noddsay/Items/Clear Crystal" :
                glyph ? "Noddsay/Items/Outward Glyph" : "Universal Render Pipeline/Lit";
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException("Missing item shader: " + shaderName);
            string path = ItemAssetBuilder.MaterialFolder + "/" + surface.name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = surface.name };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader) material.shader = shader;

            // Blender shader inputs are linear; Unity's serialized Color properties
            // are authored in gamma space and converted for a linear project at upload.
            Color baseColor = linearColors ? surface.baseColor.gamma : surface.baseColor;
            Color emission = linearColors ? surface.emission.gamma : surface.emission;
            baseColor.a = surface.baseColor.a;
            emission.a = surface.emission.a;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", baseColor);
            Texture2D baseMap = null;
            if (!string.IsNullOrEmpty(surface.baseMap))
            {
                if (!surface.baseMap.StartsWith("Assets/", StringComparison.Ordinal) || !File.Exists(surface.baseMap))
                    throw new InvalidOperationException("Missing item base-color map: " + surface.baseMap);
                AssetDatabase.ImportAsset(surface.baseMap, ImportAssetOptions.ForceSynchronousImport);
                var textureImporter = (TextureImporter)AssetImporter.GetAtPath(surface.baseMap);
                textureImporter.textureType = TextureImporterType.Default;
                textureImporter.sRGBTexture = true;
                textureImporter.alphaSource = TextureImporterAlphaSource.None;
                textureImporter.wrapMode = TextureWrapMode.Clamp;
                textureImporter.mipmapEnabled = true;
                textureImporter.maxTextureSize = 2048;
                textureImporter.textureCompression = TextureImporterCompression.CompressedHQ;
                textureImporter.SaveAndReimport();
                baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(surface.baseMap);
                if (baseMap == null) throw new InvalidOperationException("Failed to import item texture: " + surface.baseMap);
            }
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", baseMap);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", baseMap);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", surface.metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", surface.smoothness);
            if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", emission);
            bool emissive = Mathf.Max(emission.r, emission.g, emission.b) > 0f;
            material.globalIlluminationFlags = emissive ? MaterialGlobalIlluminationFlags.BakedEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            if (emissive) material.EnableKeyword("_EMISSION"); else material.DisableKeyword("_EMISSION");
            if (!crystal && !glyph)
            {
                material.SetFloat("_Surface", surface.glass ? 1f : 0f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_Cull", (float)CullMode.Back);
                UnityEditor.BaseShaderGUI.SetupMaterialBlendMode(material);
            }
            else if (crystal)
            {
                // Crystal settings live in the final manifest so rebuilding preserves the approved finish.
                material.SetFloat("_Reflection", surface.reflection);
                material.SetFloat("_EdgeGlow", surface.edgeGlow);
                material.SetFloat("_Highlight", surface.highlight);
                material.SetFloat("_Roughness", surface.roughness);
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_ZWrite", 0f);
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        private static Material ExistingMaterial(string name)
        {
            string clean = name.Replace(" (Instance)", string.Empty);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(ItemAssetBuilder.MaterialFolder + "/" + clean + ".mat");
            if (material == null) throw new InvalidOperationException("Missing original URP material: " + clean);
            return material;
        }

        private static string SafeName(string name)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
            return name;
        }

        private static void CheckEditMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode before the Blender round trip.");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) throw new InvalidOperationException("Invalid asset folder: " + path);
            EnsureFolder(parent); AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
