using System;
using System.IO;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Tests the supplied fixed FBX in a separate copy of the existing warrior river scene.</summary>
    public static class Char01FixedRowingSetup
    {
        public const string Folder = "Assets/_Project/Art/Characters/Char01Fixed";
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox/Char01FixedRowingTest.unity";

        [MenuItem("noddsay/Characters/Create Char01 Fixed Rowing Test")]
        public static void CreateTest()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode first.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != AncientWarriorRowingSetup.ScenePath || scene.isDirty)
                throw new InvalidOperationException("Open and save AncientWarriorRowingTest before copying it.");
            if (File.Exists(ScenePath)) throw new InvalidOperationException("The Char01 test scene already exists; open it instead.");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Char01_fixed.fbx");
            var avatar = model ? model.GetComponent<Animator>() : null;
            if (!avatar || !avatar.isHuman || !avatar.avatar.isValid)
                throw new InvalidOperationException("Import Char01_fixed.fbx with a valid Humanoid avatar first.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Char01Fixed_URP.mat");
            if (!material)
            {
                material = new Material(model.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial);
                material.name = "Char01Fixed_URP";
                AssetDatabase.CreateAsset(material, Folder + "/Char01Fixed_URP.mat");
            }
            if (!EditorSceneManager.SaveScene(scene, ScenePath, true))
                throw new InvalidOperationException("Could not copy the river test scene.");
            scene = EditorSceneManager.OpenScene(ScenePath);
            int count = 0;
            foreach (var rider in Object.FindObjectsByType<RaftRider>())
            {
                Animator original = rider.GetComponentInChildren<Animator>();
                if (!original || !original.isHuman) throw new InvalidOperationException("Missing original rider.");
                Vector3 seat = original.GetBoneTransform(HumanBodyBones.Hips).position;
                original.gameObject.SetActive(false);
                var figure = (GameObject)PrefabUtility.InstantiatePrefab(model, rider.transform);
                figure.name = "Char01 Fixed";
                var animator = figure.GetComponent<Animator>();
                var mesh = new Mesh();
                Bounds bounds = default;
                bool any = false;
                try
                {
                    foreach (var skin in figure.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        skin.sharedMaterial = material;
                        skin.updateWhenOffscreen = true;
                        skin.BakeMesh(mesh, false);
                        foreach (Vector3 vertex in mesh.vertices)
                        {
                            Vector3 point = skin.transform.TransformPoint(vertex);
                            if (!any) { bounds = new Bounds(point, Vector3.zero); any = true; }
                            else bounds.Encapsulate(point);
                        }
                    }
                    if (!any || bounds.size.y < .01f) throw new InvalidOperationException("No measurable character mesh.");
                    figure.transform.localScale *= 2.85f / bounds.size.y;
                }
                finally { Object.DestroyImmediate(mesh); }
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                    AncientWarriorRowingSetup.Folder + "/AncientWarrior_Sitting.controller");
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Rebind();
                animator.Play("Sitting", 0, 1f);
                animator.Update(0f);
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(KeyboardBoatSetup.RiderPoseClip);
                clip.SampleAnimation(figure, clip.length);
                figure.transform.position += seat - animator.GetBoneTransform(HumanBodyBones.Hips).position;
                count++;
            }
            if (count != 2) throw new InvalidOperationException("Expected two rowers, found " + count);
            foreach (var rider in Object.FindObjectsByType<RaftRider>()) rider.PreviewPaddleGrip();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = Object.FindAnyObjectByType<KeyboardRowingBoat>().gameObject;
            Debug.Log("CHAR01_TEST_READY: " + ScenePath);
        }

        [MenuItem("noddsay/Characters/Validate Char01 Fixed Rowing (Play Mode)")]
        public static void Validate() => AncientWarriorRowingPlaytest.RunFor(ScenePath, "Char01 Fixed", "Artifacts/Char01Fixed");
    }
}
