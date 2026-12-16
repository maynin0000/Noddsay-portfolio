using System;
using System.IO;
using System.Linq;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static class FinishCottagePlacement
    {
        public const string ScenePath = "Assets/_Project/Scenes/Stage01_River.unity";
        public const string GroupName = "Finish house | river terminus";
        public const string Output = "output/models/red-roof-cottage/finish-house";
        private const string OldGroup = "Finish bank home | red roof cottage";
        private const string StonePath = "Assets/_Project/Art/Maps/FinishCottage/Warm sandstone terrace.mat";
        private const string TrimPath = "Assets/_Project/Art/Maps/FinishCottage/Sunlit stepping stones.mat";

        [MenuItem("noddsay/Environment/Place Finish House")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Open the river scene in Edit mode.");
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            if (scene.isDirty) throw new InvalidOperationException("The river scene has unsaved edits.");

            var stage = RaceStageRoot.FindIn(scene);
            var roots = scene.GetRootGameObjects();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RedRoofCottageBuilder.Prefab);
            var stone = AssetDatabase.LoadAssetAtPath<Material>(StonePath);
            var trim = AssetDatabase.LoadAssetAtPath<Material>(TrimPath);
            if (!stage || !stage.IsComplete || !prefab || !stone || !trim)
                throw new InvalidOperationException("The river stage or house assets are incomplete.");

            float finish = TropicalRiverCourse.Checkpoints[^1].Distance;
            float t = TropicalRiverCourse.ParameterAtDistance(finish);
            Vector3 centre = TropicalRiverCourse.Center(t);
            Vector3 forward = TropicalRiverCourse.Tangent(t);
            float width = 2f * TropicalRiverCourse.HalfWidth(t) + 5.8f;
            SceneManager.SetActiveScene(scene);
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Place the river finish house");
            Transform house;
            try
            {
                RestoreBankPlants(scene);
                foreach (var previous in roots.Where(root => root.name == OldGroup || root.name == GroupName))
                    Undo.DestroyObjectImmediate(previous);

                var group = new GameObject(GroupName);
                Undo.RegisterCreatedObjectUndo(group, "Build the finish house");
                Transform root = group.transform;
                root.SetPositionAndRotation(centre + 27f * forward, Quaternion.LookRotation(forward));
                house = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, root)).transform;
                house.name = "Red roof house";
                house.localPosition = Vector3.up * .44f;
                house.localScale = new Vector3(3.7f, 1.92f, 1.28f);

                var foundation = Box(root, "Sandstone foundation | spans both banks",
                    new Vector3(0, -.67f, -.4f), new Vector3(width, 2.12f, 11.6f), stone, true);
                Box(root, "Foundation coping", new Vector3(0, .35f, -.4f),
                    new Vector3(width + .22f, .18f, 11.78f), trim);
                Box(root, "Entry landing", new Vector3(0, -.08f, -6.54f),
                    new Vector3(8.8f, .64f, 1.25f), stone);
                Box(root, "Entry step", new Vector3(0, -.13f, -7.32f),
                    new Vector3(9.4f, .37f, .52f), trim);

                var landmark = new GameObject("Finish camera aim").transform;
                landmark.SetParent(root, false);
                landmark.localPosition = new Vector3(0, 5.45f, -4.65f);
                for (int team = 0; team < stage.TeamCount; team++)
                {
                    var camera = stage.Follow(team);
                    Undo.RecordObject(camera, "Frame the finish house on arrival");
                    var settings = new SerializedObject(camera);
                    settings.FindProperty("finishLandmark").objectReferenceValue = landmark;
                    settings.ApplyModifiedProperties();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(camera);
                }

                Physics.SyncTransforms();
                float wallDistance = Vector3.Dot(foundation.bounds.center - centre, forward) - foundation.bounds.extents.z;
                float halfWidth = TropicalRiverCourse.HalfWidth(t);
                Vector3 right = TropicalRiverCourse.Right(t);
                foreach (float lane in new[] { -halfWidth, 0f, halfWidth })
                {
                    var ray = new Ray(centre + right * lane + Vector3.up * .12f, forward);
                    if (!foundation.Raycast(ray, out var hit, 40f) || hit.distance < 10f)
                        throw new InvalidOperationException("The foundation must span the river beyond the finish plane.");
                }

                Directory.CreateDirectory(Output);
                File.WriteAllText(Output + "/placement.txt",
                    $"Foundation width={width:F1}m; front wall={wallDistance:F1}m beyond finish.\n" +
                    $"Finish plane={finish:F3}m; checked both river edges and centre.\n");
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the river scene.");
            }
            catch
            {
                Undo.RevertAllDownToGroup(undoGroup);
                throw;
            }
            Undo.CollapseUndoOperations(undoGroup);
            Selection.activeGameObject = house.gameObject;
        }

        private static void RestoreBankPlants(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var plant in root.GetComponentsInChildren<Transform>(true))
                {
                    Vector3 position = plant.localPosition;
                    Vector3 original;
                    if (plant.name == "SM_Env_Tree_Palm_02" &&
                        Vector3.Distance(position, new Vector3(144.5f, 4.597928f, 100f)) < .01f)
                        original = new Vector3(138.40707f, 2.1381862f, 86.36899f);
                    else if (plant.name == "SM_Env_Tree_Banana_02" &&
                        Vector3.Distance(position, new Vector3(143.4f, 4.3634505f, 96f)) < .01f)
                        original = new Vector3(135.83961f, 1.297131f, 93.00135f);
                    else continue;

                    Undo.RecordObject(plant, "Restore the riverbank planting");
                    plant.localPosition = original;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(plant);
                }
            }
        }

        private static BoxCollider Box(Transform parent, string name, Vector3 position, Vector3 size,
            Material material, bool collision = false)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            var collider = box.GetComponent<BoxCollider>();
            if (!collision) Object.DestroyImmediate(collider);
            return collision ? collider : null;
        }

        [MenuItem("noddsay/Environment/Capture Finish House Front")]
        public static void CaptureFront()
        {
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (EditorApplication.isPlayingOrWillChangePlaymode || !scene.isLoaded || scene.isDirty)
                throw new InvalidOperationException("Open the saved river scene in Edit mode before capturing.");
            var root = scene.GetRootGameObjects().Single(item => item.name == GroupName).transform;
            float t = TropicalRiverCourse.Checkpoints[^1].Parameter;
            Vector3 centre = TropicalRiverCourse.Center(t);
            Vector3 forward = TropicalRiverCourse.Tangent(t);
            var previousScene = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(scene);
            var cameraObject = EditorUtility.CreateGameObjectWithHideFlags("Finish line preview",
                HideFlags.HideAndDontSave, typeof(Camera));
            try
            {
                var camera = cameraObject.GetComponent<Camera>();
                camera.transform.position = centre + Vector3.up * 3.55f + forward * 1.05f;
                camera.transform.LookAt(root.TransformPoint(0f, 5.6f, -4.5f));
                camera.fieldOfView = 44f;
                Capture(camera, "finish-front.png");
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
                SceneManager.SetActiveScene(previousScene);
                if (scene.isDirty) EditorSceneManager.SaveScene(scene);
            }
        }

        private static void Capture(Camera camera, string name)
        {
            Directory.CreateDirectory(Output);
            var target = new RenderTexture(1920, 1080, 24) { antiAliasing = 4 };
            var previous = RenderTexture.active;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                image.Apply();
                File.WriteAllBytes(Output + "/" + name, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(image);
            }
        }
    }
}
