using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static class RiverBoostSetup
    {
        public const string Folder = "Assets/_Project/Prefabs/Environment/RiverBoost";
        public const string PrefabPath = Folder + "/AlternatingRiverBoost.prefab";
        public const string ReportFolder = "Builds/RiverBoostReview";
        private const string GroupName = "River boost fields | gold downstream, red upstream";
        public const string SettingsPath = "Assets/_Project/Settings/RiverBoost.asset";
        public static float Side => GetSettings().tileSize;
        public static float Gap => GetSettings().gap;

        public static RiverBoostSettings GetSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<RiverBoostSettings>(SettingsPath);
            if (settings != null) return settings;
            settings = ScriptableObject.CreateInstance<RiverBoostSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            return settings;
        }

        [MenuItem("noddsay/Sandbox/Place Side-by-Side River Boosts")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode before placing boosts.");
            if (SceneManager.GetActiveScene().path != TropicalRiverSandboxBuilder.ScenePath)
                EditorSceneManager.OpenScene(TropicalRiverSandboxBuilder.ScenePath);
            Transform parent = null;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                    if (child.name.StartsWith("09 Signs", StringComparison.Ordinal)) parent = child;
            if (Object.FindObjectsByType<RiverBoostPad>().Length > 0) NormalizeExistingRows();
            else BuildRouteBoosts(parent);
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("RIVER_BOOST_PLACED: centred alternating rows; existing hand-placed locations and lane counts preserved.");
        }

        public static void BuildRouteBoosts(Transform parent)
        {
            PreparePrefabs();
            Transform existing = parent != null ? parent.Find(GroupName) : null;
            if (existing == null && parent == null)
                foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                    if (root.name == GroupName) existing = root.transform;
            if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);
            var group = new GameObject(GroupName);
            Undo.RegisterCreatedObjectUndo(group, "Create boost rows");
            group.transform.SetParent(parent, false);
            int index = 0;
            foreach (var marker in TropicalRiverCourse.GameplayMarkers)
            {
                if (!marker.name.StartsWith("Boost pad", StringComparison.Ordinal)) continue;
                var row = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RowPrefabPath(3, false)), group.transform);
                Undo.RegisterCreatedObjectUndo(row, "Place boost row");
                row.transform.position = TropicalRiverCourse.Center(marker.t);
                ArrangeRow(row.GetComponent<RiverBoostRow>(), true);
                NameRow(row.GetComponent<RiverBoostRow>(), ++index);
            }
        }

        public static string RowPrefabPath(int lanes, bool firstRed)
        {
            if (lanes != 3 && lanes != 4) throw new ArgumentOutOfRangeException(nameof(lanes));
            string pattern = lanes == 4 ? (firstRed ? "RYRY" : "YRYR") : (firstRed ? "RYR" : "YRY");
            return Folder + $"/RiverBoostRow_{lanes}_{pattern}.prefab";
        }

        [MenuItem("noddsay/Sandbox/River Boosts/Create or Update 3 and 4 Lane Prefabs")]
        public static void PreparePrefabs()
        {
            var settings = GetSettings();
            settings.Validate();
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            Material material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/RiverBoost.mat");
            if (material == null)
            {
                Shader shader = Shader.Find("Noddsay/Gameplay/River Boost Field");
                if (shader == null) throw new InvalidOperationException("River boost shader missing.");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, Folder + "/RiverBoost.mat");
            }
            var template = new GameObject("RiverBoostTile");
            var trigger = template.AddComponent<BoxCollider>();
            trigger.isTrigger = true; trigger.center = Vector3.zero; trigger.size = new Vector3(Side, settings.triggerHeight, Side);
            var visual = new GameObject("Surface");
            visual.transform.SetParent(template.transform, false);
            Mesh flat = SaveMesh(CreateTileMesh(settings), "Square");
            visual.AddComponent<MeshFilter>().sharedMesh = flat;
            var renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            template.AddComponent<RiverBoostPad>().Configure(settings);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(template, PrefabPath);
            Object.DestroyImmediate(template);

            for (int count = 3; count <= 4; count++)
            for (int firstRed = 0; firstRed <= 1; firstRed++)
            {
                var root = new GameObject(Path.GetFileNameWithoutExtension(RowPrefabPath(count, firstRed == 1)));
                try
                {
                    var row = root.AddComponent<RiverBoostRow>();
                    row.Configure(firstRed == 1, settings);
                    for (int lane = 0; lane < count; lane++) PrefabUtility.InstantiatePrefab(prefab, root.transform);
                    row.Arrange();
                    foreach (var lane in row.Lanes)
                    {
                        PrefabUtility.RecordPrefabInstancePropertyModifications(lane);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(lane.transform);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(lane.gameObject);
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, RowPrefabPath(count, firstRed == 1));
                }
                finally { Object.DestroyImmediate(root); }
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem("noddsay/Sandbox/River Boosts/Normalize Existing Rows (Keep Placement)")]
        public static void NormalizeExistingRows()
        {
            RiverBoostPlacement.Normalize();
        }

        /// <summary>
        /// Batch: <c>-executeMethod Noddsay.Editor.RiverBoostSetup.ApplyLanePatternsBatch -boostPatterns BoostArea_01=RYYY;BoostArea_05=YRY</c>.
        /// Opens the stage, rebuilds the tile prefabs from the settings asset, sets the named areas' lane directions (name prefix match),
        /// normalises every area (size, spacing and water fit from the settings) and verifies, then saves. Exit code 0 on success.
        /// </summary>
        public static void ApplyLanePatternsBatch()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                int at = Array.IndexOf(args, "-boostPatterns");
                string spec = at >= 0 && at + 1 < args.Length && !args[at + 1].StartsWith("-", StringComparison.Ordinal) ? args[at + 1] : "";
                EditorSceneManager.OpenScene(TropicalRiverSandboxBuilder.ScenePath, OpenSceneMode.Single);
                PreparePrefabs();
                var rows = Object.FindObjectsByType<RiverBoostRow>();
                foreach (string entry in spec.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] pair = entry.Split('=');
                    if (pair.Length != 2) throw new ArgumentException("Expected Area=Pattern: " + entry);
                    var matches = rows.Where(r => r.name.StartsWith(pair[0] + "_", StringComparison.Ordinal)).ToArray();
                    if (matches.Length != 1) throw new InvalidOperationException(pair[0] + ": expected one boost area, found " + matches.Length);
                    RiverBoostPlacement.ApplyLanePattern(matches[0], pair[1]);
                }
                RiverBoostPlacement.Normalize();
                VerifyLayouts();
                EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Directory.CreateDirectory(ReportFolder);
                File.WriteAllText(ReportFolder + "/apply-patterns.txt", "FAIL: " + exception);
                EditorApplication.Exit(1);
            }
        }

        public static void ArrangeRow(RiverBoostRow row, bool fitToRiver)
        {
            RiverBoostPlacement.Arrange(row, fitToRiver);
        }

        private static void NameRow(RiverBoostRow row, int index)
        {
            float distance = TropicalRiverCourse.Project(row.transform.position).Distance;
            row.name = $"BoostRow_{index:00}_{row.Lanes.Length}_{row.Pattern}_{distance:000}m";
            PrefabUtility.RecordPrefabInstancePropertyModifications(row.gameObject);
        }

        private static Mesh SaveMesh(Mesh mesh, string suffix)
        {
            string path = Folder + "/RiverBoost" + suffix + ".asset";
            mesh.name = Path.GetFileNameWithoutExtension(path);
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); return existing;
        }

        public static Mesh CreateTileMesh(RiverBoostSettings settings)
        {
            settings.Validate();
            int cells = settings.surfaceGrid;
            var vertices = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
            for (int z = 0; z <= cells; z++) for (int x = 0; x <= cells; x++)
            {
                var local = new Vector3((x / (float)cells - .5f) * settings.tileSize, 0f, (z / (float)cells - .5f) * settings.tileSize);
                vertices.Add(local); uv.Add(new Vector2(x / (float)cells, z / (float)cells));
                if (x == cells || z == cells) continue;
                int i = z * (cells + 1) + x;
                triangles.AddRange(new[] { i, i + cells + 1, i + 1, i + 1, i + cells + 1, i + cells + 2 });
            }
            var mesh = new Mesh { name = "River boost square water surface" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetUVs(1, uv); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        public static void BuildAndVerify()
        {
            try
            {
                Build();
                Directory.CreateDirectory(ReportFolder);
                VerifyLayouts();
                File.WriteAllText(ReportFolder + "/validation.txt", "PASS: centred 3/4-lane prefab patterns, uniform spacing, scene surface fit, shader compiled.\n");
                RiverBoostPlaytest.RunBatch();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Directory.CreateDirectory(ReportFolder);
                File.WriteAllText(ReportFolder + "/validation.txt", "FAIL: " + exception);
                EditorApplication.Exit(1);
            }
        }

        public static void VerifyLayouts()
        {
            Shader shader = Shader.Find("Noddsay/Gameplay/River Boost Field");
            if (shader == null || ShaderUtil.ShaderHasError(shader)) throw new Exception("Boost shader compilation failed.");
            for (int count = 3; count <= 4; count++)
            for (int red = 0; red <= 1; red++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RowPrefabPath(count, red == 1));
                if (prefab == null) throw new Exception("Boost row prefab missing.");
                VerifyRow(prefab.GetComponent<RiverBoostRow>());
                if (prefab.transform.localPosition != Vector3.zero || prefab.transform.localRotation != Quaternion.identity
                    || prefab.transform.localScale != Vector3.one) throw new Exception("Prefab root must have an identity transform.");
            }
            RiverBoostPlacement.Verify();
        }

        private static void VerifyRow(RiverBoostRow row)
        {
            if (row == null) throw new Exception("Boost row component missing.");
            var pads = row.Lanes;
            if (pads.Length == 0 || row.Settings == null) throw new Exception("Expected a configured row with at least one lane.");
            for (int i = 0; i < pads.Length; i++)
            {
                var pad = pads[i];
                float x = (i - (pads.Length - 1) * .5f) * (Side + row.Gap);
                if ((pad.transform.localPosition - Vector3.right * x).sqrMagnitude > .000001f
                    || pad.transform.localRotation != Quaternion.identity || pad.transform.localScale != Vector3.one)
                    throw new Exception(row.name + ": inconsistent lane spacing or pivot.");
                bool reverse = row.IsReverseLane(i);
                if (pad.IsReverse != reverse || pad.name != RiverBoostRow.LaneName(i, reverse))
                    throw new Exception(row.name + ": inconsistent lane pattern or name.");
                if (pad.Settings != row.Settings) throw new Exception("Lane and row settings must share the same asset.");
                Mesh mesh = pad.GetComponentInChildren<MeshFilter>().sharedMesh;
                if (mesh == null || new Vector2(mesh.bounds.center.x, mesh.bounds.center.z).sqrMagnitude > .000001f
                    || Mathf.Abs(mesh.bounds.size.x - Side) > .001f || Mathf.Abs(mesh.bounds.size.z - Side) > .001f)
                    throw new Exception("Boost tiles must have centred square meshes.");
            }
        }

    }
}
