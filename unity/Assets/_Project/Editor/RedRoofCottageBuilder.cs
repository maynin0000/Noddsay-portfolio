using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Imports the reference-guided cottage's real geometry; never rebuilds a game map.</summary>
    public static class RedRoofCottageBuilder
    {
        public const string Art = "Assets/_Project/Art/Props/RedRoofCottage";
        public const string Prefab = "Assets/_Project/Prefabs/Environment/RedRoofCottage.prefab";
        public const string PreviewScene = "Assets/_Project/Scenes/Sandbox/Sandbox_RedRoofCottage.unity";
        private const string Source = "SourceArt/Architecture/RedRoofCottage/mesh-data.json";
        private const string Output = "output/models/red-roof-cottage";
        [Serializable] private sealed class ModelData { public string name; public ColorData[] materials; public PartData[] parts; }
        [Serializable] private sealed class ColorData { public string name; public float[] color; public float roughness, metallic; }
        [Serializable] private sealed class PartData { public string name; public float[] positions, normals, uvs; public SubmeshData[] submeshes; }
        [Serializable] private sealed class SubmeshData { public int material; public int[] indices; }

        [MenuItem("noddsay/Art/Build Red Roof Cottage")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play before building art assets.");
            var model = JsonUtility.FromJson<ModelData>(File.ReadAllText(Source));
            if (model?.parts == null || model.parts.Length != 8) throw new InvalidDataException("Expected the cottage's eight mesh parts.");
            Folder(Art); Folder(Art + "/Meshes"); Folder(Art + "/Materials");
            Directory.CreateDirectory(Output);
            var palette = BuildPalette(model.materials);
            var opaque = PaletteMaterial("Cottage_Palette", palette, .16f);
            var glazing = PaletteMaterial("Cottage_Glass", palette, .65f);
            var root = new GameObject("RedRoofCottage") { isStatic = true };
            int triangles = 0, vertices = 0;
            GameObject asset;
            try
            {
                foreach (var part in model.parts)
                {
                    var positions = Vectors(part.positions); var normals = Vectors(part.normals);
                    if (positions.Length != normals.Length || positions.Any(p => !Finite(p))) throw new InvalidDataException(part.name);
                    var uv = new Vector2[positions.Length];
                    var solid = new List<int>(); var glass = new List<int>();
                    foreach (var sub in part.submeshes)
                    {
                        var textureUv = new Vector2((sub.material % 8 + .5f) / 8f, (sub.material / 8 + .5f) / 4f);
                        foreach (int index in sub.indices)
                        {
                            if (index < 0 || index >= positions.Length) throw new InvalidDataException("Invalid mesh index.");
                            uv[index] = textureUv;
                        }
                        (model.materials[sub.material].name.StartsWith("Glass_", StringComparison.Ordinal) ? glass : solid).AddRange(sub.indices);
                    }
                    string path = Art + "/Meshes/" + part.name + ".asset";
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (!mesh) { mesh = new Mesh { name = part.name }; AssetDatabase.CreateAsset(mesh, path); }
                    mesh.Clear(); mesh.indexFormat = positions.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                    mesh.vertices = positions; mesh.normals = normals; mesh.uv = uv;
                    mesh.subMeshCount = glass.Count > 0 ? 2 : 1;
                    mesh.SetTriangles(solid, 0); if (glass.Count > 0) mesh.SetTriangles(glass, 1);
                    mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
                    var child = new GameObject(part.name, typeof(MeshFilter), typeof(MeshRenderer)) { isStatic = true };
                    child.transform.SetParent(root.transform, false);
                    child.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = child.GetComponent<MeshRenderer>();
                    renderer.sharedMaterials = glass.Count > 0 ? new[] { opaque, glazing } : new[] { opaque };
                    renderer.shadowCastingMode = ShadowCastingMode.On; renderer.receiveShadows = true;
                    triangles += (solid.Count + glass.Count) / 3; vertices += positions.Length;
                }
                Collision(root.transform, "Walls collision", new Vector3(0, 1.64f, 0), new Vector3(5.96f, 3.28f, 6.04f));
                Collision(root.transform, "Lower step collision", new Vector3(0, .12f, -3.57f), new Vector3(1.94f, .24f, .88f));
                Collision(root.transform, "Upper step collision", new Vector3(0, .355f, -3.18f), new Vector3(1.64f, .23f, .66f));
                float roofAngle = Mathf.Atan2(2.28f, 3.35f) * Mathf.Rad2Deg;
                for (int side = -1; side <= 1; side += 2)
                {
                    var roof = Collision(root.transform, side < 0 ? "Left roof collision" : "Right roof collision",
                        new Vector3(side * 1.675f, 4.43f, 0), new Vector3(4.12f, .27f, 6.78f));
                    roof.transform.localRotation = Quaternion.Euler(0, 0, -side * roofAngle);
                }
                Collision(root.transform, "Chimney collision", new Vector3(1.79f, 5.14f, 1.87f), new Vector3(.86f, 2f, .88f));
                Folder(Path.GetDirectoryName(Prefab)?.Replace('\\', '/'));
                asset = PrefabUtility.SaveAsPrefabAsset(root, Prefab);
            }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
            Validate(asset, triangles, vertices);
            MakePreview(asset);
            AssetDatabase.ExportPackage(new[] { Art, Prefab, PreviewScene }, Path.GetFullPath(Output + "/RedRoofCottage.unitypackage"), ExportPackageOptions.Recurse);
            Selection.activeObject = asset; EditorGUIUtility.PingObject(asset);
            Debug.Log($"[RedRoofCottage] READY: {Prefab}; {triangles:N0} triangles, {vertices:N0} vertices, 8 renderers, 2 shared URP materials, 6 box colliders.");
        }

        private static Texture2D BuildPalette(ColorData[] colors)
        {
            var texture = new Texture2D(8, 4, TextureFormat.RGBA32, false, false);
            var pixels = Enumerable.Repeat(Color.white, 32).ToArray();
            for (int i = 0; i < colors.Length; i++) pixels[i] = new Color(colors[i].color[0], colors[i].color[1], colors[i].color[2], 1);
            texture.SetPixels(pixels); texture.Apply();
            string path = Art + "/Materials/Cottage_Palette.png";
            File.WriteAllBytes(path, texture.EncodeToPNG()); Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = true; importer.mipmapEnabled = false; importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp; importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material PaletteMaterial(string name, Texture2D palette, float smoothness)
        {
            string path = Art + "/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new InvalidOperationException("The cottage requires the project's URP Lit shader.");
            if (!material) { material = new Material(shader) { name = name }; AssetDatabase.CreateAsset(material, path); }
            material.shader = shader; material.SetColor("_BaseColor", Color.white); material.SetTexture("_BaseMap", palette);
            material.SetFloat("_Smoothness", smoothness); material.SetFloat("_Metallic", 0); EditorUtility.SetDirty(material);
            return material;
        }

        private static GameObject Collision(Transform parent, string name, Vector3 centre, Vector3 size)
        {
            var go = new GameObject(name, typeof(BoxCollider)) { isStatic = true };
            go.transform.SetParent(parent, false); go.transform.localPosition = centre; go.GetComponent<BoxCollider>().size = size;
            return go;
        }

        private static void Validate(GameObject asset, int triangles, int vertices)
        {
            var renderers = asset.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length != 8 || renderers.Any(r => r.sharedMaterials.Any(m => !m || !m.shader.isSupported))) throw new InvalidDataException("Missing mesh material or shader.");
            if (asset.GetComponentsInChildren<BoxCollider>(true).Length != 6) throw new InvalidDataException("Missing cottage colliders.");
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var mesh in asset.GetComponentsInChildren<MeshFilter>(true)) bounds.Encapsulate(mesh.sharedMesh.bounds);
            if (Mathf.Abs(bounds.min.y) > .001f || bounds.size.y < 6 || bounds.size.x < 7) throw new InvalidDataException("Unexpected model bounds/pivot.");
            File.WriteAllText(Output + "/unity-validation.json", $"{{\"prefab\":\"{Prefab}\",\"triangles\":{triangles},\"vertices\":{vertices},\"renderers\":8,\"sharedMaterials\":2,\"boxColliders\":6,\"units\":\"metres\",\"entrance\":\"-Z\",\"height\":{bounds.size.y.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"missingMaterials\":0}}");
        }

        private static void MakePreview(GameObject asset)
        {
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                PrefabUtility.InstantiatePrefab(asset, scene);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.name = "Preview ground"; floor.transform.localScale = Vector3.one * 4;
                floor.transform.position = Vector3.down * .035f;
                string groundPath = Art + "/Materials/Preview_Ground.mat";
                var ground = AssetDatabase.LoadAssetAtPath<Material>(groundPath);
                if (!ground) { ground = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Preview_Ground" }; AssetDatabase.CreateAsset(ground, groundPath); }
                ground.SetColor("_BaseColor", new Color(.86f, .88f, .86f)); ground.SetFloat("_Smoothness", .05f); EditorUtility.SetDirty(ground);
                floor.GetComponent<Renderer>().sharedMaterial = ground;
                var sun = new GameObject("Preview sunlight", typeof(Light));
                sun.transform.rotation = Quaternion.Euler(48, -35, 0);
                var light = sun.GetComponent<Light>(); light.type = LightType.Directional; light.intensity = 2.2f; light.shadows = LightShadows.Soft;
                var cameraObject = new GameObject("Cottage preview camera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.86f, .90f, .92f); camera.nearClipPlane = .1f; camera.farClipPlane = 100;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(.72f, .78f, .83f); RenderSettings.ambientEquatorColor = new Color(.54f, .57f, .55f); RenderSettings.ambientGroundColor = new Color(.35f, .32f, .28f);
                RenderSettings.skybox = null;
                camera.transform.position = new Vector3(11, 8, -13); camera.transform.LookAt(new Vector3(0, 2.65f, 0)); camera.fieldOfView = 38;
                Capture(camera, "perspective");
                camera.orthographic = true; camera.orthographicSize = 3.85f;
                foreach (var view in new[] { ("front", new Vector3(0, 3.05f, -17)), ("right", new Vector3(17, 3.05f, 0)), ("rear", new Vector3(0, 3.05f, 17)) })
                { camera.transform.position = view.Item2; camera.transform.LookAt(new Vector3(0, 3.05f, 0)); Capture(camera, view.Item1); }
                camera.orthographic = false; camera.transform.position = new Vector3(11, 8, -13); camera.transform.LookAt(new Vector3(0, 2.65f, 0));
                EditorSceneManager.SaveScene(scene, PreviewScene);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void Capture(Camera camera, string name)
        {
            var target = new RenderTexture(1600, 1200, 24) { antiAliasing = 4 };
            var previous = RenderTexture.active;
            var texture = new Texture2D(1600, 1200, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1600, 1200), 0, 0); texture.Apply();
                File.WriteAllBytes(Output + "/" + name + ".png", texture.EncodeToPNG());
            }
            finally { camera.targetTexture = null; RenderTexture.active = previous; target.Release(); Object.DestroyImmediate(target); Object.DestroyImmediate(texture); }
        }
        private static Vector3[] Vectors(float[] values)
        {
            if (values.Length % 3 != 0) throw new InvalidDataException("Malformed vertex data.");
            var result = new Vector3[values.Length / 3];
            for (int i = 0; i < result.Length; i++) result[i] = new Vector3(values[i * 3], values[i * 3 + 1], values[i * 3 + 2]);
            return result;
        }
        private static bool Finite(Vector3 value) => !float.IsNaN(value.x) && !float.IsInfinity(value.x) && !float.IsNaN(value.y) && !float.IsInfinity(value.y) && !float.IsNaN(value.z) && !float.IsInfinity(value.z);
        private static void Folder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/'); Folder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
