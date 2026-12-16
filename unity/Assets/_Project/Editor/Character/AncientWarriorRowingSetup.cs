using System;
using System.IO;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Try the supplied warrior on a copy of the river, retaining each original rider for comparison.</summary>
    public static class AncientWarriorRowingSetup
    {
        public const string Folder = "Assets/_Project/Art/Characters/AncientWarrior";
        public const string ModelPath = Folder + "/AncientWarrior.fbx";
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox/AncientWarriorRowingTest.unity";
        private const string MaterialPath = Folder + "/AncientWarrior_URP.mat";
        private const string ControllerPath = Folder + "/AncientWarrior_Sitting.controller";

        [MenuItem("noddsay/Characters/Create Ancient Warrior Rowing Test")]
        public static void CreateTest()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode first.");
            Scene source = SceneManager.GetActiveScene();
            if (source.path != TropicalRiverSandboxBuilder.ScenePath)
                throw new InvalidOperationException("Open TropicalRiverSandbox before creating its character test copy.");
            if (source.isDirty) throw new InvalidOperationException("Save the current river scene before copying it.");
            if (File.Exists(ScenePath)) throw new InvalidOperationException("The test scene already exists; open it instead.");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (!model) throw new InvalidOperationException("Import AncientWarrior.fbx first.");
            var avatar = model.GetComponent<Animator>();
            if (!avatar || !avatar.isHuman || !avatar.avatar.isValid)
                throw new InvalidOperationException("The warrior must have a valid Humanoid avatar.");
            Material material = CreateMaterial();
            RuntimeAnimatorController controller = CreateController();
            if (!EditorSceneManager.SaveScene(source, ScenePath, true))
                throw new InvalidOperationException("Could not copy the river scene.");
            Scene test = EditorSceneManager.OpenScene(ScenePath);
            int count = 0;
            foreach (var rider in Object.FindObjectsByType<RaftRider>(FindObjectsInactive.Exclude))
            {
                if (rider.gameObject.scene != test) continue;
                Animator original = rider.GetComponentInChildren<Animator>();
                if (!original || !original.isHuman) throw new InvalidOperationException("Missing original humanoid rower.");
                Transform oldHips = original.GetBoneTransform(HumanBodyBones.Hips);
                Vector3 seat = oldHips.position;
                original.gameObject.SetActive(false);
                var figure = (GameObject)PrefabUtility.InstantiatePrefab(model, rider.transform);
                figure.name = "Ancient Warrior";
                var animator = figure.GetComponent<Animator>();
                foreach (var skin in figure.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var materials = skin.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++) materials[i] = material;
                    skin.sharedMaterials = materials;
                    skin.updateWhenOffscreen = true;
                }
                float height = GeometryHeight(figure);
                figure.transform.localScale *= 2.85f / height;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Rebind();
                animator.Play("Sitting", 0, 1f);
                animator.Update(0f);
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(KeyboardBoatSetup.RiderPoseClip);
                clip.SampleAnimation(figure, clip.length);
                figure.transform.position += seat - animator.GetBoneTransform(HumanBodyBones.Hips).position;
                var so = new SerializedObject(rider);
                so.FindProperty("pose").stringValue = "Sitting";
                so.FindProperty("poseStart").floatValue = 1f;
                so.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log($"WARRIOR_SEATED: {rider.Side}, humanoid={animator.isHuman}, scale={figure.transform.localScale}, hips={animator.GetBoneTransform(HumanBodyBones.Hips).position}");
                count++;
            }
            if (count != 2) throw new InvalidOperationException("Expected two rowers; found " + count);
            foreach (var rider in Object.FindObjectsByType<RaftRider>()) rider.PreviewPaddleGrip();
            EditorSceneManager.MarkSceneDirty(test);
            EditorSceneManager.SaveScene(test);
            Selection.activeGameObject = Object.FindAnyObjectByType<KeyboardRowingBoat>().gameObject;
            Debug.Log("ANCIENT_WARRIOR_TEST_READY: " + ScenePath);
        }

        [MenuItem("noddsay/Characters/Open Ancient Warrior Rowing Test")]
        public static void OpenTest()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode first.");
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("noddsay/Characters/Fit Ancient Warrior Test Size")]
        public static void FitWarriors()
        {
            if (EditorApplication.isPlaying || SceneManager.GetActiveScene().path != ScenePath)
                throw new InvalidOperationException("Open the warrior test scene in Edit mode first.");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var reference = (GameObject)Object.Instantiate(model);
            float rawHeight;
            try { rawHeight = GeometryHeight(reference); }
            finally { Object.DestroyImmediate(reference); }
            foreach (var rider in Object.FindObjectsByType<RaftRider>())
            {
                var animator = rider.GetComponentInChildren<Animator>();
                if (!animator || animator.name != "Ancient Warrior") continue;
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                Vector3 seat = hips.position;
                Undo.RecordObject(animator.transform, "Fit warrior silhouette");
                animator.transform.localScale = Vector3.one * (2.85f / rawHeight);
                animator.transform.position += seat - hips.position;
            }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        }

        private static float GeometryHeight(GameObject figure)
        {
            // Include the helmet crest; a chibi character's head proportions differ from the stickman's.
            var mesh = new Mesh();
            Bounds bounds = default;
            bool any = false;
            try
            {
                foreach (var skin in figure.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(mesh, false);
                    foreach (Vector3 vertex in mesh.vertices)
                    {
                        Vector3 point = skin.transform.TransformPoint(vertex);
                        if (!any) { bounds = new Bounds(point, Vector3.zero); any = true; }
                        else bounds.Encapsulate(point);
                    }
                }
                if (!any || bounds.size.y < .01f) throw new InvalidOperationException("Warrior has no measurable mesh.");
                return bounds.size.y;
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        private static RuntimeAnimatorController CreateController()
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(KeyboardBoatSetup.RiderPoseClip);
            if (!clip || !clip.isHumanMotion) throw new InvalidOperationException("Missing Humanoid Sitting clip.");
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (!controller)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
                var state = controller.layers[0].stateMachine.AddState("Sitting");
                state.motion = clip;
                state.speed = 0f;
                controller.layers[0].stateMachine.defaultState = state;
            }
            return controller;
        }

        private static Material CreateMaterial()
        {
            string textures = Folder + "/Textures/";
            Texture2D Find(string suffix)
            {
                foreach (string file in Directory.GetFiles(textures))
                    if (file.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        return AssetDatabase.LoadAssetAtPath<Texture2D>(file.Replace('\\', '/'));
                throw new InvalidOperationException("Missing warrior texture: " + suffix);
            }
            Texture2D baseColor = Find("BaseColor.jpg"), normal = Find("Normal_Bake.jpg");
            var normalImporter = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal));
            normalImporter.textureType = TextureImporterType.NormalMap;
            normalImporter.SaveAndReimport();
            Texture2D metal = Find("metallic.JPEG"), rough = Find("roughness.JPEG");
            foreach (var texture in new[] { metal, rough })
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
                importer.sRGBTexture = false;
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
            // URP stores metallic in red and smoothness (1 - roughness) in alpha.
            var packed = new Texture2D(metal.width, metal.height, TextureFormat.RGBA32, false, true);
            try
            {
                var pixels = new Color[metal.width * metal.height];
                for (int y = 0; y < metal.height; y++)
                    for (int x = 0; x < metal.width; x++)
                    {
                        float u = (x + .5f) / metal.width, v = (y + .5f) / metal.height;
                        pixels[y * metal.width + x] = new Color(metal.GetPixelBilinear(u, v).r, 0, 0, 1f - rough.GetPixelBilinear(u, v).r);
                    }
                packed.SetPixels(pixels);
                packed.Apply();
                File.WriteAllBytes(Folder + "/AncientWarrior_MetallicSmoothness.png", packed.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(packed); }
            foreach (var texture in new[] { metal, rough })
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
                importer.isReadable = false;
                importer.SaveAndReimport();
            }
            string packedPath = Folder + "/AncientWarrior_MetallicSmoothness.png";
            AssetDatabase.ImportAsset(packedPath, ImportAssetOptions.ForceSynchronousImport);
            var packedImporter = (TextureImporter)AssetImporter.GetAtPath(packedPath);
            packedImporter.sRGBTexture = false;
            packedImporter.SaveAndReimport();
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            material.SetTexture("_BaseMap", baseColor);
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BumpMap", normal);
            material.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath));
            material.SetFloat("_Smoothness", 1f);
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            return material;
        }
    }
}
