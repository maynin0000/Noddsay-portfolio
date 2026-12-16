using System;
using System.Linq;
using Noddsay.Christmas;
using Noddsay.EnvironmentPresentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static partial class ChristmasMapBuilder
    {
        /// <summary>
        /// The river's START/FINISH gates (timber posts, plaque and checkered line). They were authored for a
        /// 10.5 m half-width river, which is exactly the Christmas ice lane, so the prefabs are reused as they are.
        /// Scenery only: the finish is still decided by <see cref="ChristmasBoatMotor"/>.
        /// </summary>
        [MenuItem("noddsay/Christmas/6 Start and finish lines")]
        public static void InstallCourseMarkers()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
                throw new InvalidOperationException("Stop Play and open " + ScenePath + " as the active scene.");
            var style = AssetDatabase.LoadAssetAtPath<RaceCourseMarkerStyle>(RaceCourseMarkerInstaller.SettingsPath);
            if (!style) throw new InvalidOperationException("Course marker style missing: " + RaceCourseMarkerInstaller.SettingsPath);
            foreach (var old in scene.GetRootGameObjects().Where(g => g.name == RaceCourseMarkerInstaller.GroupName).ToArray()) Object.DestroyImmediate(old);
            var group = new GameObject(RaceCourseMarkerInstaller.GroupName);
            SceneManager.MoveGameObjectToScene(group, scene);
            foreach (var kind in new[] { RaceCourseMarker.MarkerKind.Start, RaceCourseMarker.MarkerKind.Finish })
            {
                bool start = kind == RaceCourseMarker.MarkerKind.Start;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RaceCourseMarkerInstaller.Prefabs + (start ? "/START_Gate.prefab" : "/FINISH_Gate.prefab"))
                    ?? throw new InvalidOperationException("Course marker prefab missing; run noddsay/Environment/Apply Start and Finish Markers in the river once.");
                var marker = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, group.transform)).GetComponent<RaceCourseMarker>();
                if (Mathf.Abs(marker.riverHalfWidth - ChristmasCourse.HalfWidth) > .2f)
                    throw new InvalidOperationException("Marker line width " + marker.riverHalfWidth + " no longer matches the ice lane.");
                // Same convention as the river: the checkered line just ahead of the crews, the FINISH line a few metres
                // before the authoritative finish so the sign hangs over the actual finish.
                float line = start ? StartLine : ChristmasCourse.Finish - style.finishRunInDistance;
                float sign = start ? line : ChristmasCourse.Finish;
                marker.routeDistance = line; marker.signRouteDistance = sign;
                marker.completionDistance = start ? ChristmasCourse.Start : ChristmasCourse.Finish;
                marker.transform.SetPositionAndRotation(ChristmasCourse.At(line), Quaternion.LookRotation(ChristmasCourse.Forward(line)));
                marker.sign.SetPositionAndRotation(ChristmasCourse.At(sign), Quaternion.LookRotation(ChristmasCourse.Forward(sign)));
                Recolour(marker.gameObject, start);
                PrefabUtility.RecordPrefabInstancePropertyModifications(marker);
                PrefabUtility.RecordPrefabInstancePropertyModifications(marker.transform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(marker.sign);
            }
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log("CHRISTMAS_COURSE_MARKERS start=" + StartLine + " finish=" + ChristmasCourse.Finish);
        }

        /// <summary>
        /// Christmas colours on the shared river gates, as overrides on this scene's instances only (the prefabs keep the river's
        /// turquoise and gold). START: green plaque, red trim, a green and snow-white checkered line. FINISH: red plaque, green trim,
        /// a candy-cane red and white line.
        /// </summary>
        private static void Recolour(GameObject gate, bool start)
        {
            Color red = new Color(.80f, .12f, .14f), green = new Color(.10f, .52f, .24f), snow = new Color(.98f, .97f, .93f);
            Color deepGreen = new Color(.05f, .27f, .14f), deepRed = new Color(.42f, .05f, .07f);
            var map = new System.Collections.Generic.Dictionary<string, Material>
            {
                ["Navy plaque"] = MarkerMaterial(start ? "Plaque deep green" : "Plaque deep red", start ? deepGreen : deepRed, false),
                ["Turquoise trim"] = MarkerMaterial("Trim red", red, false),
                ["Gold trim"] = MarkerMaterial("Trim green", green, false),
                ["Water line turquoise"] = MarkerMaterial("Line green", green, true),
                ["Water line navy"] = MarkerMaterial("Line red", red, true),
                ["Water line cream"] = MarkerMaterial("Line snow white", snow, true),
                ["Water line gold"] = MarkerMaterial(start ? "Line red" : "Line green", start ? red : green, true),
            };
            foreach (var renderer in gate.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials; bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] && map.TryGetValue(materials[i].name, out var christmas)) { materials[i] = christmas; changed = true; }
                if (changed) { renderer.sharedMaterials = materials; PrefabUtility.RecordPrefabInstancePropertyModifications(renderer); }
            }
        }

        private static Material MarkerMaterial(string name, Color colour, bool unlit)
        {
            string folder = Art + "/Markers", path = folder + "/" + name + ".mat";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Art, "Markers");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")) { name = name }; AssetDatabase.CreateAsset(material, path); }
            material.SetColor("_BaseColor", colour);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .18f);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
