using System;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using Noddsay.Nodleihi.Characters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Builds reusable visual and rowing prefabs from the supplied final FBX files.</summary>
    public static class NodleihiCharacterInstaller
    {
        private const string Art = "Assets/_Project/Art/Characters/";
        private const string Prefabs = "Assets/_Project/Prefabs/Characters/Nodleihi/";
        public static string ModelPath(int i) => Art + (i == 1 ? "Char01Fixed" : i == 2 ? "Char02" : $"Nodleihi/Models/Char{i:00}") + $"/Char{i:00}_fixed.fbx";

        [MenuItem("noddsay/Nodleihi/Install Final Characters")]
        public static void Install()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before importing characters.");
            Directory.CreateDirectory(Prefabs + "Models");
            Directory.CreateDirectory(Prefabs + "Rowers");
            AssetDatabase.Refresh();
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Art + "AncientWarrior/AncientWarrior_Sitting.controller");
            if (!controller) throw new InvalidOperationException("Missing seated animation controller.");
            var guide = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Characters/Char01Rower.prefab"));
            var guideAnimator = guide.GetComponent<Animator>(); guideAnimator.Rebind();
            guideAnimator.Play("Sitting", 0, 1); guideAnimator.Update(0);
            Vector3 seatHip = guideAnimator.GetBoneTransform(HumanBodyBones.Hips).position;
            Object.DestroyImmediate(guide);
            for (int i = 1; i <= 8; i++)
            {
                var definition = AssetDatabase.LoadAssetAtPath<NodleihiCharacter>($"Assets/_Project/Settings/Characters/Nodleihi/Character{i:00}.asset");
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(i));
                var avatar = source ? source.GetComponent<Animator>() : null;
                if (!definition || !avatar || !avatar.isHuman || !avatar.avatar.isValid)
                    throw new InvalidOperationException($"Char{i:00}: missing definition or valid Humanoid.");
                Material material = MakeMaterial(i);
                var figure = Object.Instantiate(source);
                try
                {
                    figure.name = $"Char{i:00}";
                    SetMaterial(figure, material);
                    var a = figure.GetComponent<Animator>();
                    a.runtimeAnimatorController = null; a.enabled = false;
                    Bounds b = Measure(figure);
                    figure.transform.localScale *= 2.85f / b.size.y;
                    RelaxArm(a, true); RelaxArm(a, false);
                    b = Measure(figure);
                    figure.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
                    // A stable feet-centred root makes dragging a real turntable rather than orbiting the mesh.
                    var root = new GameObject($"Char{i:00} Preview");
                    figure.transform.SetParent(root.transform, true);
                    definition.previewBounds = Measure(root);
                    definition.modelPrefab = PrefabUtility.SaveAsPrefabAsset(root, Prefabs + $"Models/Char{i:00}.prefab");
                    Object.DestroyImmediate(root); figure = null;
                    figure = Object.Instantiate(i <= 2
                        ? AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Characters/Char{i:00}Rower.prefab") : source);
                    figure.name = $"Char{i:00} Rower";
                    SetMaterial(figure, material);
                    a = figure.GetComponent<Animator>(); a.enabled = true;
                    if (i > 2)
                    {
                        figure.transform.localScale *= 2.85f / Measure(figure).size.y;
                        var profile = figure.AddComponent<RowerCharacterPose>();
                        profile.Configure(i != 4, 1, Vector2.zero);
                        a.runtimeAnimatorController = controller; a.Rebind();
                        a.Play("Sitting", 0, 1); a.Update(0);
                        figure.transform.position += seatHip - a.GetBoneTransform(HumanBodyBones.Hips).position;
                    }
                    a.applyRootMotion = false; a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    definition.rowerPrefab = PrefabUtility.SaveAsPrefabAsset(figure, Prefabs + $"Rowers/Char{i:00}Rower.prefab");
                    definition.previewEuler = Vector3.zero; definition.previewScale = 1;
                    EditorUtility.SetDirty(definition);
                    Debug.Log($"[Nodleihi] Char{i:00}: model and rower installed ({definition.displayName})");
                }
                finally { if (figure) Object.DestroyImmediate(figure); }
            }
            // Reuse the deck and seats; selectable bodies need the shared grip solver's reach fitting.
            var raft = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Boats/CharacterPairRaft.prefab"));
            try
            {
                raft.name = "NodleihiRaceRaft";
                foreach (var anchor in raft.GetComponentsInChildren<PaddleGripAnchor>(true)) Object.DestroyImmediate(anchor);
                PrefabUtility.SaveAsPrefabAsset(raft, "Assets/_Project/Prefabs/Boats/Nodleihi/NodleihiRaceRaft.prefab");
            }
            finally { Object.DestroyImmediate(raft); }
            AssetDatabase.SaveAssets();
        }

        private static void SetMaterial(GameObject model, Material material)
        {
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
                if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
            }
        }

        [MenuItem("noddsay/Nodleihi/Render Final Character Portraits")]
        public static void RenderPortraits()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode first.");
            string folder = Art + "Nodleihi/Portraits";
            Directory.CreateDirectory(folder);
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("Portrait studio"); SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var cameraGo = new GameObject("Portrait camera", typeof(Camera)); cameraGo.transform.SetParent(root.transform);
                var camera = cameraGo.GetComponent<Camera>(); camera.scene = scene;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(1, .96f, .87f, 0);
                camera.orthographic = true; camera.nearClipPlane = .1f; camera.farClipPlane = 20;
                foreach (int side in new[]{-1, 1})
                {
                    var l = new GameObject("Light", typeof(Light)); l.transform.SetParent(root.transform);
                    l.transform.position = new Vector3(side * 3, 4, 4);
                    var light = l.GetComponent<Light>(); light.type = LightType.Point; light.range = 14; light.intensity = side < 0 ? 24 : 12;
                }
                for (int i = 1; i <= 8; i++)
                {
                    var d = AssetDatabase.LoadAssetAtPath<NodleihiCharacter>($"Assets/_Project/Settings/Characters/Nodleihi/Character{i:00}.asset");
                    var figure = Object.Instantiate(d.modelPrefab, root.transform);
                    var b = d.previewBounds;
                    camera.orthographicSize = b.extents.y * .8f;
                    Vector3 center = b.center + Vector3.up * (b.size.y * .12f);
                    camera.transform.position = center + Vector3.forward * 9; camera.transform.LookAt(center);
                    var rt = RenderTexture.GetTemporary(384, 384, 24, RenderTextureFormat.ARGB32);
                    var previous = RenderTexture.active;
                    var image = new Texture2D(384, 384, TextureFormat.RGBA32, false);
                    string path = folder + $"/Char{i:00}.png";
                    try
                    {
                        camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
                        image.ReadPixels(new Rect(0, 0, 384, 384), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG());
                    }
                    finally { camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(image); Object.DestroyImmediate(figure); }
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                    var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                    importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                    importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.SaveAndReimport();
                    d.portrait = AssetDatabase.LoadAssetAtPath<Sprite>(path); EditorUtility.SetDirty(d);
                }
                // Cards serialize their portrait separately from the catalogue.
                string pagePath = "Assets/_Project/Prefabs/UI/Nodleihi/Screens/02_Character.prefab";
                var page = PrefabUtility.LoadPrefabContents(pagePath);
                try
                {
                    for (int i = 0; i < 8; i++)
                        (page.transform.Find("Roster/Card" + i + "/Portrait") ?? page.transform.Find("Roster/Card" + i + "/Portrait crop/Portrait")).GetComponent<UnityEngine.UI.Image>().sprite =
                            AssetDatabase.LoadAssetAtPath<NodleihiCharacter>($"Assets/_Project/Settings/Characters/Nodleihi/Character{i + 1:00}.asset").portrait;
                    PrefabUtility.SaveAsPrefabAsset(page, pagePath);
                }
                finally { PrefabUtility.UnloadPrefabContents(page); }
                AssetDatabase.SaveAssets();
            }
            finally { Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene); }
        }
        private static void RelaxArm(Animator a, bool left)
        {
            var upper = a.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var lower = a.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            if (!upper || !lower) return;
            Vector3 direction = new Vector3(left ? -.55f : .55f, -.82f, .08f).normalized;
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, direction) * upper.rotation;
        }
        public static Bounds Measure(GameObject model)
        {
            var mesh = new Mesh(); Bounds bounds = default; bool any = false;
            try
            {
                foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    // Compensate the FBX transform scale before TransformPoint applies it once.
                    skin.BakeMesh(mesh, true);
                    foreach (var v in mesh.vertices)
                    {
                        Vector3 point = skin.transform.TransformPoint(v);
                        if (!any) { bounds = new Bounds(point, Vector3.zero); any = true; }
                        else bounds.Encapsulate(point);
                    }
                }
            }
            finally { Object.DestroyImmediate(mesh); }
            if (!any || bounds.size.y < .01f) throw new InvalidOperationException("No measurable character mesh.");
            return bounds;
        }
        private static Material MakeMaterial(int i)
        {
            string textures = Path.GetDirectoryName(ModelPath(i)).Replace('\\', '/') + "/Textures";
            string colorPath = Directory.GetFiles(textures).First(p => p.EndsWith("_BaseColor.png", StringComparison.OrdinalIgnoreCase) || p.EndsWith("Color.jpg", StringComparison.OrdinalIgnoreCase)).Replace('\\', '/');
            string normalPath = textures + "/Normal.png";
            string packed = Art + $"Nodleihi/Materials/Char{i:00}_MetallicSmoothness.png";
            ConfigureTexture(colorPath, false, true);
            ConfigureTexture(packed, false, false);
            if (File.Exists(normalPath)) ConfigureTexture(normalPath, true, false);
            string path = Art + $"Nodleihi/Materials/Char{i:00}_URP.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath));
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(packed));
            material.SetFloat("_Metallic", 1); material.SetFloat("_Smoothness", .65f);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.SetTexture("_BumpMap", File.Exists(normalPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) : null);
            material.SetFloat("_BumpScale", .45f);
            if (File.Exists(normalPath)) material.EnableKeyword("_NORMALMAP"); else material.DisableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(material); return material;
        }
        private static void ConfigureTexture(string path, bool normal, bool srgb)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (!importer) throw new IOException("Missing texture " + path);
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType == type && importer.sRGBTexture == srgb && importer.mipmapEnabled && importer.maxTextureSize == 2048) return;
            importer.textureType = type;
            importer.sRGBTexture = srgb; importer.mipmapEnabled = true; importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
        }
    }
}
