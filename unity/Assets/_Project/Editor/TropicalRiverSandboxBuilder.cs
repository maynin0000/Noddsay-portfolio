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
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Builds the rowing sandbox from the purchased Synty packages. Vendor assets remain intact.</summary>
    public static class TropicalRiverSandboxBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Stage01_River.unity";
        private const string Vendor = "Assets/Synty/PolygonNatureBiomes/PNB_Tropical_Jungle";
        private const string Generic = "Assets/Synty/PolygonGeneric";
        private const string Core = "Assets/Synty/PNB_Core";
        private const string Art = "Assets/_Project/Art/Maps/JungleRiver";
        private const string Prefabs = "Assets/_Project/Prefabs/Environment/JungleRiver";
        private const string Settings = "Assets/_Project/Settings/JungleRiver";
        private const float SideCascadeLeft = 0.2f, SideCascadeRight = 0.962f;
        private static readonly string[] SearchFolders = { Vendor, Generic, Core };
        private static System.Random random;
        private static Material riverMaterial, caveRiverMaterial, sandMaterial, groundMaterial, waterfallMaterial;
        private static readonly Dictionary<string, GameObject> Sources = new Dictionary<string, GameObject>();
        private static readonly Dictionary<int, MeshCollider> BankColliders = new Dictionary<int, MeshCollider>();

        [MenuItem("noddsay/Sandbox/Open Tropical River")]
        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(ScenePath)) Generate();
            else EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("noddsay/Sandbox/Rebuild Synty Tropical River")]
        public static void Rebuild()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Rebuild Synty river sandbox",
                    "Replace the sandbox scene and its generated course meshes/materials? Manual edits inside the generated sandbox will be replaced. Synty source assets are preserved.", "Rebuild", "Cancel")) return;
            Generate();
        }

        public static void Generate()
        {
            if (!Directory.Exists(Vendor)) throw new InvalidOperationException("Import the purchased Synty Tropical Jungle Unity package first.");
            foreach (string path in new[] { Art + "/Meshes", Art + "/Materials", Prefabs, Settings, "Assets/_Project/Scenes/Sandbox" })
                Directory.CreateDirectory(path);
            AssetDatabase.Refresh();
            random = new System.Random(100206);
            Sources.Clear();
            BankColliders.Clear();
            PrepareMaterials();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ConfigureLighting();
            BuildEnvironment();
            var cameraObject = new GameObject("Preview Camera | 90s | Space pause | R restart");
            var camera = cameraObject.AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 60;
            camera.nearClipPlane = 0.15f;
            camera.farClipPlane = 1400;
            camera.allowHDR = true;
            cameraObject.AddComponent<AudioListener>();
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.requiresDepthTexture = true;
            data.requiresColorTexture = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            cameraObject.AddComponent<TropicalRiverPreview>().SampleCamera(0);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            if (SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.LookAt(TropicalRiverCourse.Center(0.15f), Quaternion.Euler(26, -10, 0), 45);
            Debug.Log("SYNTY_RIVER_READY " + ScenePath);
        }

        /// <summary>Replaces only generated course objects; keeps the current sky, lighting and canoe.</summary>
        [MenuItem("noddsay/Sandbox/Rebuild 90 Second Course (Keep Sky and Canoe)")]
        public static void RebuildCourseKeepingPresentation()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before rebuilding the course.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open Stage01_River first.");
            random = new System.Random(100206);
            Sources.Clear(); BankColliders.Clear();
            riverMaterial = Load<Material>(Art + "/Materials/River_Synty.mat");
            sandMaterial = Load<Material>(Art + "/Materials/SandBank_Synty.mat");
            groundMaterial = Load<Material>(Art + "/Materials/JungleBank_Synty.mat");
            waterfallMaterial = Load<Material>(Art + "/Materials/Waterfall_Synty.mat");
            caveRiverMaterial = EnsureCaveRiverMaterial();
            foreach (GameObject oldRoot in scene.GetRootGameObjects())
                if (oldRoot.name.StartsWith("JUNGLE RIVER", StringComparison.Ordinal))
                    Undo.DestroyObjectImmediate(oldRoot);
            BuildEnvironment();
            var vision = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<VisionTeamBoatDriver>()).SingleOrDefault();
            if (vision != null)
            {
                // Rebind both cameras and the replacement gates through the saved race settings.
                VisionRaceSetup.SetupRiverSandbox();
            }
            else
            {
                var boat = Object.FindAnyObjectByType<KeyboardRowingBoat>();
                if (boat != null)
                {
                    Undo.RecordObject(boat.transform, "Move canoe to new launch");
                    float start = 7f / TropicalRiverCourse.ApproximateLength;
                    boat.transform.SetPositionAndRotation(TropicalRiverCourse.Center(start) + Vector3.up * 0.03f,
                        Quaternion.LookRotation(TropicalRiverCourse.Tangent(start)));
                    PrefabUtility.RecordPrefabInstancePropertyModifications(boat.transform);
                }
            }
            var preview = Object.FindAnyObjectByType<TropicalRiverPreview>();
            if (preview != null) preview.DurationSeconds = 90;
            Physics.SyncTransforms();
            if (Camera.main != null && Camera.main.TryGetComponent(out BoatFollowCamera follow)) follow.Snap();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            foreach (string guid in AssetDatabase.FindAssets("", new[] { Art, Prefabs }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(path));
            }
            Debug.Log("RIVER_90_READY length=" + TropicalRiverCourse.ApproximateLength.ToString("F2"));
        }

        private static void BuildEnvironment()
        {
            string oldWater = Art + "/Meshes/RiverSurface_296m.asset";
            string newWater = Art + "/Meshes/RiverSurface_90s.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(oldWater) != null && AssetDatabase.LoadAssetAtPath<Mesh>(newWater) == null)
            {
                string error = AssetDatabase.MoveAsset(oldWater, newWater);
                if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
            }
            Transform root = Group("JUNGLE RIVER | Synty environment sandbox");
            Transform course = Group("01 River course with height profile", root);
            Transform rocks = Group("02 Synty shoreline and cliffs", root);
            Transform jungle = Group("03 Synty jungle canopy and understory", root);
            Transform landmarks = Group("04 Waterfalls and route landmarks", root);
            Transform distant = Group("05 Distant jungle", root);
            Transform route = Group("06 Course reference and fall recovery", root);
            Transform hazards = Group("07 Low logs and uphill rapids", root);
            Transform cave = Group("08 Plunge waterfall and dark cave", root);
            Transform markers = Group("09 Signs and future gameplay markers", root);

            Mesh waterMesh = SaveMesh(Ribbon(0.03f, 0.18f, -0.07f, TropicalRiverCourse.CaveStart), "RiverSurface_90s");
            Mesh caveWaterMesh = SaveMesh(Ribbon(0.03f, 0.18f, TropicalRiverCourse.CaveStart, TropicalRiverCourse.CaveEnd), "RiverSurface_Cave");
            Mesh finishWaterMesh = SaveMesh(Ribbon(0.03f, 0.18f, TropicalRiverCourse.CaveEnd, 1.08f), "RiverSurface_Finish");
            Mesh bedMesh = SaveMesh(Ribbon(-3.5f, -0.18f, -0.07f, 1.08f), "Riverbed_UnrailedCrossing");
            MakeMesh("Flowing river | launch to cave mouth", waterMesh, new[] { riverMaterial }, course);
            MakeMesh("Cave river | darker water", caveWaterMesh, new[] { caveRiverMaterial }, course);
            MakeMesh("Finish cove river", finishWaterMesh, new[] { riverMaterial }, course);
            MakeMesh("Riverbed | sky river has no side barrier", bedMesh, new[] { sandMaterial }, course, true);
            for (int side = -1; side <= 1; side += 2)
            {
                Mesh bank = SaveMesh(BankMesh(side), side < 0 ? "Bank_Left" : "Bank_Right");
                var bankObject = MakeMesh(side < 0 ? "Left bank" : "Right bank", bank, new[] { sandMaterial, groundMaterial }, course, true);
                BankColliders[side] = bankObject.GetComponent<MeshCollider>();
                Physics.SyncTransforms();
                PopulateShore(side, rocks, jungle, distant);
            }
            Mesh skirt = SaveMesh(CrossingSkirt(), "Crossing_StoneUnderside");
            MakeMesh("Stone underneath the sky river", skirt, new[] { groundMaterial }, course);
            BuildWaterfall(SideCascadeLeft, -1, 12, landmarks);
            BuildWaterfall(SideCascadeRight, 1, 10, landmarks);
            BuildLandmarks(landmarks);
            BuildLowLogs(hazards);
            BuildRapids(hazards);
            BuildPlunge(cave);
            BuildCave(cave);
            BuildSignsAndMarkers(markers);
            RiverBoostSetup.BuildRouteBoosts(markers);
            BuildCheckpointGates(markers);
            ItemRaceSetup.BuildRouteItemBoxes(markers);
            ConfigureRecovery(route);
            JungleRiverFoliageMaterials.Apply(root, false);
            JungleRiverVegetationPolish.Polish(root, false);
        }

        private static T Load<T>(string path) where T : Object
        {
            T result = AssetDatabase.LoadAssetAtPath<T>(path);
            if (result == null) throw new InvalidOperationException("Missing Synty asset: " + path);
            return result;
        }

        private static T Save<T>(T source, string path) where T : Object
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null) { AssetDatabase.CreateAsset(source, path); return source; }
            EditorUtility.CopySerialized(source, existing);
            Object.DestroyImmediate(source);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void PrepareMaterials()
        {
            var river = new Material(Load<Material>(Vendor + "/Materials/Water_River.mat")) { name = "River_Synty" };
            river.enableInstancing = true;
            river.SetFloat("_Normal_Tiling", 3.5f);
            river.SetFloat("_Normal_Intensity", 0.45f);
            river.SetFloat("_Normal_Pan_Speed", 1.1f);
            river.SetFloat("_Smoothness", 0.72f);
            river.SetFloat("_Shallows_Opacity", 1);
            river.SetFloat("_Deep_Height", 0.25f);
            river.SetFloat("_Very_Deep_Height", 1.8f);
            river.SetFloat("_Enable_Caustics", 0);
            river.SetColor("_Shallow_Color", new Color(0.18f, 0.63f, 0.64f, 1));
            river.SetColor("_Deep_Color", new Color(0.06f, 0.48f, 0.53f, 1));
            river.SetColor("_Very_Deep_Color", new Color(0.045f, 0.36f, 0.44f, 1));
            river.SetFloat("_Enable_Ocean_Wave", 1);
            river.SetFloat("_Ocean_Wave_Height", 0.08f);
            river.SetFloat("_OceanWaveFrequency", 10);
            river.SetFloat("_Ocean_Wave_Speed", 1.1f);
            riverMaterial = Save(river, Art + "/Materials/River_Synty.mat");
            caveRiverMaterial = Save(CaveRiverVariant(riverMaterial), Art + "/Materials/River_Cave_Synty.mat");
            var waterfall = new Material(Load<Material>(Vendor + "/Materials/Water_Waterfall.mat")) { name = "Waterfall_Synty" };
            waterfall.SetFloat("_Normal_Tiling", 2);
            waterfall.SetFloat("_Normal_Intensity", 0.25f);
            waterfall.SetFloat("_Smoothness", 0.48f);
            waterfall.SetFloat("_Base_Opacity", 0.92f);
            waterfall.SetFloat("_Shallows_Opacity", 0.92f);
            waterfall.SetFloat("_Deep_Height", 0.25f);
            waterfall.SetFloat("_Very_Deep_Height", 1);
            waterfall.SetColor("_Shallow_Color", new Color(0.48f, 0.76f, 0.79f, 1));
            waterfall.SetColor("_Deep_Color", new Color(0.32f, 0.66f, 0.72f, 1));
            waterfall.SetColor("_Very_Deep_Color", new Color(0.25f, 0.58f, 0.65f, 1));
            waterfall.SetColor("_Scrolling_Texture_Tint", new Color(0.9f, 0.97f, 1, 1));
            waterfall.SetFloat("_Scrolling_Texture_Opacity", 1);
            waterfall.SetVector("_Scrolling_Texture_Tiling", new Vector4(2.8f, 0.9f, 0, 0));
            waterfallMaterial = Save(waterfall, Art + "/Materials/Waterfall_Synty.mat");
            var ground = new Material(Load<Material>(Vendor + "/Materials/Triplanar/Rock_Grass_Triplanar_01.mat")) { name = "JungleBank_Synty" };
            ground.enableInstancing = true;
            groundMaterial = Save(ground, Art + "/Materials/JungleBank_Synty.mat");
            var sand = new Material(groundMaterial) { name = "SandBank_Synty" };
            Texture2D albedo = FindTexture("Sand_Texture_01");
            Texture2D normal = FindTexture("Sand_Normals_01");
            foreach (string axis in new[] { "Top", "Side", "Bottom" })
            {
                sand.SetTexture("_Triplanar_Texture_" + axis, albedo);
                sand.SetTexture("_Triplanar_Normal_Texture_" + axis, normal);
            }
            sandMaterial = Save(sand, Art + "/Materials/SandBank_Synty.mat");
        }

        private static Material CaveRiverVariant(Material source)
        {
            var cave = new Material(source) { name = "River_Cave_Synty" };
            cave.SetColor("_Shallow_Color", new Color(0.05f, 0.14f, 0.16f, 1));
            cave.SetColor("_Deep_Color", new Color(0.02f, 0.07f, 0.1f, 1));
            cave.SetColor("_Very_Deep_Color", new Color(0.01f, 0.04f, 0.06f, 1));
            cave.SetFloat("_Enable_Ocean_Wave", 0);
            cave.SetFloat("_Smoothness", 0.85f);
            cave.SetFloat("_Normal_Intensity", 0.25f);
            return cave;
        }

        /// <summary>The course-only rebuild never regenerates vendor-derived materials, so create the cave water once.</summary>
        private static Material EnsureCaveRiverMaterial()
        {
            string path = Art + "/Materials/River_Cave_Synty.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            Material cave = CaveRiverVariant(riverMaterial);
            AssetDatabase.CreateAsset(cave, path);
            return cave;
        }

        private static Texture2D FindTexture(string name)
        {
            string path = AssetDatabase.FindAssets(name + " t:Texture2D", new[] { Vendor })
                .Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == name);
            if (path == null) throw new InvalidOperationException("Missing vendor texture: " + name);
            return Load<Texture2D>(path);
        }

        private static Mesh SaveMesh(Mesh mesh, string name)
        {
            mesh.name = name;
            string path = Art + "/Meshes/" + name + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            // Explicit native setters keep rendered GPU buffers and physics geometry in sync.
            existing.Clear(false);
            existing.indexFormat = mesh.indexFormat;
            existing.vertices = mesh.vertices;
            existing.normals = mesh.normals;
            existing.tangents = mesh.tangents;
            existing.uv = mesh.uv;
            existing.colors = mesh.colors;
            existing.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++) existing.SetIndices(mesh.GetIndices(i), mesh.GetTopology(i), i, false);
            // Recompute from the written vertices: copying the draft's bounds left the checkpoint bands with a zero box, so they culled.
            existing.RecalculateBounds();
            existing.name = name;
            existing.UploadMeshData(false);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }

        private static Transform Group(string name, Transform parent = null)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        private static GameObject MakeMesh(string name, Mesh mesh, Material[] materials, Transform parent, bool collision = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            if (collision) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        private static float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        private static Color Hex(string text) { ColorUtility.TryParseHtmlString(text, out Color color); return color; }
        private static Vector3 Center(float t)
        {
            if (t < 0) return TropicalRiverCourse.Center(0) + TropicalRiverCourse.Tangent(0) * (t * TropicalRiverCourse.ApproximateLength);
            if (t > 1) return TropicalRiverCourse.Center(1) + TropicalRiverCourse.Tangent(1) * ((t - 1) * TropicalRiverCourse.ApproximateLength);
            return TropicalRiverCourse.Center(t);
        }
        private static Vector3 Flat(Vector3 p) => new Vector3(p.x, 0f, p.z);

        /// <summary>Bank height above the local water level: rising shore, rolling noise, 30 m drop beside the sky river.</summary>
        private static float Height(float t, float offset, int side)
        {
            float rolling = Mathf.PerlinNoise(t * 14 + 4, offset * 0.1f + side * 2) * Mathf.Min(offset * 0.20f, 3.5f);
            return 0.05f + Mathf.Min(offset, 24) * 0.23f + rolling - TropicalRiverCourse.OpenReachWeight(t) * 30;
        }

        private static Vector3 BankPoint(float t, int side, float offset)
        {
            offset = Mathf.Min(offset, BankExtent(t, side));
            return Center(t) + TropicalRiverCourse.Right(t) * side * (TropicalRiverCourse.HalfWidth(t) + offset)
                + Vector3.up * Height(t, offset, side);
        }

        private static float BankExtent(float t, int side)
        {
            // The rapids leg and the finish leg run 48 m apart at different water levels; narrower
            // banks keep their ribbons from stacking into a terrace with trees hanging in the air.
            float limit = 28;
            if (side > 0 && t > 0.50f && t < 0.70f) limit = 14;
            if (side < 0 && t > 0.86f) limit = 16;
            Vector3 before = TropicalRiverCourse.Tangent(t - 0.002f), after = TropicalRiverCourse.Tangent(t + 0.002f);
            float angle = Mathf.Atan2(Vector3.Cross(before, after).y, Vector3.Dot(before, after));
            if (angle * side <= 0.001f) return limit;
            float distance = Vector3.Distance(Flat(Center(t - 0.002f)), Flat(Center(t + 0.002f)));
            // A wide ribbon on the inside of a hairpin folds over the river.
            return Mathf.Clamp(distance / Mathf.Abs(angle) - TropicalRiverCourse.HalfWidth(t) - 3, 12, limit);
        }

        private static Mesh Ribbon(float height, float widthOffset, float tStart, float tEnd)
        {
            int rows = Mathf.Max(8, Mathf.CeilToInt((tEnd - tStart) * 365f));
            const int columns = 24;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            var colors = new List<Color>();
            for (int z = 0; z <= rows; z++)
            {
                float t = Mathf.Lerp(tStart, tEnd, z / (float)rows);
                for (int x = 0; x <= columns; x++)
                {
                    float u = x / (float)columns;
                    Vector3 position = Center(t) + TropicalRiverCourse.Right(t) * ((u * 2 - 1) * (TropicalRiverCourse.HalfWidth(t) + widthOffset)) + Vector3.up * height;
                    vertices.Add(position);
                    uv.Add(new Vector2(position.x * 0.1f, position.z * 0.1f));
                    colors.Add(Color.white);
                    if (z < rows && x < columns)
                    {
                        int a = z * (columns + 1) + x;
                        indices.AddRange(new[] { a, a + columns + 1, a + 1, a + 1, a + columns + 1, a + columns + 2 });
                    }
                }
            }
            var result = new Mesh { indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            result.SetVertices(vertices); result.SetUVs(0, uv); result.SetColors(colors); result.SetTriangles(indices, 0);
            result.RecalculateNormals(); result.RecalculateTangents(); result.RecalculateBounds();
            Bounds bounds = result.bounds; bounds.Expand(new Vector3(0, 1, 0)); result.bounds = bounds;
            return result;
        }

        private static Mesh BankMesh(int side)
        {
            var mesh = new MeshDraft(2);
            float[] offsets = { -0.05f, 1.8f, 4, 8, 14, 20, 28 };
            const int rows = 320;
            Vector3 Point(int row, int column)
            {
                float t = Mathf.Lerp(-0.09f, 1.12f, row / (float)rows);
                float offset = offsets[column] <= 4 ? offsets[column]
                    : Mathf.Lerp(4, BankExtent(t, side), (offsets[column] - 4) / 24);
                Vector3 p = BankPoint(t, side, offset);
                if (column == 0) p.y = TropicalRiverCourse.SurfaceHeight(t) - 0.45f - TropicalRiverCourse.OpenReachWeight(t) * 30;
                return p;
            }
            for (int row = 0; row < rows; row++)
                for (int col = 0; col < offsets.Length - 1; col++)
                {
                    Vector3 a = Point(row, col), b = Point(row + 1, col), c = Point(row + 1, col + 1), d = Point(row, col + 1);
                    if (side > 0) mesh.Quad(a, b, c, d, col < 2 ? 0 : 1);
                    else mesh.Quad(d, c, b, a, col < 2 ? 0 : 1);
                }
            return mesh.Build();
        }

        private static Mesh CrossingSkirt()
        {
            var mesh = new MeshDraft(1);
            const int rows = 60;
            Vector3 Point(int row, int side, float y)
            {
                float t = Mathf.Lerp(TropicalRiverCourse.OpenReachStart - 0.025f, TropicalRiverCourse.OpenReachEnd + 0.015f, row / (float)rows);
                return Center(t) + TropicalRiverCourse.Right(t) * side * (TropicalRiverCourse.HalfWidth(t) - 0.18f) + Vector3.up * y;
            }
            for (int i = 0; i < rows; i++)
            {
                mesh.Quad(Point(i, -1, -5), Point(i + 1, -1, -5), Point(i + 1, -1, -3.5f), Point(i, -1, -3.5f), 0);
                mesh.Quad(Point(i, 1, -3.5f), Point(i + 1, 1, -3.5f), Point(i + 1, 1, -5), Point(i, 1, -5), 0);
                mesh.Quad(Point(i, 1, -5), Point(i + 1, 1, -5), Point(i + 1, -1, -5), Point(i, -1, -5), 0);
            }
            return mesh.Build();
        }

        private const float CaveArchHeight = 11f, CaveWallOffset = 3.5f, CaveShellThickness = 3.5f;

        /// <summary>A point on the cave's inner roof (angle 0 = right bank edge, π = left) or on the thicker, lumpier outer hill surface.</summary>
        private static Vector3 CaveSurfacePoint(float t, float angle, bool outer)
        {
            float lateral = TropicalRiverCourse.HalfWidth(t) + CaveWallOffset;
            float arch = CaveArchHeight;
            float bump = 1f + 0.24f * (Mathf.PerlinNoise(t * 60f, angle * 1.7f) - 0.5f);
            if (outer)
            {
                lateral += CaveShellThickness;
                arch += CaveShellThickness;
                // Always outside the inner roof even where the inner bump peaks and the outer dips.
                bump = 1.11f + 0.38f * (Mathf.PerlinNoise(t * 25f + 7f, angle * 1.1f + 3f) - 0.5f);
            }
            return Center(t) + TropicalRiverCourse.Right(t) * (Mathf.Cos(angle) * lateral * bump)
                + Vector3.up * (Mathf.Sin(angle) * arch * bump - 0.8f);
        }

        /// <summary>
        /// Arched rock shell over a cave stretch: inner roof, a 3.5 m thicker outer hill and, at the
        /// mouth and exit, a rim joining the two so the opening shows solid rock instead of a paper edge.
        /// Both windings are emitted so the shell is visible from inside and outside.
        /// </summary>
        private static Mesh CaveShell(float tStart, float tEnd, bool capStart, bool capEnd)
        {
            var mesh = new MeshDraft(1);
            int rows = Mathf.Max(4, Mathf.CeilToInt((tEnd - tStart) * TropicalRiverCourse.ApproximateLength / 1.6f));
            const int segments = 14;
            Vector3 Point(int row, int segment, bool outer) =>
                CaveSurfacePoint(Mathf.Lerp(tStart, tEnd, row / (float)rows), segment / (float)segments * Mathf.PI, outer);
            void DoubleQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { mesh.Quad(a, b, c, d, 0); mesh.Quad(d, c, b, a, 0); }
            for (int row = 0; row < rows; row++)
                for (int segment = 0; segment < segments; segment++)
                {
                    DoubleQuad(Point(row, segment, false), Point(row + 1, segment, false), Point(row + 1, segment + 1, false), Point(row, segment + 1, false));
                    DoubleQuad(Point(row, segment, true), Point(row + 1, segment, true), Point(row + 1, segment + 1, true), Point(row, segment + 1, true));
                }
            foreach (int row in new[] { capStart ? 0 : -1, capEnd ? rows : -1 })
            {
                if (row < 0) continue;
                for (int segment = 0; segment < segments; segment++)
                    DoubleQuad(Point(row, segment, false), Point(row, segment + 1, false), Point(row, segment + 1, true), Point(row, segment, true));
            }
            return mesh.Build();
        }

        /// <summary>Stone brow, rim boulders and hanging vines so each opening reads as a heavy rock mouth.</summary>
        private static void DressCaveMouth(Transform parent, float t, int direction)
        {
            Vector3 right = TropicalRiverCourse.Right(t);
            Vector3 outward = TropicalRiverCourse.Tangent(t) * direction;
            float half = TropicalRiverCourse.HalfWidth(t);
            // A slim stone beam across the top of the opening: wide, but shallow enough never to reach the landing water.
            Vector3 brow = CaveSurfacePoint(t, Mathf.PI * 0.5f, false) + outward * 0.5f + Vector3.up * 1.4f;
            GameObject lintel = PlaceAcross("SM_Env_Rock_Cliff_02", brow, right, (half + CaveWallOffset + 2f) * 2f, 5f, parent);
            lintel.name = "Cave brow";
            foreach (int side in new[] { -1, 1 })
                for (int i = 0; i < 3; i++)
                {
                    float a = Mathf.Lerp(0.14f, 0.42f, i / 2f) * Mathf.PI;
                    float angle = side > 0 ? a : Mathf.PI - a;
                    Vector3 point = CaveSurfacePoint(t, angle, true) + outward * R(0f, 2.5f);
                    Place("SM_Env_Rock_0" + (1 + random.Next(6)), point - Vector3.up * 0.8f, R(2.5f, 4.2f), R(0, 360), parent, 1.2f);
                }
            for (int i = 0; i < 5; i++)
            {
                float lateral = Mathf.Lerp(-0.85f, 0.85f, i / 4f) * half;
                float angle = Mathf.Acos(Mathf.Clamp(lateral / (half + CaveWallOffset), -1f, 1f));
                Vector3 rim = CaveSurfacePoint(t, angle, false) + outward * 0.4f + Vector3.up * 0.4f;
                // Short over the channel so ducking rowers never brush them; longer towards the walls.
                GameObject vine = PlaceHanging("SM_Env_Vines_0" + (1 + random.Next(5)), rim, Mathf.Abs(lateral) < 3.5f ? R(3f, 4.5f) : R(4.5f, 7f),
                    Quaternion.LookRotation(outward).eulerAngles.y, parent);
                foreach (var collider in vine.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            }
        }

        /// <summary>Boulders, bushes and ferns over the outer hill so it looks overgrown rather than smooth.</summary>
        private static void ScatterOnDome(Transform parent, float start, float end)
        {
            int count = Mathf.RoundToInt((end - start) * TropicalRiverCourse.ApproximateLength / 3.5f);
            for (int i = 0; i < count; i++)
            {
                float t = Mathf.Lerp(start + 0.004f, end - 0.004f, (i + 0.5f) / count);
                Vector3 point = CaveSurfacePoint(t, R(0.18f, 0.82f) * Mathf.PI, true);
                if (i % 3 == 0) Place("SM_Env_Rock_0" + (1 + random.Next(6)), point - Vector3.up * 0.9f, R(2.4f, 4.5f), R(0, 360), parent, 1.2f);
                else if (i % 3 == 1) Place("SM_Env_Bush_Tropical_0" + (1 + random.Next(4)), point - Vector3.up * 0.35f, R(1.4f, 2.4f), R(0, 360), parent);
                else Place("SM_Env_Fern_0" + (1 + random.Next(4)), point - Vector3.up * 0.25f, R(1f, 1.8f), R(0, 360), parent);
            }
        }

        private static GameObject Source(string name)
        {
            if (Sources.TryGetValue(name, out GameObject result)) return result;
            string path = AssetDatabase.FindAssets(name + " t:Prefab", SearchFolders)
                .Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == name);
            if (path == null) throw new InvalidOperationException("Missing Synty prefab: " + name);
            return Sources[name] = Load<GameObject>(path);
        }

        private static Bounds BoundsOf(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("No mesh renderers on " + go.name);
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        private static GameObject Place(string name, Vector3 position, float height, float yaw, Transform parent, float width = 1, float maxFootprint = 0)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Source(name));
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, yaw, 0));
            float scale = height / Mathf.Max(0.05f, BoundsOf(go).size.y);
            // Ground vines are almost flat: height alone would enlarge them to
            // tens of metres. Bound the footprint as well as the vertical size.
            // Palm 02 is a naturally leaning tree; scaling its short height to a
            // tall palm's height otherwise produces a 30 m horizontal trunk.
            float footprintLimit = maxFootprint > 0 ? maxFootprint
                : name == "SM_Env_Tree_Palm_02" ? 12f
                : name.Contains("Creeper") || name.Contains("Ground_Cover") ? 4f
                : name.StartsWith("SM_Env_Rock_0", StringComparison.Ordinal) ? 9f : 0;
            if (footprintLimit > 0)
            {
                Vector3 size = BoundsOf(go).size;
                float footprint = Mathf.Max(size.x, size.z);
                if (name == "SM_Env_Tree_Palm_02")
                {
                    Quaternion rotation = go.transform.rotation;
                    go.transform.rotation = Quaternion.identity;
                    size = BoundsOf(go).size;
                    footprint = new Vector2(size.x, size.z).magnitude;
                    go.transform.rotation = rotation;
                }
                scale = Mathf.Min(scale, footprintLimit / (footprint * width));
            }
            go.transform.localScale *= scale;
            go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(width, 1, width));
            Bounds bounds = BoundsOf(go);
            go.transform.position = position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            return go;
        }

        /// <summary>Places a prop with the top of its bounds at the ceiling point, for stalactites.</summary>
        private static GameObject PlaceHanging(string name, Vector3 ceiling, float height, float yaw, Transform parent)
        {
            GameObject go = Place(name, ceiling, height, yaw, parent);
            Bounds bounds = BoundsOf(go);
            go.transform.position += Vector3.up * (ceiling.y - bounds.max.y);
            return go;
        }

        /// <summary>Lays a trunk across a direction: its longest horizontal axis follows the direction and is stretched to the span.</summary>
        private static GameObject PlaceAcross(string name, Vector3 center, Vector3 direction, float span, float thickness, Transform parent)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Source(name));
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            Bounds raw = BoundsOf(go);
            bool alongX = raw.size.x >= raw.size.z;
            float axisLength = Mathf.Max(0.05f, alongX ? raw.size.x : raw.size.z);
            float girth = Mathf.Max(0.05f, raw.size.y);
            float lengthScale = span / axisLength, girthScale = thickness / girth;
            go.transform.localScale = alongX ? new Vector3(lengthScale, girthScale, girthScale) : new Vector3(girthScale, girthScale, lengthScale);
            go.transform.rotation = alongX
                ? Quaternion.LookRotation(Quaternion.AngleAxis(-90f, Vector3.up) * direction)
                : Quaternion.LookRotation(direction);
            Bounds bounds = BoundsOf(go);
            go.transform.position += center - bounds.center;
            return go;
        }

        private static GameObject OnBank(string name, float t, int side, float offset, float height, Transform parent, float width = 1)
        {
            GameObject go = Place(name, BankPoint(t, side, offset), height, R(0, 360), parent, width);
            bool tree = name.StartsWith("SM_Env_Tree_", StringComparison.Ordinal);
            // Rock, cliff and dock variants differ in footprint: keep every solid prop out of the
            // water corridor so a random pick can never park the canoe on top of it.
            if (!tree && !name.StartsWith("SM_Env_Creeper", StringComparison.Ordinal)) KeepOutOfChannel(go, side);
            // The rendered bank interpolates a coarse grid, so its height differs
            // from the analytic noise function between samples. Ground props on
            // the actual mesh instead of leaving roots above the valley rim.
            Bounds bounds = BoundsOf(go);
            if (tree)
            {
                // A bent palm's canopy centre is not its planting point.
                Vector3 plantingPoint = BankPoint(t, side, offset);
                go.transform.position = new Vector3(plantingPoint.x, go.transform.position.y, plantingPoint.z);
            }
            Vector3 foot = tree ? go.transform.position : bounds.center;
            var ray = new Ray(new Vector3(foot.x, 100, foot.z), Vector3.down);
            if (BankColliders.TryGetValue(side, out MeshCollider bank) && bank.Raycast(ray, out RaycastHit hit, 200))
            {
                float currentFoot = tree ? go.transform.position.y : bounds.min.y;
                go.transform.position += Vector3.up * (hit.point.y - currentFoot - (tree ? 0.25f : 0.03f));
            }
            return go;
        }

        /// <summary>Slides a prop outward until its footprint leaves the water, allowing a small shoreline overlap.</summary>
        private static void KeepOutOfChannel(GameObject go, int side, float allowedIntrusion = 0.8f)
        {
            Bounds bounds = BoundsOf(go);
            float worst = 0f;
            foreach (Vector3 corner in new[]
                     {
                         new Vector3(bounds.min.x, 0, bounds.min.z), new Vector3(bounds.max.x, 0, bounds.min.z),
                         new Vector3(bounds.min.x, 0, bounds.max.z), new Vector3(bounds.max.x, 0, bounds.max.z),
                         new Vector3(bounds.center.x, 0, bounds.center.z)
                     })
            {
                TropicalRiverCourse.RouteProjection p = TropicalRiverCourse.Project(corner);
                worst = Mathf.Max(worst, TropicalRiverCourse.HalfWidth(p.Parameter) - allowedIntrusion - Mathf.Sqrt(p.SqrDistance));
            }
            if (worst <= 0f) return;
            TropicalRiverCourse.RouteProjection center = TropicalRiverCourse.Project(bounds.center);
            go.transform.position += TropicalRiverCourse.Right(center.Parameter) * side * worst;
        }

        private static bool CascadeGap(float t, int side) => side < 0 ? Mathf.Abs(t - SideCascadeLeft) < 0.022f : Mathf.Abs(t - SideCascadeRight) < 0.022f;
        private static bool OpenBank(float t) => TropicalRiverCourse.OpenReachWeight(t) > 0.02f;
        private static bool CaveBank(float t) => TropicalRiverCourse.CaveWeight(t) > 0.02f;
        private static bool PlungeBank(float t) => t > TropicalRiverCourse.OpenReachEnd - 0.01f && t < TropicalRiverCourse.CaveStart;

        private static void PopulateShore(int side, Transform rocks, Transform jungle, Transform distant)
        {
            for (int i = 0; i < 112; i++)
            {
                float t = -0.035f + i / 108f + R(-0.003f, 0.003f);
                if (OpenBank(t) || CascadeGap(t, side)) continue;
                bool cave = CaveBank(t), plunge = PlungeBank(t);
                OnBank("SM_Env_Rock_0" + (1 + random.Next(6)), t, side, R(0.6f, 2.2f), R(1.0f, 3.4f), rocks, R(1.05f, 1.75f));
                if (i % 5 == 0 && !cave)
                    OnBank("SM_Env_Rock_Cliff_0" + (1 + random.Next(3)), t, side, R(5.8f, 8.5f), R(4.8f, 8.5f), rocks, 1.2f);
                // The cave floor keeps its boulders; ferns and flowers would look wrong in the dark.
                if (cave || plunge) continue;
                OnBank(i % 2 == 0 ? "SM_Env_Fern_02" : "SM_Env_Bush_Tropical_01", t, side, R(2.5f, 4.8f), R(1.0f, 2.2f), jungle);
                if (i % 3 == 1) OnBank("SM_Env_Flowers_02", t, side, R(3.2f, 5.5f), R(0.6f, 1.2f), jungle);
                if (i % 2 == 1) OnBank("SM_Env_Ground_Cover_01", t, side, R(1.0f, 2.4f), R(0.35f, 0.65f), jungle, 1.5f);
            }
            for (int i = 0; i < 42; i++)
            {
                float t = -0.02f + i / 40f + R(-0.008f, 0.008f);
                if (OpenBank(t) || CascadeGap(t, side) || PlungeBank(t)) continue;
                // Trees stay clear of the cave shell footprint.
                float nearest = CaveBank(t) ? 9f : 5f;
                OnBank("SM_Env_Tree_Palm_0" + (1 + random.Next(4)), t, side, R(nearest, 11), R(11.5f, 18), jungle);
                OnBank("SM_Env_Tree_Banana_0" + (1 + random.Next(3)), t + 0.014f, side, R(nearest, 9.5f), R(4.0f, 7.0f), jungle);
                if (i % 2 == 0)
                    OnBank("SM_Env_Tree_Forest_02", t - 0.008f, side, R(Mathf.Max(5.5f, nearest), 10f), R(8.5f, 11), jungle);
            }
            foreach (float baseT in new[] { 0.015f, 0.15f, 0.245f, 0.33f, 0.44f, 0.555f, 0.9f, 0.96f, 0.99f })
            {
                float t = baseT + side * 0.009f;
                if (CascadeGap(t, side) || OpenBank(t) || CaveBank(t) || PlungeBank(t)) continue;
                OnBank("SM_Env_Tree_Forest_01", t, side, R(7.5f, 11.5f), R(13, 19), jungle);
                OnBank("SM_Env_Bush_Palm_01", t - 0.009f, side, R(3.5f, 6), R(2, 3.2f), jungle);
                OnBank("SM_Env_Creeper_Vine_01", t + 0.009f, side, R(5.0f, 7.5f), R(3.0f, 4.5f), jungle);
            }
            for (int i = 0; i < 48; i++)
            {
                float t = -0.05f + i / 44f + side * 0.014f;
                OnBank(i % 3 == 0 ? "SM_Env_Tree_Pohutukawa_01" : "SM_Env_Tree_Forest_02", t, side, R(16, 24), R(10, 18), distant);
            }
        }

        private static void BuildWaterfall(float t, int side, float height, Transform parent)
        {
            Transform assembly = Group(side > 0 ? "Sunlit waterfall" : "Jungle return waterfall", parent);
            Vector3 point = BankPoint(t, side, 0.4f);
            point.y = TropicalRiverCourse.SurfaceHeight(t);
            assembly.position = point;
            Vector3 inward = -TropicalRiverCourse.Right(t) * side;
            Vector3 along = TropicalRiverCourse.Tangent(t);
            float heading = Quaternion.LookRotation(inward).eulerAngles.y;
            for (int i = -1; i <= 1; i++)
            {
                Vector3 rockPoint = point - inward * (3.5f + Mathf.Abs(i) * 0.8f) + along * (i * 4.3f);
                Place("SM_Env_Rock_Cliff_01", rockPoint, height + (i == 0 ? -0.5f : R(0.2f, 1.2f)), heading, assembly);
                if (i != 0) Place("SM_Env_Bush_Tropical_02", rockPoint + Vector3.up * height, 2.2f, R(0, 360), assembly);
            }
            Place("SM_Env_Rock_Ground_01", point - inward * 3 + Vector3.up * (height - 1.3f), 1.2f, heading, assembly);
            // The model pivot is its upper lip, and its +Z-facing curtain bows toward the river.
            // Preserve that pivot instead of centering its horizontal feed section like an ordinary prop.
            var cascade = (GameObject)PrefabUtility.InstantiatePrefab(Source("SM_Waterfall_Mesh_01"));
            cascade.transform.SetParent(assembly, false);
            float scale = height / 6.35f;
            cascade.transform.localScale = new Vector3(scale * 1.6f, scale, scale);
            cascade.transform.SetPositionAndRotation(point - inward * 0.75f + Vector3.up * height, Quaternion.Euler(0, heading, 0));
            foreach (var renderer in cascade.GetComponentsInChildren<MeshRenderer>(true))
                renderer.sharedMaterials = Enumerable.Repeat(waterfallMaterial, renderer.sharedMaterials.Length).ToArray();
            var impact = (GameObject)PrefabUtility.InstantiatePrefab(Source("FX_Waterfall_Impact_01"));
            impact.transform.SetParent(assembly, false);
            impact.transform.position = point + inward * (0.6f * scale - 0.75f) + Vector3.up * 0.08f;
            impact.transform.localScale = Vector3.one * (height / 10f);
            PrefabUtility.SaveAsPrefabAssetAndConnect(assembly.gameObject, Prefabs + "/" + (side > 0 ? "Waterfall_Sunlit" : "Waterfall_JungleReturn") + ".prefab", InteractionMode.AutomatedAction);
        }

        private static void BuildLandmarks(Transform parent)
        {
            OnBank("SM_Env_Dock_01", 0.03f, -1, 2.0f, 2.3f, parent);
            OnBank("SM_Bld_Ruins_Archway_01", 0.205f, 1, 6, 7, parent);
            Transform island = Group("Island shrine | long right hand turn", parent);
            Vector3 islandCenter = TropicalRiverCourse.IslandCenter;
            var mound = MakeMesh("Island high ground", SaveMesh(Mound(islandCenter, new[] { 0f, 5f, 12f, 21f }, new[] { 9f, 8.5f, 6f, 1.2f }), "Island_Shrine_Mound"),
                new[] { groundMaterial }, island, true).GetComponent<MeshCollider>();
            Physics.SyncTransforms();
            Place("SM_Bld_Ruins_Archway_01", islandCenter + Vector3.up * 8, 8, 180, island);
            foreach (Vector2 p in new[] { new Vector2(-9, 0), new Vector2(8, 2), new Vector2(0, 10), new Vector2(-7, -8), new Vector2(10, -7) })
            {
                Vector3 point = islandCenter + new Vector3(p.x, 7, p.y);
                var tree = Place("SM_Env_Tree_Forest_01", point, R(13, 17), R(0, 360), island);
                if (mound.Raycast(new Ray(new Vector3(point.x, 100, point.z), Vector3.down), out RaycastHit hit, 200))
                    tree.transform.position = hit.point - Vector3.up * 0.25f;
            }
            // Stone gate at the foot of the rapids: the river narrows and starts to climb.
            float gate = TropicalRiverCourse.RapidsStart;
            foreach (int side in new[] { -1, 1 })
            {
                OnBank("SM_Env_Rock_Cliff_01", gate - 0.012f, side, 0.5f, 9, parent, 1.1f);
                OnBank("SM_Env_Rock_Cliff_03", gate + 0.004f, side, 2, 7, parent);
                OnBank("SM_Env_Rock_02", gate - 0.004f, side, 0.3f, 2.2f, parent);
                OnBank("SM_Prop_Tiki_Torch_01", gate - 0.02f, side, 3, 4, parent);
            }
            OnBank("SM_Env_Dock_02", 1.01f, 1, 2.5f, 2.3f, parent);
            OnBank("SM_Prop_PirateFlag_01", 1f, 1, 4, 5, parent);
            // A raised arch beside the finish is visible after the cave exit.
            OnBank("SM_Env_Rock_Arch_01", 0.965f, -1, 7, 9, parent);
        }

        private static Mesh Mound(Vector3 center, float[] radii, float[] heights)
        {
            var mesh = new MeshDraft(1);
            const int sectors = 40;
            Vector3 Point(int ring, int i)
            {
                float angle = i * Mathf.PI * 2 / sectors;
                return center + new Vector3(Mathf.Cos(angle) * radii[ring], heights[ring], Mathf.Sin(angle) * radii[ring]);
            }
            for (int ring = 0; ring < radii.Length - 1; ring++)
                for (int i = 0; i < sectors; i++)
                    if (ring == 0) mesh.Triangle(Point(0, i), Point(1, i + 1), Point(1, i), 0);
                    else mesh.Quad(Point(ring, i), Point(ring, i + 1), Point(ring + 1, i + 1), Point(ring + 1, i), 0);
            return mesh.Build();
        }

        /// <summary>Fallen trunks at head height. The hull passes underneath; the rowers must duck.</summary>
        private static void BuildLowLogs(Transform parent)
        {
            float length = TropicalRiverCourse.ApproximateLength;
            const float thickness = 1.7f;
            for (int i = 0; i < TropicalRiverCourse.LowLogParameters.Length; i++)
            {
                float t = TropicalRiverCourse.LowLogParameters[i];
                Vector3 center = TropicalRiverCourse.Center(t);
                Vector3 right = TropicalRiverCourse.Right(t);
                float span = TropicalRiverCourse.HalfWidth(t) * 2f + 6f;
                Transform assembly = Group($"Low log {i + 1} | duck under | {t * length:F0} m", parent);
                assembly.SetPositionAndRotation(center, Quaternion.LookRotation(TropicalRiverCourse.Tangent(t)));
                GameObject trunk = PlaceAcross(i % 2 == 0 ? "SM_Gen_Env_Log_01" : "SM_Gen_Env_Log_02",
                    center + Vector3.up * (TropicalRiverCourse.LogClearanceHeight + thickness * 0.5f), right, span, thickness, assembly);
                trunk.name = "Trunk | visual only";
                foreach (var collider in trunk.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                var trigger = assembly.gameObject.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                // The trigger fills the trunk's height above the clearance, so a thicker log never opens a gap over it.
                trigger.center = new Vector3(0f, TropicalRiverCourse.LogClearanceHeight + thickness * 0.5f, 0f);
                trigger.size = new Vector3(span, thickness, 1.8f);
                assembly.gameObject.AddComponent<LowLogObstacle>().Configure(t * length, TropicalRiverCourse.LogClearanceHeight);
                // Boulders under each end so the trunk reads as wedged across the banks.
                foreach (int side in new[] { -1, 1 })
                {
                    OnBank("SM_Env_Rock_0" + (1 + random.Next(6)), t, side, 0.3f, 2.3f, assembly, 1.3f);
                    OnBank("SM_Env_Bush_Tropical_02", t + side * 0.004f, side, 1.8f, 1.6f, assembly);
                }
            }
        }

        /// <summary>Boulders and foam in the climbing channel; the current pushes back here.</summary>
        private static void BuildRapids(Transform parent)
        {
            Transform assembly = Group("Uphill rapids | boulders, foam and gorge walls", parent);
            // Boulders hug the edges of the 17 m channel: a 2.6 m footprint at 6 m from the centre
            // leaves the 5.2 m hull more than 2 m of clearance on the centreline.
            // Five evenly spaced slots up the climb, each a lateral fraction of the half-width; an empty slot
            // stays clear. The fourth slot (right bank, three quarters up) is empty because its boulder sat on
            // the right lane of the hand-placed boost row there (S15P31A206-154). Only the middle slot keeps
            // its boulder; the others crowded both banks of the climb (S15P31A206-256).
            float?[] lateral = { null, null, -0.7f, null, null };
            for (int i = 0; i < lateral.Length; i++)
            {
                if (lateral[i] == null) continue;
                float t = Mathf.Lerp(TropicalRiverCourse.RapidsStart + 0.014f, TropicalRiverCourse.RapidsEnd - 0.012f, i / (lateral.Length - 1f));
                Vector3 point = TropicalRiverCourse.Center(t) + TropicalRiverCourse.Right(t) * (lateral[i].Value * TropicalRiverCourse.HalfWidth(t));
                var rock = Place("SM_Env_Rock_0" + (1 + random.Next(6)), point - Vector3.up * 0.7f, R(1.8f, 2.4f), R(0, 360), assembly, 1f, 2.6f);
                rock.name = "Rapids boulder " + (i + 1);
                var foam = (GameObject)PrefabUtility.InstantiatePrefab(Source("FX_Waterfall_Impact_01"));
                foam.transform.SetParent(assembly, false);
                // Water runs downhill, so foam piles up on the uphill face of each boulder.
                foam.transform.position = point + TropicalRiverCourse.Tangent(t) * 1.7f + Vector3.up * 0.1f;
                foam.transform.localScale = Vector3.one * 0.55f;
            }
            for (int i = 0; i < 5; i++)
            {
                float t = Mathf.Lerp(TropicalRiverCourse.RapidsStart + 0.006f, TropicalRiverCourse.RapidsEnd - 0.006f, i / 4f);
                // Gorge walls stay behind the water's edge so the 17 m channel and the respawn line stay clear.
                foreach (int side in new[] { -1, 1 })
                    OnBank("SM_Env_Rock_Cliff_0" + (1 + random.Next(3)), t + side * 0.004f, side, R(2.6f, 4.5f), R(5f, 7f), assembly);
            }
        }

        public const string PlungeCascadeName = "Plunge cascade | SM_Waterfall_Mesh_01";
        /// <summary>
        /// Cascade placement. The Synty model's pivot is its upper lip; a flat, bevelled feed slab and a
        /// foam band lie between the pivot and the top of the curtain face. Both showed as a pointed slab
        /// above the sky river at the lip, so the derived <c>PlungeCurtain</c> mesh keeps only the curtain
        /// face, whose top edge is placed just under the lip's water; the curtain matches the river's
        /// width and bows downstream.
        /// </summary>
        public const float PlungeCascadeSink = 0.2f, PlungeCascadeWidthPad = 0f, PlungeCascadeDepthScale = 0.6f;
        /// <summary>Model-space height (pivot = 0) below which the waterfall model is its curtain face.</summary>
        private const float CurtainFeedCut = -0.4f;

        /// <summary>Positions and scales the plunge cascade; shared by the course build and the tuning command.</summary>
        public static void PlaceCascade(GameObject cascade, float sink, float widthPad, float depthScale)
        {
            var filter = cascade.GetComponentInChildren<MeshFilter>();
            filter.sharedMesh = CurtainMesh(Source("SM_Waterfall_Mesh_01").GetComponentInChildren<MeshFilter>().sharedMesh);
            float t = TropicalRiverCourse.PlungeStart;
            Vector3 along = TropicalRiverCourse.Tangent(t);
            Vector3 lip = TropicalRiverCourse.Center(t + 0.0015f);
            // The curtain must still reach the pool after being sunk below the lip.
            float drop = TropicalRiverCourse.SurfaceHeight(t) - TropicalRiverCourse.CaveHeight + 0.6f - sink;
            float width = TropicalRiverCourse.HalfWidth(t) * 2f + widthPad;
            cascade.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            cascade.transform.localScale = Vector3.one;
            Bounds raw = BoundsOf(cascade);
            float heightScale = drop / Mathf.Max(0.1f, raw.size.y);
            cascade.transform.localScale = new Vector3(width / Mathf.Max(0.1f, raw.size.x), heightScale, depthScale);
            // The curtain's top edge sits 'sink' below the lip water; the model's own top may be under its pivot.
            Vector3 position = lip - Vector3.up * (sink + raw.max.y * heightScale);
            // The curtain bows toward +Z, so aim +Z downstream.
            cascade.transform.SetPositionAndRotation(position, Quaternion.LookRotation(along));
        }

        /// <summary>The waterfall model without its feed slab and foam band: only triangles that reach below the cut remain.</summary>
        private static Mesh CurtainMesh(Mesh source)
        {
            string path = Art + "/Meshes/PlungeCurtain.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            Vector3[] vertices = source.vertices;
            var mesh = new Mesh { name = "PlungeCurtain", indexFormat = source.indexFormat };
            mesh.SetVertices(vertices);
            mesh.SetNormals(source.normals);
            if (source.tangents.Length == vertices.Length) mesh.SetTangents(source.tangents);
            if (source.uv.Length == vertices.Length) mesh.SetUVs(0, source.uv);
            if (source.uv2.Length == vertices.Length) mesh.SetUVs(1, source.uv2);
            if (source.colors.Length == vertices.Length) mesh.SetColors(source.colors);
            mesh.subMeshCount = source.subMeshCount;
            for (int s = 0; s < source.subMeshCount; s++)
            {
                int[] indices = source.GetTriangles(s);
                var kept = new List<int>(indices.Length);
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    float lowest = Mathf.Min(vertices[indices[i]].y, vertices[indices[i + 1]].y, vertices[indices[i + 2]].y);
                    if (lowest > CurtainFeedCut) continue;
                    kept.Add(indices[i]); kept.Add(indices[i + 1]); kept.Add(indices[i + 2]);
                }
                mesh.SetTriangles(kept, s);
            }
            // Unreferenced feed vertices stay in the buffer, so the bounds come from the kept triangles only.
            Bounds bounds = default; bool any = false;
            for (int s = 0; s < mesh.subMeshCount; s++)
                foreach (int index in mesh.GetTriangles(s))
                {
                    if (!any) { bounds = new Bounds(vertices[index], Vector3.zero); any = true; } else bounds.Encapsulate(vertices[index]);
                }
            mesh.bounds = bounds;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>Finds the cascade in the open scene and re-places it with new tuning values.</summary>
        public static string TuneCascade(float sink, float widthPad, float depthScale)
        {
            GameObject cascade = null;
            foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (renderer.name == PlungeCascadeName || (renderer.name == "SM_Waterfall_Mesh_01" && renderer.transform.parent != null && renderer.transform.parent.name.StartsWith("Plunge waterfall", StringComparison.Ordinal)))
                    cascade = renderer.gameObject;
            if (cascade == null) throw new InvalidOperationException("No plunge cascade in the scene.");
            Undo.RecordObject(cascade.transform, "Tune plunge cascade");
            Undo.RecordObject(cascade, "Name plunge cascade");
            cascade.name = PlungeCascadeName;
            PlaceCascade(cascade, sink, widthPad, depthScale);
            PrefabUtility.RecordPrefabInstancePropertyModifications(cascade.transform);
            EditorSceneManager.MarkSceneDirty(cascade.scene);
            Bounds bounds = BoundsOf(cascade);
            return $"cascade sink={sink} pad={widthPad} depth={depthScale} pos={cascade.transform.position:F2} scale={cascade.transform.localScale:F2} bounds={bounds.min:F2}..{bounds.max:F2} lipSurface={TropicalRiverCourse.SurfaceHeight(TropicalRiverCourse.PlungeStart + 0.0015f):F2}";
        }

        /// <summary>The sky river drops 17 m over a lip into the pool before the cave.</summary>
        private static void BuildPlunge(Transform parent)
        {
            Transform assembly = Group("Plunge waterfall | sky river drops into the cave pool", parent);
            float t = TropicalRiverCourse.PlungeStart;
            var cascade = (GameObject)PrefabUtility.InstantiatePrefab(Source("SM_Waterfall_Mesh_01"));
            cascade.name = PlungeCascadeName;
            cascade.transform.SetParent(assembly, false);
            PlaceCascade(cascade, PlungeCascadeSink, PlungeCascadeWidthPad, PlungeCascadeDepthScale);
            foreach (var renderer in cascade.GetComponentsInChildren<MeshRenderer>(true))
                renderer.sharedMaterials = Enumerable.Repeat(waterfallMaterial, renderer.sharedMaterials.Length).ToArray();
            // The curtain spans the whole river: it must never be a wall for the falling canoe.
            foreach (var collider in cascade.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            var impact = (GameObject)PrefabUtility.InstantiatePrefab(Source("FX_Waterfall_Impact_01"));
            impact.transform.SetParent(assembly, false);
            impact.transform.position = TropicalRiverCourse.Center(TropicalRiverCourse.PlungeEnd + 0.006f) + Vector3.up * 0.1f;
            impact.transform.localScale = Vector3.one * 2.2f;
            foreach (int side in new[] { -1, 1 })
            {
                OnBank("SM_Env_Rock_Cliff_01", t - 0.005f, side, 0.6f, 15f, assembly, 1.2f);
                OnBank("SM_Env_Rock_Cliff_02", TropicalRiverCourse.PlungeEnd + 0.008f, side, 1.4f, 9f, assembly);
                OnBank("SM_Env_Rock_03", TropicalRiverCourse.PlungeEnd + 0.014f, side, 0.3f, 2.5f, assembly);
            }
        }

        /// <summary>A rock shell over the left bend, layered with low-key bioluminescent flora and butterflies.</summary>
        [MenuItem("noddsay/Sandbox/Rebuild Cave Sanctuary Only")]
        public static void RebuildCaveOnly()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode first.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open Stage01_River first.");
            Transform old = Object.FindAnyObjectByType<CaveAtmosphere>()?.transform;
            if (old == null) throw new InvalidOperationException("Cave root missing.");
            Transform parent = old.parent;
            Directory.CreateDirectory("Builds/CaveReview");
            EditorSceneManager.SaveScene(scene, "Builds/CaveReview/before-sanctuary.unity", true);
            random = new System.Random(100206); Sources.Clear(); BankColliders.Clear();
            groundMaterial = Load<Material>(Art + "/Materials/JungleBank_Synty.mat");
            foreach (MeshCollider bank in Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
            {
                if (bank.name == "Left bank") BankColliders[-1] = bank;
                if (bank.name == "Right bank") BankColliders[1] = bank;
            }
            Undo.DestroyObjectImmediate(old.gameObject);
            BuildCave(parent);
            foreach (Transform t in parent.GetComponentsInChildren<Transform>(true))
                if (PrefabUtility.IsPartOfPrefabInstance(t)) PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            foreach (string folder in new[] { Art, Settings })
                foreach (string guid in AssetDatabase.FindAssets("", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(path));
                }
            Debug.Log("CAVE_SANCTUARY_READY");
        }

        private static void BuildCave(Transform parent)
        {
            Transform assembly = Group("Dark cave | layered bioluminescence, crystals and butterflies", parent);
            assembly.gameObject.AddComponent<CaveAtmosphere>();
            float start = TropicalRiverCourse.CaveStart, end = TropicalRiverCourse.CaveEnd;
            const int chunks = 3;
            for (int c = 0; c < chunks; c++)
            {
                float a = Mathf.Lerp(start, end, c / (float)chunks), b = Mathf.Lerp(start, end, (c + 1) / (float)chunks);
                MakeMesh("Cave rock shell " + (c + 1), SaveMesh(CaveShell(a, b, c == 0, c == chunks - 1), "CaveShell_" + c), new[] { JungleCaveSanctuary.RockMaterial() }, assembly, true);
            }
            // Keep the exterior hill behind the shell. Its old 15.5 m footprint buried
            // the inner bank's planting under a 5–7 m wedge of rock.
            MakeMesh("Cave hill | inside of the bend", SaveMesh(Mound(TropicalRiverCourse.CaveBendCenter, new[] { 0f, 4f, 7f, 10.5f }, new[] { 15f, 13f, 8f, .5f }), "Cave_Hill_Mound"),
                new[] { groundMaterial }, assembly, true);
            Physics.SyncTransforms();
            DressCaveMouth(assembly, start, -1);
            DressCaveMouth(assembly, end, 1);
            ScatterOnDome(assembly, start, end);
            // The package's general palette is shared with the daylight jungle; use cave-owned
            // stone colours on the mouth framing and vines, too.
            foreach (Transform t in assembly.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("SM_Env_Vines_", StringComparison.Ordinal))
                    SetSharedMaterial(t.gameObject, JungleCaveSanctuary.RockMaterial());
            // Mouth and exit framing.
            foreach (int side in new[] { -1, 1 })
            {
                OnBank("SM_Env_Rock_Cliff_01", start - 0.008f, side, 0.8f, 12f, assembly, 1.2f);
                OnBank("SM_Env_Rock_Cliff_02", end + 0.008f, side, 0.8f, 11f, assembly, 1.2f);
                OnBank("SM_Env_Creeper_Vine_01", start - 0.004f, side, 1.5f, 4f, assembly);
            }
            float length = TropicalRiverCourse.ApproximateLength;
            float caveMetres = (end - start) * length;
            int stalactites = Mathf.RoundToInt(caveMetres / 2.8f);
            for (int i = 0; i < stalactites; i++)
            {
                float t = Mathf.Lerp(start + 0.01f, end - 0.01f, (i + 0.5f) / stalactites);
                float lateral = R(-0.8f, 0.8f) * TropicalRiverCourse.HalfWidth(t);
                float angle = Mathf.Acos(lateral / (TropicalRiverCourse.HalfWidth(t) + CaveWallOffset));
                Vector3 ceiling = CaveSurfacePoint(t, angle, false) + Vector3.up * .3f;
                GameObject stalactite = PlaceHanging("SM_Gen_Env_Stalactite_0" + (1 + random.Next(4)), ceiling, R(1.6f, 3.6f), R(0, 360), assembly);
                SetSharedMaterial(stalactite, JungleCaveSanctuary.RockMaterial());
                DisableColliders(stalactite);
            }
            JungleCaveSanctuary.Build(assembly);
        }


        private static void SetSharedMaterial(GameObject go, Material material)
        {
            foreach (MeshRenderer renderer in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
                if (PrefabUtility.IsPartOfPrefabInstance(renderer)) PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }

        private static void DisableColliders(GameObject go)
        {
            foreach (Collider collider in go.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
                if (PrefabUtility.IsPartOfPrefabInstance(collider)) PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
            }
        }

        private static Light AddLight(string name, Vector3 position, Color color, float intensity, float range, Transform parent)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.position = position;
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }

        private static void BuildSignsAndMarkers(Transform parent)
        {
            foreach (var marker in TropicalRiverCourse.GameplayMarkers)
            {
                Transform m = Group($"MARKER | {marker.name} | t={marker.t:F3} | place the asset here", parent);
                m.SetPositionAndRotation(TropicalRiverCourse.Center(marker.t) + Vector3.up * 0.05f, Quaternion.LookRotation(TropicalRiverCourse.Tangent(marker.t)));
            }
            PlaceSign(TropicalRiverCourse.LowLogParameters[0] - 0.03f, -1, "Low logs ahead - duck", parent);
            PlaceSign(TropicalRiverCourse.RapidsStart - 0.022f, 1, "Uphill rapids ahead", parent);
            PlaceSign(TropicalRiverCourse.RapidsEnd - 0.014f, -1, "Waterfall plunge ahead", parent);
        }

        /// <summary>No Synty pack here ships a signpost, so one is assembled from a stone plinth and a plank facing the canoe.</summary>
        private static void PlaceSign(float t, int side, string label, Transform parent)
        {
            Transform sign = Group("Sign | " + label, parent);
            GameObject plinth = OnBank("SM_Gen_Prop_Plinth_01", t, side, 1.6f, 1.6f, sign);
            Bounds top = BoundsOf(plinth);
            Vector3 facing = -TropicalRiverCourse.Tangent(t);
            GameObject plank = Place("SM_Prop_Plank_01", new Vector3(top.center.x, top.max.y - 0.05f, top.center.z), 0.9f, 0f, sign, 1f, 2.4f);
            // The plank lies flat by default; stand it on its edge and turn its face towards the oncoming canoe.
            plank.transform.rotation = Quaternion.LookRotation(facing) * Quaternion.Euler(90f, 0f, 0f);
            Bounds standing = BoundsOf(plank);
            plank.transform.position += new Vector3(top.center.x - standing.center.x, top.max.y - standing.min.y, top.center.z - standing.center.z);
            foreach (var collider in sign.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        }

        public const string CheckpointGatesName = "Checkpoint gates | respawn points";
        private const string BandMaterialPath = Art + "/Materials/CheckpointBand.mat";

        /// <summary>Replaces only the checkpoint gates in the open scene: seconds instead of a full course rebuild.</summary>
        [MenuItem("noddsay/Sandbox/Rebuild Checkpoint Gates")]
        public static void RebuildCheckpointGates()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before rebuilding the gates.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open Stage01_River first.");
            Sources.Clear();
            Transform markers = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name.StartsWith("JUNGLE RIVER", StringComparison.Ordinal))
                    foreach (Transform child in root.transform)
                        if (child.name.StartsWith("09 ", StringComparison.Ordinal)) markers = child;
            if (markers == null) throw new InvalidOperationException("No '09 Signs and future gameplay markers' group: rebuild the course first.");
            Transform old = markers.Find(CheckpointGatesName);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            BuildCheckpointGates(markers);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("CHECKPOINT_GATES_READY " + TropicalRiverCourse.Checkpoints.Length);
        }

        /// <summary>
        /// One gate per respawn checkpoint: a ruins column with a torch on each bank, planted a little
        /// under the water so the sky river's bankless edges still carry them, and a translucent band
        /// across the water that <see cref="CheckpointGate"/> colours by state.
        /// </summary>
        private static void BuildCheckpointGates(Transform parent)
        {
            Transform group = Group(CheckpointGatesName, parent);
            Material bandMaterial = EnsureBandMaterial();
            var checkpoints = TropicalRiverCourse.Checkpoints;
            for (int i = 0; i < checkpoints.Length; i++)
            {
                TropicalRiverCourse.Checkpoint checkpoint = checkpoints[i];
                float t = checkpoint.Parameter;
                Transform gate = Group($"Gate {i + 1} | {checkpoint.Distance:F0} m | respawn {checkpoint.RespawnDistance:F0} m", group);
                Vector3 centre = TropicalRiverCourse.Center(t);
                Vector3 right = TropicalRiverCourse.Right(t), along = TropicalRiverCourse.Tangent(t);
                float half = TropicalRiverCourse.HalfWidth(t);
                float yaw = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 foot = centre + right * (side * (half + 0.9f)) + Vector3.down * 1.5f;
                    GameObject column = Place("SM_Bld_Ruins_Column_01", foot, 5.5f, yaw, gate, 1f, 2.2f);
                    column.name = (side < 0 ? "Left" : "Right") + " column";
                    Bounds top = BoundsOf(column);
                    GameObject torch = Place("SM_Prop_Tiki_Torch_01", new Vector3(top.center.x, top.max.y - 0.1f, top.center.z), 1.6f, yaw, gate);
                    torch.name = (side < 0 ? "Left" : "Right") + " torch";
                }
                // A vertical band 0.4-2.2 m above the water, slightly wider than the river so it meets the columns.
                var draft = new MeshDraft(1);
                Vector3 a = centre + right * -(half + 0.4f) + Vector3.up * 0.4f;
                Vector3 b = centre + right * (half + 0.4f) + Vector3.up * 0.4f;
                draft.Quad(a, a + Vector3.up * 1.8f, b + Vector3.up * 1.8f, b, 0);
                GameObject band = MakeMesh("Band", SaveMesh(draft.Build(), "CheckpointBand_" + (i + 1)), new[] { bandMaterial }, gate);
                var renderer = band.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                foreach (var collider in gate.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                gate.gameObject.AddComponent<CheckpointGate>().Configure(i, renderer);
                // Respawn marker for the scene view; the boat computes the point from the course.
                Transform respawn = Group("Respawn point", gate);
                float r = TropicalRiverCourse.ParameterAtDistance(checkpoint.RespawnDistance);
                respawn.SetPositionAndRotation(TropicalRiverCourse.Center(r) + Vector3.up * 0.03f, Quaternion.LookRotation(TropicalRiverCourse.Tangent(r)));
            }
        }

        /// <summary>Translucent, double-sided URP Lit material for the gate bands; CheckpointGate tints it per gate.</summary>
        private static Material EnsureBandMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(BandMaterialPath);
            if (existing != null) return existing;
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) throw new InvalidOperationException("URP Lit shader not found.");
            var material = new Material(lit) { name = "CheckpointBand" };
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.7f);
            material.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.3f));
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetOverrideTag("RenderType", "Transparent");
            Directory.CreateDirectory(Path.GetDirectoryName(BandMaterialPath));
            AssetDatabase.CreateAsset(material, BandMaterialPath);
            return material;
        }

        private static void ConfigureRecovery(Transform route)
        {
            foreach (var section in TropicalRiverCourse.Sections)
                Group($"{section.start * TropicalRiverCourse.ReferenceDurationSeconds:F0}s {section.name}", route).position = TropicalRiverCourse.Center(section.start);
            Transform anchor = Group("Respawn anchor | calm water before the stone gate", route);
            float recoveryT = TropicalRiverCourse.RecoveryParameter;
            anchor.SetPositionAndRotation(TropicalRiverCourse.Center(recoveryT) + Vector3.up * 1.5f,
                Quaternion.LookRotation(TropicalRiverCourse.Tangent(recoveryT)));
            // The box follows the reach and stops short of the lip, so the plunge itself never triggers it.
            float mid = (TropicalRiverCourse.OpenReachStart + TropicalRiverCourse.OpenReachEnd) * 0.5f;
            float reachLength = Vector3.Distance(Flat(TropicalRiverCourse.Center(TropicalRiverCourse.OpenReachStart)), Flat(TropicalRiverCourse.Center(TropicalRiverCourse.OpenReachEnd)));
            Transform volume = Group("Fall recovery | dynamic Rigidbody", route);
            volume.SetPositionAndRotation(TropicalRiverCourse.Center(mid) + Vector3.down * 20f, Quaternion.LookRotation(TropicalRiverCourse.Tangent(mid)));
            var box = volume.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(TropicalRiverCourse.HalfWidth(mid) * 2f + 48f, 24f, Mathf.Max(10f, reachLength - 22f));
            volume.gameObject.AddComponent<SandboxFallRespawn>().RespawnPoint = anchor;
        }

        private static void ConfigureLighting()
        {
            // The vendor "Skybox" material belongs on its inward-facing skydome,
            // not in RenderSettings.skybox (it is a Shader Graph mesh material).
            RenderSettings.skybox = null;
            var dome = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>("Assets/Synty/PNB_Core/Prefabs/SM_Env_Skydome_01.prefab"));
            dome.name = "Synty tropical day skydome";
            dome.transform.position = new Vector3(40, -8, 90);
            dome.transform.localScale = Vector3.one * 28;
            foreach (var renderer in dome.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterial = Load<Material>(Vendor + "/Materials/Skybox_Tropical_Day.mat");
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            var clouds = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>("Assets/Synty/PNB_Core/Prefabs/SM_Env_Cloud_Ring_01.prefab"));
            clouds.name = "Synty distant cloud ring";
            clouds.transform.position = new Vector3(40, 0, 90);
            clouds.transform.localScale = Vector3.one * 2.2f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.5142f, 0.9568f, 1);
            RenderSettings.ambientEquatorColor = new Color(0.8302f, 0.7586f, 0.6853f);
            RenderSettings.ambientGroundColor = new Color(0.3962f, 0.3395f, 0.2598f);
            RenderSettings.ambientIntensity = 1.19f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.603f, 0.9193f, 1);
            RenderSettings.fogDensity = 0.001f;
            var sun = new GameObject("Warm tropical sunlight").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, 0.9437f, 0.87f);
            sun.intensity = 2;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.3f;
            sun.transform.rotation = new Quaternion(0.42583272f, -0.11546762f, -0.5593185f, 0.701781f);
            RenderSettings.sun = sun;
            var weather = new GameObject("Synty breeze and water direction").AddComponent<WeatherControl>();
            weather.windIntensity = 0.16f;
            weather.weatherIntensity = 0;
            weather.transform.rotation = Quaternion.LookRotation(new Vector3(0.1f, 0, 1));
            Shader.SetGlobalVector("_WindDirection", weather.transform.forward);
            Shader.SetGlobalFloat("_GaleStrength", 0);
            Shader.SetGlobalFloat("_WindIntensity", weather.windIntensity);
            var volume = new GameObject("Jungle daylight grade").AddComponent<Volume>();
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            VolumeProfile sample = Load<VolumeProfile>(Vendor + "/Scenes/Demo_Day/Global Volume Profile.asset");
            foreach (var component in sample.components) profile.components.Add(Object.Instantiate(component));
            if (profile.TryGet(out Bloom bloom)) bloom.dirtIntensity.Override(0.5f);
            string path = Settings + "/JungleDaylight.asset";
            VolumeProfile existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (existing != null)
            {
                foreach (var component in existing.components.ToArray()) Object.DestroyImmediate(component, true);
                existing.components.Clear();
                foreach (var component in profile.components) { AssetDatabase.AddObjectToAsset(component, existing); existing.components.Add(component); }
                profile.components.Clear(); Object.DestroyImmediate(profile); profile = existing;
            }
            else
            {
                AssetDatabase.CreateAsset(profile, path);
                foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
            }
            EditorUtility.SetDirty(profile);
            volume.sharedProfile = profile;
        }

        [MenuItem("noddsay/Sandbox/Capture Tropical River Views")]
        public static void CaptureViews()
        {
            if (SceneManager.GetActiveScene().path != ScenePath)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath);
            }
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            var preview = Object.FindAnyObjectByType<TropicalRiverPreview>();
            Camera camera = preview.GetComponent<Camera>();
            Vector3 originalPosition = camera.transform.position;
            Quaternion originalRotation = camera.transform.rotation;
            bool originalOrthographic = camera.orthographic;
            float originalOrthographicSize = camera.orthographicSize;
            string directory = Path.GetFullPath("Builds/Route90Preview");
            Directory.CreateDirectory(directory);
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                // WeatherControl normally updates these in Play or OnDrawGizmos.
                // Captures must also work immediately after a fresh scene load.
                var weather = Object.FindAnyObjectByType<WeatherControl>();
                if (weather != null)
                {
                    Shader.SetGlobalVector("_WindDirection", weather.transform.forward);
                    Shader.SetGlobalFloat("_GaleStrength", weather.weatherIntensity);
                    Shader.SetGlobalFloat("_WindIntensity", weather.windIntensity);
                }
                float[] samples = { 0, 0.08f, 0.2f, 0.39f, 0.55f, 0.63f, 0.69f, 0.78f, 0.9f, 1 };
                for (int i = 0; i < samples.Length; i++)
                {
                    preview.SampleCamera(samples[i]);
                    Capture(camera, Path.Combine(directory, "synty-river-" + i + ".png"));
                }
                float density = RenderSettings.fogDensity;
                try
                {
                    camera.transform.SetPositionAndRotation(new Vector3(50, 250, 80), Quaternion.Euler(90, 0, 0));
                    camera.orthographic = true; camera.orthographicSize = 150;
                    RenderSettings.fogDensity = 0.00001f;
                    Capture(camera, Path.Combine(directory, "synty-river-overview.png"));
                }
                finally
                {
                    RenderSettings.fogDensity = density;
                    camera.orthographic = false;
                }
            }
            finally
            {
                camera.transform.SetPositionAndRotation(originalPosition, originalRotation);
                camera.orthographic = originalOrthographic;
                camera.orthographicSize = originalOrthographicSize;
                ShaderUtil.allowAsyncCompilation = asyncCompilation;
            }
            Validate();
        }

        internal static void Capture(Camera camera, string path)
        {
            var target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            Texture2D image = null;
            try
            {
                target.Create(); camera.targetTexture = target;
                camera.Render(); RenderTexture.active = target;
                image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous; camera.targetTexture = previousTarget;
                if (image != null) Object.DestroyImmediate(image);
                target.Release(); Object.DestroyImmediate(target);
            }
        }

        public static void GenerateAndCapture() { Generate(); CaptureViews(); }

        public static void Validate()
        {
            var scene = SceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects();
            var renderers = roots.SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).ToArray();
            foreach (var renderer in renderers)
                foreach (var material in renderer.sharedMaterials)
                    if (material == null || material.shader == null || !material.shader.isSupported || ShaderUtil.ShaderHasError(material.shader))
                        throw new InvalidOperationException("Invalid material/shader on " + renderer.name);
            int missing = roots.Sum(g => g.GetComponentsInChildren<Transform>(true).Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)));
            if (missing != 0) throw new InvalidOperationException("Scene has missing scripts: " + missing);
            var preview = Object.FindAnyObjectByType<TropicalRiverPreview>();
            var fall = Object.FindAnyObjectByType<SandboxFallRespawn>();
            if (preview == null || preview.DurationSeconds != 90 || fall == null || fall.RespawnPoint == null)
                throw new InvalidOperationException("Course preview/recovery contract failed.");
            int logs = Object.FindObjectsByType<LowLogObstacle>(FindObjectsSortMode.None).Length;
            if (logs != TropicalRiverCourse.LowLogParameters.Length)
                throw new InvalidOperationException("Expected " + TropicalRiverCourse.LowLogParameters.Length + " low logs, found " + logs);
            if (Object.FindAnyObjectByType<CaveAtmosphere>() == null) throw new InvalidOperationException("The cave atmosphere is missing.");
            var meshes = roots.SelectMany(g => g.GetComponentsInChildren<MeshFilter>(true)).ToArray();
            foreach (var mesh in meshes) if (mesh.sharedMesh == null) throw new InvalidOperationException("Missing mesh: " + mesh.name);
            TropicalRiverCourse.TurnTotals(out float left, out float right);
            string report = $"Scene: {ScenePath}\nArt: purchased Synty Tropical Jungle v1.10.6 + PolygonGeneric logs, mushrooms, stalactites, signs\nCenterline: {preview.ApproximateLength:F2} m\nTarget duration: 90 s\nWidth: 12-26 m\nTurns: left {left:F1} deg, right {right:F1} deg\nSky river: t={TropicalRiverCourse.OpenReachStart}-{TropicalRiverCourse.OpenReachEnd} at +{TropicalRiverCourse.SkyRiverHeight} m, 30 m side drop, rotated dynamic Rigidbody respawn\nPlunge: {TropicalRiverCourse.SurfaceHeight(TropicalRiverCourse.PlungeStart) - TropicalRiverCourse.CaveHeight:F1} m into the cave pool; cave t={TropicalRiverCourse.CaveStart:F3}-{TropicalRiverCourse.CaveEnd:F3}\nLow logs: {logs}\nRenderers including all LODs: {renderers.Length}\nMesh filters including all LODs: {meshes.Length}\nMissing scripts/materials/meshes: 0\nShader errors: 0\n";
            Directory.CreateDirectory("Builds/Route90Preview");
            File.WriteAllText("Builds/Route90Preview/synty-validation.txt", report);
            Debug.Log("SYNTY_RIVER_VALIDATED " + report);
        }

        private sealed class MeshDraft
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int>[] indices;
            public MeshDraft(int submeshes) { indices = new List<int>[submeshes]; for (int i = 0; i < submeshes; i++) indices[i] = new List<int>(); }
            public void Triangle(Vector3 a, Vector3 b, Vector3 c, int material)
            {
                int i = vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c);
                uv.Add(new Vector2(a.x, a.z) * 0.1f); uv.Add(new Vector2(b.x, b.z) * 0.1f); uv.Add(new Vector2(c.x, c.z) * 0.1f);
                indices[material].AddRange(new[] { i, i + 1, i + 2 });
            }
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int material) { Triangle(a, b, c, material); Triangle(a, c, d, material); }
            public Mesh Build()
            {
                var mesh = new Mesh { indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetColors(Enumerable.Repeat(Color.white, vertices.Count).ToList());
                mesh.subMeshCount = indices.Length;
                for (int i = 0; i < indices.Length; i++) mesh.SetTriangles(indices[i], i);
                mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
            }
        }
    }
}
