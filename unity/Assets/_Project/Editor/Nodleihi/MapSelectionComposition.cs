using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.Nodleihi.MapSelection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Adds a few supporting coastlines without rebuilding either playable destination's art.</summary>
    public static class MapSelectionComposition
    {
        private const string Art = "Assets/_Project/Art/UI/MapSelection/WorldV2";
        private const string GroupName = "Surrounding archipelago • foreground and distant coasts";
        private const int WorldLayer = 29;

        /// <summary>Explicit authoring action. Only replaces this helper's own supporting island group.</summary>
        public static void Apply(MapDioramaRig rig)
        {
            if (!rig || !rig.lens || !rig.overview) throw new ArgumentException("A complete map diorama is required.");
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before composing the map world.");
            Directory.CreateDirectory(Art + "/Materials");
            Directory.CreateDirectory(Art + "/Meshes");

            Transform previous = rig.transform.Find(GroupName);
            if (previous) Object.DestroyImmediate(previous.gameObject);
            // Clone the already-sanitised, correctly shaded art, not raw vendor prefabs with gameplay components.
            var templates = rig.GetComponentsInChildren<Transform>(true)
                .GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First().gameObject);
            Transform surround = Group(GroupName, rig.transform, Vector3.zero);
            Material green = Terrain("Supporting coast • grass and sand", new Color(.63f, .53f, .35f), new Color(.16f, .37f, .095f));
            Material warm = Terrain("Supporting coast • warm stone", new Color(.62f, .45f, .28f), new Color(.75f, .58f, .37f));
            Material distant = Terrain("Supporting coast • atmospheric distance", new Color(.14f, .28f, .31f), new Color(.19f, .35f, .36f));
            Material shallows = ShallowsMaterial();

            // The lower centre is open sea in the overview, but lies outside both selected camera frusta.
            Transform sandbar = Islet(surround, "Palm sandbar", new Vector2(9, -19), new Vector2(5.3f, 2.1f), .62f, 2.7f, green, shallows, true);
            Prop(templates, "SM_Env_Tree_Palm_03", sandbar, new Vector3(-.9f, .32f, .7f), 3.7f, -35);
            Prop(templates, "SM_Env_Tree_Palm_01", sandbar, new Vector3(1.5f, .35f, .6f), 2.7f, 65);
            Prop(templates, "SM_Env_Rock_02", sandbar, new Vector3(3.2f, -.05f, -.1f), .75f, 30);
            Prop(templates, "SM_Env_Bush_Tropical_01", sandbar, new Vector3(-2.4f, .15f, .8f), .9f, 70);

            Transform right = Islet(surround, "Eastern sandstone shoal", new Vector2(37, 8), new Vector2(4.4f, 3.2f), 1.0f, 5.1f, warm, shallows);
            Prop(templates, "CGM_ENV_GRD_rock4", right, new Vector3(-.6f, .45f, .6f), 2.7f, 20);
            Prop(templates, "CGM_ENV_GRD_rock4", right, new Vector3(1.4f, .25f, -.1f), 1.5f, 130);
            Prop(templates, "SM_Env_Rock_04", right, new Vector3(-2.0f, .05f, -1.0f), .75f, 120);

            // Keep this supporting coastline in the distant sea behind the two destinations.
            Transform foreground = Islet(surround, "Near shore • cropped by overview", new Vector2(5, 83), new Vector2(10.8f, 5.0f), 1.4f, 1.1f, green, shallows);
            Prop(templates, "SM_Env_Rock_03", foreground, new Vector3(-5.8f, .15f, 1.1f), 1.3f, 35);
            Prop(templates, "SM_Env_Tree_Palm_04", foreground, new Vector3(-2.8f, .95f, -.7f), 5.0f, -60);
            Prop(templates, "SM_Env_Bush_Tropical_02", foreground, new Vector3(-4.6f, .65f, -.2f), 1.6f, 20);

            Transform western = Islet(surround, "Western headland", new Vector2(-25, 41), new Vector2(11, 5), 1.5f, 4.2f, green, shallows);
            Prop(templates, "SM_Env_Rock_Cliff_02", western, new Vector3(-1.8f, .20f, .6f), 4.0f, 80, .7f);
            Prop(templates, "SM_Env_Rock_Cliff_01", western, new Vector3(3.5f, .15f, 1.0f), 2.6f, 210, .75f);
            Prop(templates, "SM_Env_Tree_Forest_02", western, new Vector3(-4.4f, .9f, .8f), 3.5f, 15);
            Prop(templates, "SM_Env_Tree_Forest_01", western, new Vector3(2.0f, 1.1f, 1.4f), 3.2f, 50);
            Prop(templates, "SM_Env_Tree_Palm_03", western, new Vector3(6.5f, .55f, -.25f), 3.5f, 140);
            Prop(templates, "SM_Env_Rock_03", western, new Vector3(-4.0f, .2f, -.8f), 2.1f, 25, 1.6f);
            Prop(templates, "SM_Env_Rock_02", western, new Vector3(.3f, .3f, -.9f), 2.5f, 170, 1.4f);
            Prop(templates, "SM_Env_Rock_05", western, new Vector3(4.8f, .2f, .6f), 1.5f, 75, 1.5f);
            Prop(templates, "SM_Env_Tree_Forest_01", western, new Vector3(-2.1f, 1.3f, 1.4f), 4.1f, 110);
            Prop(templates, "SM_Env_Tree_Forest_02", western, new Vector3(.2f, 1.2f, 1.0f), 3.6f, 190);
            Prop(templates, "SM_Env_Tree_Forest_02", western, new Vector3(4.0f, 1.0f, 1.4f), 2.8f, 245);
            Prop(templates, "SM_Env_Bush_Tropical_02", western, new Vector3(-5.0f, .55f, -.3f), 1.5f, 60);
            Prop(templates, "SM_Env_Bush_Tropical_01", western, new Vector3(2.9f, .7f, -.8f), 1.6f, 90);

            RidgeCoast(surround, "Far western coast", new Vector2(-42, 111), new Vector2(24, 10), 7.2f, .9f, distant);
            RidgeCoast(surround, "Far central coast", new Vector2(13, 133), new Vector2(25, 10), 9.0f, 3.2f, distant);
            RidgeCoast(surround, "Far eastern coast", new Vector2(70, 110), new Vector2(20, 9), 6.4f, 6.1f, distant);

            MapSelectionFutureRegion.Apply(rig);

            // Eight percent closer than the original overview; keep the large UI and close-up poses intact.
            rig.overview.localPosition = new Vector3(-7, 29, -50);
            rig.overview.localRotation = Quaternion.LookRotation(new Vector3(-6, 1, 8) - rig.overview.localPosition);
            rig.lens.transform.SetPositionAndRotation(rig.overview.position, rig.overview.rotation);
            SetLayer(surround);
            if (rig.TryGetComponent<MapSelectionWorldLighting>(out var lighting)) lighting.Apply();
            EditorUtility.SetDirty(rig);
        }

        private static Transform Islet(Transform parent, string name, Vector2 center, Vector2 radius, float height,
            float phase, Material terrain, Material shallows, bool crescent = false)
        {
            Transform root = Group(name, parent, new Vector3(center.x, OceanHeight(center.x, center.y) + .22f, center.y));
            const int sectors = 64, rings = 15;
            var vertices = new Vector3[1 + sectors * rings];
            var colors = new Color[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new List<int>(sectors * rings * 6);
            vertices[0] = new Vector3(0, height, 0); colors[0] = new Color(.82f, 0, 0, 1);
            if (crescent)
            {
                float cove = Mathf.Exp(-Mathf.Pow(.12f / .58f, 2) - Mathf.Pow(.75f / .7f, 2));
                vertices[0].y -= cove * (height + .85f);
                colors[0] = new Color(Mathf.SmoothStep(0, .88f, Mathf.InverseLerp(.1f, .7f, vertices[0].y)), 0, 0, 1);
            }
            for (int ring = 1; ring <= rings; ring++)
            for (int sector = 0; sector < sectors; sector++)
            {
                int i = 1 + (ring - 1) * sectors + sector;
                float a = sector * Mathf.PI * 2 / sectors;
                float r = ring / (float)rings;
                float edge = 1 + .14f * Mathf.Sin(a * 3 + phase) + .065f * Mathf.Cos(a * 5 - phase);
                float x = Mathf.Cos(a) * radius.x * r * edge;
                float z = Mathf.Sin(a) * radius.y * r * edge;
                float ridge = Mathf.Lerp(1, .65f + Mathf.PerlinNoise(x * .17f + phase, z * .22f + 9) * .5f, r);
                float coast = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.52f, 1, r));
                float y = -.8f + coast * (.8f + height * ridge);
                if (crescent)
                {
                    // A low crescent beach with a seaward inlet, instead of a raised round lawn.
                    float coveX = (x + radius.x * .12f) / (radius.x * .58f);
                    float coveZ = (z + radius.y * .75f) / (radius.y * .7f);
                    y -= Mathf.Exp(-(coveX * coveX + coveZ * coveZ)) * (height + .85f);
                }
                vertices[i] = new Vector3(x, y, z);
                uv[i] = new Vector2(x, z) * .25f;
                colors[i] = new Color(Mathf.SmoothStep(0, .88f, Mathf.InverseLerp(.1f, .7f, y)), 0, 0, 1);
                int next = 1 + (ring - 1) * sectors + (sector + 1) % sectors;
                if (ring == 1) triangles.AddRange(new[] { 0, next, i });
                else
                {
                    int previous = i - sectors, previousNext = next - sectors;
                    triangles.AddRange(new[] { previous, next, i, previous, previousNext, next });
                }
            }
            MeshObject(root, name, vertices, uv, colors, triangles, terrain, true);
            if (shallows) Shoal(root, name + " • soft shallow water", radius * 1.65f, phase, shallows);
            return root;
        }

        private static void RidgeCoast(Transform parent, string name, Vector2 center, Vector2 radius,
            float height, float phase, Material material)
        {
            // Unequal rounded ridges read as distant coastline without competing with the pyramids.
            // This has its own profile; the broad, flat-topped beach profile is deliberately not reused.
            Transform root = Group(name, parent, new Vector3(center.x, OceanHeight(center.x, center.y) + .22f, center.y));
            const int nx = 40, nz = 12;
            var points = new Vector3[(nx + 1) * (nz + 1)];
            var blend = new Color[points.Length];
            for (int z = 0; z <= nz; z++)
            for (int x = 0; x <= nx; x++)
            {
                float u = x / (float)nx * 2 - 1, v = z / (float)nz * 2 - 1;
                float ridgeZ = .19f * Mathf.Sin(u * 3.8f + phase);
                float a = Mathf.Max(0, 1 - Mathf.Abs(u + .62f + Mathf.Sin(phase) * .08f) / .42f) * .53f;
                float b = Mathf.Max(0, 1 - Mathf.Abs(u + .13f) / .46f) * (.90f + .10f * Mathf.Sin(phase));
                float c = Mathf.Max(0, 1 - Mathf.Abs(u - .28f - Mathf.Cos(phase) * .07f) / .34f);
                float d = Mathf.Max(0, 1 - Mathf.Abs(u - .67f) / .37f) * .54f;
                float peak = Mathf.Max(Mathf.Max(Mathf.SmoothStep(0, .53f, a / .53f), Mathf.SmoothStep(0, 1, b)),
                    Mathf.Max(Mathf.SmoothStep(0, 1, c), Mathf.SmoothStep(0, .54f, d / .54f)));
                float slope = Mathf.Max(0, 1 - Mathf.Abs(v - ridgeZ) / .82f);
                float coast = Mathf.Clamp01((1 - Mathf.Abs(u)) * 7) * Mathf.Clamp01((1 - Mathf.Abs(v)) * 5);
                float px = u * radius.x, pz = v * radius.y;
                float y = -.85f + coast * (height * peak * Mathf.Pow(slope, .78f) + .65f);
                y += OceanHeight(center.x + px, center.y + pz) - OceanHeight(center.x, center.y);
                int i = z * (nx + 1) + x;
                points[i] = new Vector3(px, y, pz);
                blend[i] = new Color(Mathf.InverseLerp(.3f, height * .85f, y) * .78f, 0, 0, 1);
            }
            var triangles = new List<int>(nx * nz * 6);
            for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
            {
                int a = z * (nx + 1) + x, b = a + 1, c = a + nx + 1, d = c + 1;
                int[] face = (x + z) % 2 == 0 ? new[] { a, c, b, b, c, d } : new[] { a, d, b, a, c, d };
                triangles.AddRange(face);
            }
            MeshObject(root, name, points, new Vector2[points.Length], blend, triangles, material, true);
        }

        private static void Shoal(Transform parent, string name, Vector2 radius, float phase, Material material)
        {
            // Vertex alpha softens both edges; no white rings, shoreline lines or opaque water disks.
            const int sectors = 64, rings = 5;
            var vertices = new Vector3[1 + sectors * rings];
            var colors = new Color[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new List<int>(sectors * rings * 6);
            vertices[0] = new Vector3(0, -.175f, 0); colors[0] = Color.white;
            for (int ring = 1; ring <= rings; ring++)
            for (int sector = 0; sector < sectors; sector++)
            {
                int i = 1 + (ring - 1) * sectors + sector;
                float r = ring / (float)rings, a = sector * Mathf.PI * 2 / sectors;
                float edge = 1 + .12f * Mathf.Sin(a * 3 + phase) + .05f * Mathf.Cos(a * 5 - phase);
                vertices[i] = new Vector3(Mathf.Cos(a) * radius.x * r * edge, -.175f, Mathf.Sin(a) * radius.y * r * edge);
                colors[i] = new Color(1, 1, 1, 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.40f, 1, r)));
                int next = 1 + (ring - 1) * sectors + (sector + 1) % sectors;
                if (ring == 1) triangles.AddRange(new[] { 0, next, i });
                else triangles.AddRange(new[] { i - sectors, next, i, i - sectors, next - sectors, next });
            }
            MeshObject(parent, name, vertices, uv, colors, triangles, material, false);
        }

        private static void Prop(Dictionary<string, GameObject> templates, string source, Transform parent, Vector3 position,
            float height, float yaw, float width = 1)
        {
            if (!templates.TryGetValue(source, out var template))
                throw new InvalidOperationException("Map composition needs the existing world prop: " + source);
            var instance = Object.Instantiate(template, parent, false);
            instance.name = source;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            instance.SetActive(true);
            var renderers = instance.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
            if (renderers.Length == 0) throw new InvalidOperationException("Map prop has no visible mesh: " + source);
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            instance.transform.localScale *= height / Mathf.Max(.01f, bounds.size.y);
            instance.transform.localScale = Vector3.Scale(instance.transform.localScale, new Vector3(width, 1, width));
            bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            instance.transform.position += parent.TransformPoint(position) - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        }

        private static void MeshObject(Transform parent, string name, Vector3[] vertices, Vector2[] uv, Color[] colors,
            List<int> triangles, Material material, bool castsShadow)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = vertices; mesh.uv = uv; mesh.colors = colors; mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            string path = Art + "/Meshes/Surroundings_" + safe + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing)
            {
                existing.Clear(); existing.vertices = mesh.vertices; existing.uv = mesh.uv; existing.colors = mesh.colors;
                existing.triangles = mesh.triangles; existing.normals = mesh.normals; existing.bounds = mesh.bounds;
                EditorUtility.SetDirty(existing); Object.DestroyImmediate(mesh); mesh = existing;
            }
            else AssetDatabase.CreateAsset(mesh, path);
            var go = Group(name, parent, Vector3.zero).gameObject;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castsShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = castsShadow;
        }

        private static Material Terrain(string name, Color low, Color high)
        {
            var material = new Material(Shader.Find("Noddsay/MapSelection/Sculpted Terrain")) { name = name };
            material.SetColor("_LowColor", low); material.SetColor("_HighColor", high);
            return SaveMaterial(material);
        }

        private static Material ShallowsMaterial()
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"))
                { name = "Supporting coast • translucent shoals", renderQueue = (int)RenderQueue.Transparent };
            material.SetColor("_BaseColor", new Color(.06f, .66f, .57f, .27f));
            material.SetFloat("_Surface", 1); material.SetFloat("_Blend", 0);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0); material.SetFloat("_Cull", (float)CullMode.Off);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); material.SetOverrideTag("RenderType", "Transparent");
            return SaveMaterial(material);
        }

        private static Material SaveMaterial(Material material)
        {
            string path = Art + "/Materials/" + material.name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!existing) { AssetDatabase.CreateAsset(material, path); return material; }
            EditorUtility.CopySerialized(material, existing); EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(material); return existing;
        }

        internal static float OceanHeight(float x, float z)
        {
            const float radius = 3500;
            float distance = Mathf.Sqrt(x * x + z * z);
            float curvature = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(50, 130, distance));
            return (Mathf.Sqrt(radius * radius - x * x - z * z) - radius) * curvature - .22f;
        }

        private static Transform Group(string name, Transform parent, Vector3 position)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = position;
            go.layer = WorldLayer; return go.transform;
        }

        private static void SetLayer(Transform root)
        {
            foreach (Transform item in root.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = WorldLayer;
        }
    }
}
