using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.EnvironmentSandbox;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Night-demo flora, fitted to the banks of the playable cave; vendor assets stay intact.</summary>
    public static class JungleCaveSanctuary
    {
        private const string Vendor = "Assets/Synty/PolygonNatureBiomes/PNB_Tropical_Jungle";
        private const string Art = "Assets/_Project/Art/Maps/JungleRiver";
        private const string DirectoryPath = Art + "/Materials/Cave";
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
        private static System.Random random;
        private static MeshCollider[] banks;
        private static float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

        public static Material RockMaterial()
        {
            Directory.CreateDirectory(DirectoryPath);
            return Lit("Basalt", new Color(.045f, .085f, .14f), new Color(.008f, .016f, .035f), .35f);
        }

        public static void Build(Transform cave)
        {
            random = new System.Random(301026);
            Materials.Clear();
            Directory.CreateDirectory(DirectoryPath);
            banks = Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None)
                .Where(x => x.name == "Left bank" || x.name == "Right bank").ToArray();
            Transform root = new GameObject("Cave bioluminescent sanctuary | Synty night flora").transform;
            root.SetParent(cave, false);
            Material rock = RockMaterial();
            // Continuous planted margins, with height and depth layers instead of evenly spaced props.
            for (int side = -1; side <= 1; side += 2)
            {
                CoverBank(root, side, rock);
                for (int i = 0; i < 28; i++)
                {
                    float metres = Mathf.Lerp(355f, 423f, (i + .5f) / 28f) + R(-.65f, .65f);
                    float t = TropicalRiverCourse.ParameterAtDistance(metres);
                    Transform patch = Group("Bank garden " + side + " / " + i, root);
                    Vector3 back = Point(t, side, 2.2f);
                    if (i % 2 == 0)
                        Place("SM_Env_Rock_0" + (1 + i % 6), back - Vector3.up * .3f, R(1.8f, 3.2f), 3.8f, rock, patch);
                    for (int j = 0; j < 9; j++)
                    {
                        float d = metres + R(-1.4f, 1.4f);
                        float pt = TropicalRiverCourse.ParameterAtDistance(d);
                        float offset = j < 3 ? R(-.35f, .5f) : j < 6 ? R(.4f, 1.5f) : R(1.6f, 2.5f);
                        string prefab, mat;
                        float height;
                        if (j < 2) { prefab = "SM_Env_Grass_Med_Clump_0" + (1 + i % 3); mat = "Grass_Med_Mat_01_Biolumin"; height = R(.45f, .85f); }
                        else if (j == 2) { prefab = "SM_Env_Ground_Cover_01"; mat = "Ground_Cover_Mat_01_Biolumin"; height = .35f; }
                        else if (j < 5) { prefab = "SM_Env_Fern_0" + (1 + (i + j) % 4); mat = "Biolumin_01"; height = R(1.25f, 2.15f); }
                        else if (j < 7) { prefab = "SM_Env_Flowers_0" + (1 + (i + j) % 4); mat = "BASEMat_01_Biolumin"; height = R(.9f, 1.65f); }
                        else if (j == 7) { prefab = "SM_Env_Bush_Palm_01"; mat = "Biolumin_04"; height = R(2.9f, 4f); offset = R(.6f, 1.3f); }
                        else { prefab = "SM_Env_Bush_Tropical_0" + (1 + i % 4); mat = "Biolumin_Bush_01"; height = R(1.8f, 2.7f); offset = R(1.3f, 1.9f); }
                        Place(prefab, Point(pt, side, offset), height, j < 3 ? 2.2f : j < 7 ? 4.2f : 5.5f, Foliage(mat), patch);
                    }
                    if (i % 3 == 0)
                    {
                        // Ferns rooted in visible crevices climb the backdrop, breaking the empty
                        // strip between the lower planting and the cave ceiling.
                        Place("SM_Env_Fern_0" + (1 + i % 4), Point(t, side, 1f) + Vector3.up * 1.65f, 2f, 3.5f, Foliage("Biolumin_01"), patch);
                    }
                    if (i % 4 == 1)
                    {
                        var light = new GameObject("Garden bounce " + side + " / " + i).AddComponent<Light>();
                        light.transform.SetParent(root, false);
                        light.transform.position = Point(t, side, .6f) + Vector3.up * 2.5f;
                        light.type = LightType.Point;
                        light.color = i % 8 == 1 ? new Color(.08f, .72f, 1f) : new Color(.52f, .12f, .95f);
                        light.intensity = 11f; light.range = 12f; light.shadows = LightShadows.None;
                    }
                }
            }
            // Large fronds break up the wall silhouette and frame the bend, like the vendor night demo.
            foreach (float metres in new[] { 363f, 382f, 401f, 418f })
            {
                float t = TropicalRiverCourse.ParameterAtDistance(metres);
                int side = metres < 390 ? -1 : 1;
                Place("SM_Env_Bush_Palm_04", Point(t, side, 1f), 3.8f, 4.5f, Foliage("Biolumin_Fan_01"), root);
            }
            for (int i = 0; i < 22; i++)
            {
                float t = TropicalRiverCourse.ParameterAtDistance(Mathf.Lerp(356, 422, (i + .5f) / 22));
                int side = i % 2 == 0 ? -1 : 1;
                float lateral = side * R(5.5f, 8.7f);
                float angle = Mathf.Acos(lateral / (TropicalRiverCourse.HalfWidth(t) + 3.5f));
                float bump = 1 + .24f * (Mathf.PerlinNoise(t * 60, angle * 1.7f) - .5f);
                Vector3 top = TropicalRiverCourse.Center(t) + TropicalRiverCourse.Right(t) * (lateral * bump)
                    + Vector3.up * (Mathf.Sin(angle) * 11 * bump - .8f);
                GameObject vine = Place("SM_Env_Vines_0" + (1 + i % 5), top, R(2.2f, 4.5f), 3f, null, root);
                var bounds = Bounds(vine);
                vine.transform.position += Vector3.up * (top.y - bounds.max.y + .12f);
                foreach (Renderer renderer in vine.GetComponentsInChildren<Renderer>())
                {
                    Material[] mats = renderer.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++) mats[m] = VineMaterial(mats[m]);
                    renderer.sharedMaterials = mats;
                }
            }
            for (int i = 0; i < 14; i++)
            {
                float t = TropicalRiverCourse.ParameterAtDistance(Mathf.Lerp(359, 420, (i + .5f) / 14));
                Vector3 anchor = TropicalRiverCourse.Center(t) + TropicalRiverCourse.Right(t) * (i % 2 == 0 ? -5.7f : 5.8f)
                    + Vector3.up * R(1.65f, 3.35f);
                CaveButterflyAsset.Create(root, anchor, Quaternion.LookRotation(TropicalRiverCourse.Tangent(t)), R(.38f, .65f), i + 31);
            }
            for (int i = 0; i < 6; i++)
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(Vendor + "/FX/FX_Prefabs/FX_Fireflies_01.prefab");
                var fx = (GameObject)PrefabUtility.InstantiatePrefab(source, root);
                PrefabUtility.UnpackPrefabInstance(fx, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                fx.name = "Cave drifting spores " + i;
                fx.transform.position = TropicalRiverCourse.CenterAtDistance(358 + i * 12) + Vector3.up * 2.3f;
                foreach (ParticleSystem ps in fx.GetComponentsInChildren<ParticleSystem>())
                {
                    var main = ps.main; main.startColor = new Color(.12f, .85f, .9f, .65f);
                    main.startSizeMultiplier *= .65f;
                }
            }
            BuildSubmergedGarden(root);
            ConfigureVolume(cave);
            ConfigureWater();
            // Refractive surfaces must not be captured into the cubemap they sample.
            var caveWater = GameObject.Find("Cave river | darker water");
            if (caveWater != null) caveWater.layer = 4; // Built-in Water layer; this surface has no collider.
            var probe = Group("Cave water reflection | local rock and flora", root).gameObject.AddComponent<ReflectionProbe>();
            probe.transform.position = new Vector3(96f, -7.5f, 14f);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.size = new Vector3(70, 14, 58);
            probe.boxProjection = true;
            probe.intensity = .65f;
            probe.importance = 10;
            probe.resolution = 128;
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = new Color(.007f, .015f, .035f);
            probe.cullingMask = ~(1 << 4);
            probe.farClipPlane = 55;
            cave.GetComponent<CaveAtmosphere>().SetReflection(probe);
        }

        private static Transform Group(string name, Transform parent)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); return t;
        }
        private static void BuildSubmergedGarden(Transform parent)
        {
            // Independent seed: adding the riverbed garden does not move the existing shore
            // plants, vines or butterflies. All ornaments remain below the canoe's hull.
            random = new System.Random(301031);
            Transform root = Group("Submerged garden | luminous coral and seaweed", parent);
            Material aqua = Coral("Submerged_Coral_Aqua", new Color(.08f, 1.45f, 1.8f));
            Material blue = Coral("Submerged_Coral_Blue", new Color(.22f, .65f, 2f));
            Material lilac = Coral("Submerged_Coral_Lilac", new Color(.9f, .25f, 1.5f));
            Material seaweed = Copy(AssetDatabase.LoadAssetAtPath<Material>(Vendor + "/Materials/Plants/Seaweed_Mat_01.mat"), "Submerged_Seaweed_Jade");
            Wind(seaweed);
            seaweed.SetFloat("_Enable_Emission", 1);
            seaweed.SetFloat("_Emissive_Amount", 2f);
            seaweed.SetColor("_Emissive_Color", new Color(.04f, .9f, .62f));
            seaweed.SetFloat("_Enable_Pulse", 0);
            EditorUtility.SetDirty(seaweed);
            Material stone = RockMaterial();
            MeshCollider bed = Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None)
                .FirstOrDefault(c => c.name == "Riverbed | sky river has no side barrier");

            Vector3 Bed(float metres, float lateral)
            {
                float t = TropicalRiverCourse.ParameterAtDistance(metres);
                Vector3 p = TropicalRiverCourse.Center(t) + TropicalRiverCourse.Right(t) * lateral;
                if (bed != null && bed.Raycast(new Ray(p + Vector3.up, Vector3.down), out RaycastHit hit, 10))
                    return hit.point + Vector3.up * .025f;
                return p - Vector3.up * 3.475f;
            }
            // Tall leaf tips and coral fans lie 0.65–1.5 m below the surface. Lower plate
            // corals connect these pockets to the deeper, open centre of the channel.
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 18; i++)
                {
                    float metres = Mathf.Lerp(356, 422, (i + .5f) / 18f) + R(-.8f, .8f);
                    float lateral = side * R(5.6f, 7.2f);
                    Transform patch = Group("Submerged reef " + side + " / " + i, root);
                    Vector3 anchor = Bed(metres, lateral);
                    Place("SM_Env_Rock_0" + (1 + i % 6), anchor - Vector3.up * .1f,
                        R(.8f, 1.15f), 3.2f, stone, patch);
                    for (int j = 0; j < 4; j++)
                    {
                        Vector3 p = Bed(metres + R(-1.1f, 1.1f), lateral + R(-.85f, .85f));
                        bool plate = j == 3;
                        string prefab = "SM_Prop_Coral_" + (plate ? 8 + i % 4 : 1 + (i + j) % 5).ToString("00");
                        Material mat = plate && i % 3 == 0 ? lilac : j == 1 ? blue : aqua;
                        GameObject coral = Place(prefab, p + Vector3.up * R(.65f, .95f),
                            plate ? .4f : R(1.25f, 1.9f), plate ? 2.4f : 2.2f, mat, patch);
                        KeepSubmerged(coral);
                    }
                    for (int j = 0; j < 2; j++)
                    {
                        Vector3 p = Bed(metres + R(-1.4f, 1.4f), lateral + R(-.9f, .9f));
                        GameObject plant = Place("SM_Env_Seaweed_0" + (1 + (i + j) % 3), p,
                            R(2.25f, 2.8f), 2.2f, seaweed, patch);
                        KeepSubmerged(plant);
                    }
                    if (i % 3 == 1)
                    {
                        Vector3 p = Bed(metres + 1.5f, side * R(2.5f, 3.7f));
                        Place("SM_Prop_Coral_" + (8 + i % 4).ToString("00"), p,
                            .45f, 2.5f, blue, patch);
                    }
                    if (i % 6 == 2)
                    {
                        var light = new GameObject("Submerged coral glow " + side + " / " + i).AddComponent<Light>();
                        light.transform.SetParent(root, false);
                        light.transform.position = anchor + Vector3.up * 2.1f;
                        light.type = LightType.Point;
                        light.color = new Color(.08f, .72f, 1f);
                        light.intensity = 7f;
                        light.range = 10f;
                        light.shadows = LightShadows.None;
                    }
                }
            }
        }
        private static Material Coral(string name, Color emission)
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>(Vendor + "/Materials/Bioluminescent/PolygonNatureBiomesTropical_Mat_02.mat");
            Material mat = Copy(source, name);
            mat.SetFloat("_Enable_Emission_Texture", 1);
            mat.SetColor("_Emission_Color_Tint", emission);
            EditorUtility.SetDirty(mat);
            return mat;
        }
        private static void KeepSubmerged(GameObject go)
        {
            float water = TropicalRiverCourse.Project(go.transform.position).SurfaceHeight;
            float top = Bounds(go).max.y;
            if (top > water - .65f) go.transform.position += Vector3.up * (water - .65f - top);
        }
        private static Vector3 Point(float t, int side, float offset)
        {
            Vector3 p = TropicalRiverCourse.Center(t) + TropicalRiverCourse.Right(t) * side * (TropicalRiverCourse.HalfWidth(t) + offset);
            foreach (MeshCollider bank in banks)
                if (bank.name == (side < 0 ? "Left bank" : "Right bank") && bank.Raycast(new Ray(p + Vector3.up * 35, Vector3.down), out RaycastHit hit, 70))
                    return hit.point + Vector3.up * .018f;
            return p + Vector3.up * (.05f + offset * .25f);
        }
        private static Bounds Bounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
            Bounds b = renderers[0].bounds; foreach (Renderer r in renderers) b.Encapsulate(r.bounds); return b;
        }
        private static GameObject Place(string name, Vector3 position, float height, float footprint, Material mat, Transform parent)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Vendor + "/Prefabs/" + name + ".prefab");
            if (source == null) throw new InvalidOperationException("Missing night flora " + name);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
            // Persist ALL material/pose/disabled-collider values, not unrecorded prefab overrides.
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.transform.rotation = Quaternion.Euler(0, R(0, 360), 0);
            Bounds b = Bounds(go);
            go.transform.localScale *= Mathf.Min(height / Mathf.Max(.05f, b.size.y), footprint / Mathf.Max(b.size.x, b.size.z));
            b = Bounds(go);
            go.transform.position += position - new Vector3(b.center.x, b.min.y, b.center.z);
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (mat != null) r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            return go;
        }
        private static Material Foliage(string name)
        {
            if (Materials.TryGetValue(name, out Material material)) return material;
            var source = AssetDatabase.LoadAssetAtPath<Material>(Vendor + "/Materials/Bioluminescent/" + name + ".mat");
            material = Copy(source, name);
            Wind(material);
            // Retain the authored UV masks, leaf normals and different palettes from Demo_Night.
            if (material.HasProperty("_Emissive_Amount")) material.SetFloat("_Emissive_Amount", 1.65f);
            if (material.HasProperty("_Enable_Pulse")) material.SetFloat("_Enable_Pulse", 1);
            if (material.HasProperty("_Pulse_Speed")) material.SetFloat("_Pulse_Speed", .23f);
            EditorUtility.SetDirty(material);
            Materials[name] = material; return material;
        }
        private static void Wind(Material mat)
        {
            foreach (string p in new[] { "_Use_Global_Weather_Controller", "_Gale_Bend", "_Enable_Strong_Wind", "_Enable_Wind_Twist" })
                if (mat.HasProperty(p)) mat.SetFloat(p, 0);
            if (mat.HasProperty("_Light_Wind_Strength")) mat.SetFloat("_Light_Wind_Strength", .08f);
            if (mat.HasProperty("_Breeze_Strength")) mat.SetFloat("_Breeze_Strength", .035f);
        }
        private static Material VineMaterial(Material source)
        {
            string name = "Vine_" + source.name;
            if (Materials.TryGetValue(name, out Material mat)) return mat;
            mat = Lit(name, new Color(.018f, .095f, .12f), new Color(.005f, .045f, .06f), .25f);
            EditorUtility.SetDirty(mat); Materials[name] = mat; return mat;
        }
        private static Material Copy(Material source, string name)
        {
            string path = DirectoryPath + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(source); AssetDatabase.CreateAsset(mat, path); }
            else EditorUtility.CopySerialized(source, mat);
            mat.name = name; mat.enableInstancing = true; return mat;
        }
        private static Material Lit(string name, Color color, Color emission, float smoothness)
        {
            string path = DirectoryPath + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            // A previous cave pass used the foliage graph here. Existing assets need the
            // shader switched too, otherwise its old UV-mask emission remains active.
            mat.shader = Shader.Find("Universal Render Pipeline/Lit");
            mat.shaderKeywords = Array.Empty<string>();
            mat.name = name; mat.SetColor("_BaseColor", color); mat.SetColor("_EmissionColor", emission);
            mat.EnableKeyword("_EMISSION"); mat.SetFloat("_Smoothness", smoothness); mat.enableInstancing = true;
            EditorUtility.SetDirty(mat); return mat;
        }
        private static void CoverBank(Transform root, int side, Material mat)
        {
            var vertices = new List<Vector3>(); var indices = new List<int>();
            for (int i = 0; i <= 100; i++)
            {
                float t = TropicalRiverCourse.ParameterAtDistance(Mathf.Lerp(352.2f, 426f, i / 100f));
                foreach (float offset in new[] { -.05f, .7f, 1.8f, 3f, 4.5f }) vertices.Add(Point(t, side, offset) + Vector3.up * .025f);
                if (i == 100) continue;
                for (int j = 0; j < 4; j++)
                {
                    int a = i * 5 + j, b = a + 5;
                    indices.AddRange(side > 0 ? new[] { a, b, a+1, a+1, b, b+1 } : new[] { a+1, b, a, b+1, b, a+1 });
                }
            }
            string path = Art + "/Meshes/CaveBasaltMargin_" + side + ".asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null) { mesh = new Mesh(); AssetDatabase.CreateAsset(mesh, path); }
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetTriangles(indices, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            var go = new GameObject("Dark planted river margin " + side); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }
        private static void ConfigureVolume(Transform cave)
        {
            const string path = "Assets/_Project/Settings/JungleRiver/CaveNight.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }
            T Component<T>() where T : VolumeComponent
            {
                if (profile.TryGet(out T c)) return c;
                c = profile.Add<T>(true); AssetDatabase.AddObjectToAsset(c, profile); return c;
            }
            var bloom = Component<Bloom>(); bloom.threshold.Override(.45f); bloom.intensity.Override(1.15f); bloom.scatter.Override(.78f); bloom.dirtIntensity.Override(0);
            var color = Component<ColorAdjustments>(); color.postExposure.Override(.1f); color.contrast.Override(12); color.saturation.Override(8);
            var balance = Component<WhiteBalance>(); balance.temperature.Override(-12); balance.tint.Override(0);
            foreach (VolumeComponent c in profile.components) EditorUtility.SetDirty(c);
            EditorUtility.SetDirty(profile);
            var volume = Group("Cave night grade | blended by camera", cave).gameObject.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 20; volume.weight = 0; volume.sharedProfile = profile;
            cave.GetComponent<CaveAtmosphere>().SetGrade(volume);
        }
        private static void ConfigureWater()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Art + "/Materials/River_Cave_Synty.mat");
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(Art + "/Shaders/CaveWater.shader");
            if (mat == null || shader == null) throw new InvalidOperationException("Missing cave water material or shader.");
            // The vendor graph has no emission output. Give the cave its own water surface,
            // retaining scene refraction and real light/probe reflections at night exposure.
            mat.shader = shader;
            mat.shaderKeywords = Array.Empty<string>();
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetColor("_Shallow_Color", new Color(.035f, .20f, .23f));
            mat.SetColor("_Deep_Color", new Color(.012f, .055f, .095f));
            mat.SetColor("_Shore_Color", new Color(.035f, .7f, .8f));
            mat.SetFloat("_Depth_Density", .32f);
            mat.SetFloat("_Water_Emission", .45f);
            mat.SetFloat("_Wave_Scale", 1.6f);
            mat.SetFloat("_Wave_Speed", .65f);
            mat.SetFloat("_Normal_Intensity", .22f);
            mat.SetFloat("_Smoothness", .84f);
            mat.SetFloat("_Ripple_Glow", .13f);
            mat.SetFloat("_Shore_Width", .18f);
            mat.SetFloat("_Shore_Glow", .9f);
            mat.SetFloat("_Refraction", .006f);
            EditorUtility.SetDirty(mat);
        }
    }
}
