using System;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static class CharacterPairRowingSetup
    {
        public const string Folder = "Assets/_Project/Art/Characters/Char02";
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox/CharacterPairRowingTest.unity";
        private const string PrefabPath = "Assets/_Project/Prefabs/Characters/Char02Rower.prefab";

        [MenuItem("noddsay/Characters/Place Char01 and Char02 Pair %#F7")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode first.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != Char01FixedRowingSetup.ScenePath && scene.path != ScenePath)
                throw new InvalidOperationException("Open Char01FixedRowingTest or CharacterPairRowingTest first.");
            if (scene.isDirty) throw new InvalidOperationException("Save the current scene before replacing a rower.");
            string modelPath = Folder + "/Char02_fixed.fbx";
            AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false;
            importer.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var importedAnimator = model.GetComponent<Animator>();
            if (!importedAnimator || !importedAnimator.isHuman || !importedAnimator.avatar.isValid)
                throw new InvalidOperationException("Char02 did not produce a valid Humanoid avatar.");
            Material material = CreateMaterial();
            if (scene.path != ScenePath)
            {
                if (File.Exists(ScenePath)) throw new InvalidOperationException("The mixed-character scene already exists; open it to update.");
                if (!EditorSceneManager.SaveScene(scene, ScenePath, true)) throw new InvalidOperationException("Could not copy the test scene.");
                scene = EditorSceneManager.OpenScene(ScenePath);
            }
            var riders = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<RaftRider>()).ToArray();
            if (riders.Length != 2) throw new InvalidOperationException("Expected exactly two seated rowers.");
            var rider = riders.Single(r => r.Side == KeyboardRowingBoat.OarSide.Right);
            Animator old = rider.GetComponentInChildren<Animator>();
            if (!old || !old.isHuman) throw new InvalidOperationException("Missing seated right-hand character.");
            Vector3 hipSeat = old.GetBoneTransform(HumanBodyBones.Hips).position;
            RuntimeAnimatorController controller = old.runtimeAnimatorController;
            GameObject figure;
            if (old.gameObject.name == "Char02") figure = old.gameObject;
            else
            {
                old.gameObject.SetActive(false);
                figure = (GameObject)PrefabUtility.InstantiatePrefab(model, rider.transform);
                figure.name = "Char02";
                Bounds bounds = MeasuredBounds(figure);
                figure.transform.localScale *= 2.85f / bounds.size.y;
            }
            foreach (var skin in figure.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.sharedMaterials = Enumerable.Repeat(material, skin.sharedMaterials.Length).ToArray();
                skin.updateWhenOffscreen = true;
            }
            Animator animator = figure.GetComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            animator.Play("Sitting", 0, 1f);
            animator.Update(0f);
            figure.transform.position += hipSeat - animator.GetBoneTransform(HumanBodyBones.Hips).position;
            var left = riders.Single(r => r.Side == KeyboardRowingBoat.OarSide.Left);
            Animator leftAnimator = left.GetComponentInChildren<Animator>();
            // The supplied models have different head/body ratios. Keep body scale close,
            // then match head depth (ears and helmet crest distort width/total-height comparisons).
            animator.transform.localScale = leftAnimator.transform.localScale * .94f;
            rider.ConfigureHeadScale(1f);
            Bounds leftHead = CharacterSeatInspection.Measure(leftAnimator, left.transform.parent, HumanBodyBones.Head);
            Bounds rightHead = CharacterSeatInspection.Measure(animator, rider.transform.parent, HumanBodyBones.Head);
            rider.ConfigureHeadScale(leftHead.size.z / rightHead.size.z);
            foreach (var seated in riders)
            {
                seated.ConfigureStraightLegSeat(true);
                var active = seated.GetComponentInChildren<Animator>();
                Transform boat = seated.transform.parent;
                // The raft builder places the hip pivot 8 cm above its measured log deck.
                float deckTop = seated.transform.localPosition.y - .08f;
                float sole = Mathf.Min(
                    CharacterSeatInspection.Measure(active, boat, HumanBodyBones.LeftFoot).min.y,
                    CharacterSeatInspection.Measure(active, boat, HumanBodyBones.RightFoot).min.y);
                active.transform.position += boat.up * (deckTop + .025f - sole);
                seated.PreviewPaddleGrip();
                // Each supplied shoe has a different sole offset from its ankle. Correct
                // the straight-leg slope independently so neither heel floats over the deck.
                Vector2 angles = Vector2.zero;
                for (int pass = 0; pass < 3; pass++)
                {
                    for (int leg = 0; leg < 2; leg++)
                    {
                        bool isLeft = leg == 0;
                        var hip = active.GetBoneTransform(isLeft ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                        var foot = active.GetBoneTransform(isLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                        float clearance = CharacterSeatInspection.Measure(active, boat, isLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot).min.y - deckTop - .025f;
                        angles[leg] += Mathf.Asin(Mathf.Clamp(clearance / Vector3.Distance(hip.position, foot.position), -.3f, .3f)) * Mathf.Rad2Deg;
                    }
                    seated.ConfigureLegFloorCorrection(angles);
                }
                SceneVisibilityManager.instance.Show(active.gameObject, true);
                foreach (Transform t in active.GetComponentsInChildren<Transform>(true))
                {
                    EditorUtility.SetDirty(t);
                    if (PrefabUtility.IsPartOfPrefabInstance(t)) PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                }
                if (PrefabUtility.IsPartOfPrefabInstance(seated)) PrefabUtility.RecordPrefabInstancePropertyModifications(seated);
                EditorUtility.SetDirty(seated);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();
            PrefabUtility.SaveAsPrefabAsset(figure, PrefabPath);
            PrefabUtility.SaveAsPrefabAsset(leftAnimator.gameObject, "Assets/_Project/Prefabs/Characters/Char01Rower.prefab");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            SceneVisibilityManager.instance.Show(rider.transform.parent.gameObject, true);
            Selection.activeGameObject = rider.transform.parent.gameObject;
            if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
            Directory.CreateDirectory("Artifacts/CharacterPair");
            File.WriteAllText("Artifacts/CharacterPair/setup.txt", string.Join("\n", riders.Select(r =>
                r.Side + "=" + r.GetComponentInChildren<Animator>().name + " grip=" + r.HasPaddleGrip)));
            Debug.Log("CHARACTER_PAIR_READY: Char01 left, Char02 right, both legs extended. " + ScenePath);
            CharacterSeatInspection.Inspect();
        }

        private static Bounds MeasuredBounds(GameObject model)
        {
            var mesh = new Mesh();
            Bounds result = default;
            bool any = false;
            try
            {
                foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(mesh, false);
                    foreach (Vector3 vertex in mesh.vertices)
                    {
                        Vector3 point = skin.transform.TransformPoint(vertex);
                        if (!any) { result = new Bounds(point, Vector3.zero); any = true; }
                        else result.Encapsulate(point);
                    }
                }
            }
            finally { Object.DestroyImmediate(mesh); }
            if (!any || result.size.y < .01f) throw new InvalidOperationException("No measurable Char02 mesh.");
            return result;
        }

        private static Material CreateMaterial()
        {
            string textures = Folder + "/Textures/";
            string normalPath = textures + "Normal.png";
            var normalImporter = (TextureImporter)AssetImporter.GetAtPath(normalPath);
            normalImporter.textureType = TextureImporterType.NormalMap;
            normalImporter.SaveAndReimport();
            string path = Folder + "/Char02_URP.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "Char02_BaseColor.png"));
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            material.SetFloat("_BumpScale", .6f);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", .32f);
            material.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
