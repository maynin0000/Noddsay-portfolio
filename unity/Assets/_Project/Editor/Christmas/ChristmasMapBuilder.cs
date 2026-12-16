using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.Christmas;
using Noddsay.Core;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static partial class ChristmasMapBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Stage03_Christmas.unity";
        public const string Art = "Assets/_Project/Art/Maps/Christmas";
        private static Transform landscape;

        [MenuItem("noddsay/Christmas/1 Create course")]
        public static void CreateCourse()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(ScenePath))
                throw new InvalidOperationException("Stop Play; Christmas scene must not already exist.");
            if (Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Open scene has unsaved changes.");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            landscape = new GameObject("CHRISTMAS | candy cane snow course").transform;
            Undo.RegisterCreatedObjectUndo(landscape.gameObject, "Create Christmas course");
            var ice = Material("Glacier blue", new Color(.48f, .76f, .85f), .68f);
            var snow = Material("Fresh snow", new Color(.94f, .97f, 1f), .16f);
            var rock = Material("Blue slate", new Color(.37f, .48f, .57f), .12f);
            BuildRibbon(ice, snow, rock);
            var sun = new GameObject("Christmas | winter afternoon sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.35f;
            sun.color = new Color(1f, .89f, .73f); sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.63f, .76f, .89f);
            RenderSettings.ambientEquatorColor = new Color(.48f, .58f, .70f);
            RenderSettings.ambientGroundColor = new Color(.32f, .38f, .47f);
            RenderSettings.fog = false; RenderSettings.skybox = null;
            var camera = new GameObject("Christmas | overview (editor preview)").AddComponent<Camera>();
            camera.orthographic = true; camera.orthographicSize = 129f;
            camera.transform.position = new Vector3(40f, 260f, -85f);
            camera.transform.LookAt(new Vector3(33f, 0f, 101f));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.80f, .86f, .89f);
            camera.nearClipPlane = .1f; camera.farClipPlane = 700f;
            camera.enabled = false;
            AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(scene, ScenePath);
            SceneView.lastActiveSceneView?.LookAt(new Vector3(32f, 0f, 100f), Quaternion.Euler(60f, 0f, 0f), 160f);
            Debug.Log(ValidateCourse());
        }

        private static Material Material(string name, Color color, float smoothness)
        {
            string path = Art + "/" + name + ".mat";
            var value = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (value) return value;
            value = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            value.SetColor("_BaseColor", color); value.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(value, path); return value;
        }

        private static void BuildRibbon(Material ice, Material snow, Material rock)
        {
            const int steps = 330;
            float[] offsets = { -16f, -16f, -13f, -10.5f, 10.5f, 13f, 16f, 16f };
            float[] heights = { -2.7f, .6f, 1.5f, 0f, 0f, 1.5f, .6f, -2.7f };
            var vertices = new Vector3[(steps + 1) * offsets.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new[] { new List<int>(), new List<int>(), new List<int>() };
            for (int i = 0; i <= steps; i++)
            {
                float d = ChristmasCourse.Length * i / steps;
                for (int j = 0; j < offsets.Length; j++)
                {
                    int index = i * offsets.Length + j;
                    vertices[index] = ChristmasCourse.At(d) + ChristmasCourse.Right(d) * offsets[j] + Vector3.up * heights[j];
                    uv[index] = new Vector2(offsets[j] / 12f, d / 12f);
                    if (i == steps || j == offsets.Length - 1) continue;
                    int a = index, b = index + 1, c = index + offsets.Length, e = c + 1;
                    var list = triangles[j == 3 ? 0 : (j == 0 || j == 6 ? 2 : 1)];
                    list.AddRange(new[] { a, c, b, b, c, e });
                }
            }
            var mesh = new Mesh { name = "Candy cane | continuous ice and banks", vertices = vertices, uv = uv, subMeshCount = 3 };
            for (int i = 0; i < 3; i++) mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, Art + "/CandyCaneCourse.asset");
            var go = new GameObject("Course | 21m ice lane, snow banks and stone sides");
            go.transform.SetParent(landscape, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { ice, snow, rock };
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        public static string ValidateCourse()
        {
            float maxError = 0f, minNormal = 1f;
            for (float d = 0f; d < ChristmasCourse.Length; d += .25f)
            {
                maxError = Mathf.Max(maxError, Mathf.Abs(ChristmasCourse.Project(ChristmasCourse.At(d)) - d));
                if (d > 0f && Vector3.Distance(ChristmasCourse.At(d), ChristmasCourse.At(d - .25f)) > .251f)
                    throw new InvalidOperationException("Discontinuous course at " + d);
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Art + "/CandyCaneCourse.asset");
            var normals = mesh.normals;
            for (int i = 0; i < normals.Length; i++) if (i % 8 == 3 || i % 8 == 4) minNormal = Mathf.Min(minNormal, normals[i].y);
            if (maxError > .01f || minNormal < .5f) throw new InvalidOperationException("Projection or mesh normals invalid");
            return "COURSE PASS length=" + ChristmasCourse.Length.ToString("F2") + " width=21m projectionError=" + maxError + " minUpNormal=" + minNormal;
        }

        [MenuItem("noddsay/Christmas/3 Wire race and register map")]
        public static void WireRace()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath || RaceStageRoot.FindIn(scene) != null) throw new InvalidOperationException("Open new Christmas scene without a race rig.");
            var sourceScene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Stage01_River.unity");
            try
            {
                var source = RaceStageRoot.FindIn(sourceScene);
                var originals = new[] { source.gameObject, source.Driver.transform.root.gameObject, source.Boat(0).gameObject,
                    source.Boat(1).gameObject, source.Follow(0).gameObject, source.Follow(1).gameObject };
                var mapping = new Dictionary<Object, Object>();
                var copies = new List<GameObject>();
                foreach (var original in originals)
                {
                    var clone = Object.Instantiate(original); clone.name = original.name.Replace("river", "Christmas");
                    SceneManager.MoveGameObjectToScene(clone, scene); copies.Add(clone);
                    Undo.RegisterCreatedObjectUndo(clone, "Add Christmas race rig");
                    var from = original.GetComponentsInChildren<Transform>(true);
                    var to = clone.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < from.Length; i++)
                    {
                        mapping[from[i].gameObject] = to[i].gameObject;
                        var a = from[i].GetComponents<Component>(); var b = to[i].GetComponents<Component>();
                        for (int j = 0; j < a.Length; j++) if (a[j]) mapping[a[j]] = b[j];
                    }
                }
                foreach (var copy in copies)
                    foreach (var component in copy.GetComponentsInChildren<Component>(true))
                    {
                        if (!component) continue;
                        var data = new SerializedObject(component); var p = data.GetIterator();
                        while (p.Next(true))
                        {
                            if (p.propertyType != SerializedPropertyType.ObjectReference || p.objectReferenceValue == null) continue;
                            if (mapping.TryGetValue(p.objectReferenceValue, out var remapped)) p.objectReferenceValue = remapped;
                            else if ((p.objectReferenceValue is Component c && c.gameObject.scene == sourceScene)
                                || (p.objectReferenceValue is GameObject g && g.scene == sourceScene)) p.objectReferenceValue = null;
                        }
                        data.ApplyModifiedPropertiesWithoutUndo();
                    }
                var stage = copies[0].GetComponent<RaceStageRoot>();
                var rig = copies[1]; var boats = new KeyboardRowingBoat[2]; var cameras = new BoatFollowCamera[2];
                for (int i = 0; i < 2; i++)
                {
                    boats[i] = copies[i + 2].GetComponent<KeyboardRowingBoat>();
                    boats[i].name = "Team " + (i + 1) + " | Christmas raft";
                    var motor = boats[i].gameObject.AddComponent<ChristmasBoatMotor>();
                    var data = new SerializedObject(motor); data.FindProperty("startLane").floatValue = i == 0 ? -4f : 4f; data.ApplyModifiedPropertiesWithoutUndo();
                    boats[i].Body.isKinematic = true; boats[i].Body.useGravity = false;
                    motor.Restart(); boats[i].KeyboardControl = false;
                    cameras[i] = copies[i + 4].GetComponent<BoatFollowCamera>(); cameras[i].Target = boats[i].transform;
                    var settings = new SerializedObject(cameras[i]);
                    settings.FindProperty("distance").floatValue = 12f; settings.FindProperty("height").floatValue = 7f;
                    settings.FindProperty("finishLandmark").objectReferenceValue = null; settings.ApplyModifiedPropertiesWithoutUndo();
                    var camera = cameras[i].GetComponent<Camera>(); camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.80f, .86f, .89f); camera.farClipPlane = 340f;
                    cameras[i].Snap(); rig.GetComponent<VisionTeamBoatDriver>().SetBoat(i, boats[i]);
                }
                var view = rig.GetComponent<VisionRaceView>();
                view.Configure(cameras[0].GetComponent<Camera>(), cameras[1].GetComponent<Camera>(), RaceViewMode.Split);
                rig.GetComponent<VisionLowLogPassage>().enabled = false;
                // Snowmen throwing snow at the crews; the AI dodge motion (lean aside) avoids it. Templates come from menu 8.
                if (!rig.GetComponent<ChristmasSnowmanThrows>()) rig.AddComponent<ChristmasSnowmanThrows>();
                stage.Configure(boats, cameras, rig.GetComponent<VisionInputRouter>(), rig.GetComponent<VisionTeamBoatDriver>(), null,
                    rig.GetComponent<VisionCameraFeed>(), view, rig.GetComponent<VisionInputHud>(), rig.GetComponent<FakeMotionSource>(),
                    rig.GetComponent<CameraMotionSource>(), stage.GetComponent<RaceSession>(), null, stage.GetComponent<RaceItemEffects>());
                if (!stage.IsComplete) throw new InvalidOperationException("Christmas race wiring incomplete.");
            }
            finally { EditorSceneManager.ClosePreviewScene(sourceScene); }
            string definitionPath = "Assets/_Project/Settings/Stages/Stage03_Christmas.asset";
            var definition = ScriptableObject.CreateInstance<StageDefinition>();
            var destination = AssetDatabase.LoadAssetAtPath<Noddsay.Nodleihi.MapSelection.MapDestination>(DestinationPath);
            definition.displayName = destination ? destination.title : "크리스마스";
            definition.sceneName = "Stage03_Christmas"; definition.scenePath = ScenePath;
            definition.serverSceneKey = definition.sceneName; definition.courseNote = "눈꽃 길과 대형 트리를 지나는 크리스마스 레이스";
            AssetDatabase.CreateAsset(definition, definitionPath);
            var catalog = new SerializedObject(AssetDatabase.LoadAssetAtPath<StageCatalog>("Assets/_Project/Settings/Stages/StageCatalog.asset"));
            var entries = catalog.FindProperty("stages"); entries.InsertArrayElementAtIndex(entries.arraySize);
            entries.GetArrayElementAtIndex(entries.arraySize - 1).objectReferenceValue = definition; catalog.ApplyModifiedPropertiesWithoutUndo();
            if (!EditorBuildSettings.scenes.Any(s => s.path == ScenePath))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Concat(new[] { new EditorBuildSettingsScene(ScenePath, true) }).ToArray();
            AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(scene);
            Debug.Log("CHRISTMAS_RACE_READY " + ScenePath);
            InstallSleds();
        }
    }
}
