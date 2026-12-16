using System;
using System.IO;
using System.Linq;
using Noddsay.Nodleihi.MapSelection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Explicit shoreline authoring. Landmarks and upper terrain remain in their authored positions.</summary>
    public static class MapSelectionCoastRefinement
    {
        private const string Art = "Assets/_Project/Art/UI/MapSelection/WorldV2";
        private const int Resolution = 1024;
        private const float DistanceRange = 14;
        private static readonly Vector4 Bounds = new Vector4(-70, -55, 160, 180);

        /// <summary>Refresh water after moving scenery, without regenerating any terrain or materials.</summary>
        public static void RefreshDistances(MapDioramaRig rig)
        {
            if (!rig) throw new ArgumentNullException(nameof(rig));
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before authoring coastlines.");
            var terrain = rig.GetComponentsInChildren<MeshFilter>(true)
                .Where(f => f.sharedMesh && IsGround(f.name) && ActiveUnderRoot(f.transform,rig.transform)).ToArray();
            Texture2D coast = BakeCoast(rig.transform,terrain);
            var ocean = rig.transform.Find("Horizon ocean");
            if (!ocean) throw new InvalidOperationException("Horizon ocean is missing.");
            var material = ocean.GetComponent<Renderer>().sharedMaterial;
            material.SetTexture("_CoastMap",coast);
            EditorUtility.SetDirty(material);
        }

        private static bool ActiveUnderRoot(Transform node,Transform root)
        {
            for (var item=node; item && item!=root; item=item.parent)
                if (!item.gameObject.activeSelf) return false;
            return true;
        }

        public static void Apply(MapDioramaRig rig)
        {
            if (!rig) throw new ArgumentNullException(nameof(rig));
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before authoring coastlines.");
            var filters = rig.GetComponentsInChildren<MeshFilter>(true);
            var jungle = filters.FirstOrDefault(f => f.name.StartsWith("Sculpted jungle landform", StringComparison.Ordinal));
            var desert = filters.FirstOrDefault(f => f.name == "Wind sculpted dune ridges");
            if (jungle) Refine(jungle, "001_Sculpted jungle landform • sand and moss.asset", "River", new Vector2(13, 12), false);
            if (desert) Refine(desert, "008_Wind sculpted dune ridges.asset", "Desert", new Vector2(15, 13), true);

            foreach (var t in rig.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Far western coast" || t.name == "Far central coast" || t.name == "Far eastern coast"
                    || t.name.Contains("soft shallow water")) t.gameObject.SetActive(false);
            }
            var terrain = rig.GetComponentsInChildren<MeshFilter>()
                .Where(f => f.sharedMesh && IsGround(f.name)).ToArray();
            Texture2D coast = BakeCoast(rig.transform, terrain);
            var shader = Shader.Find("Noddsay/MapSelection/Coastal Sea");
            if (!shader) throw new InvalidOperationException("Import MapSelectionCoastalSea.shader before refining the coast.");
            var material = new Material(shader) { name = "Coastal ocean" };
            MapSelectionLighting.SetCoastalPalette(material);
            material.SetTexture("_CoastMap", coast);
            material.SetVector("_CoastBounds", new Vector4(Bounds.x, Bounds.y, 1 / Bounds.z, 1 / Bounds.w));
            material.SetFloat("_CoastDistance", DistanceRange);
            material.SetFloat("_FoamAmount", .12f);
            var skybox = rig.lens.GetComponent<Skybox>();
            if (skybox && skybox.material && skybox.material.HasProperty("_Tex") && skybox.material.GetTexture("_Tex") is Cubemap cube)
            {
                material.SetTexture("_SkyCube", cube);
                material.SetFloat("_SkyRotation", skybox.material.HasProperty("_Rotation") ? skybox.material.GetFloat("_Rotation") : 0);
                material.SetFloat("_SkyHorizonLift", skybox.material.HasProperty("_HorizonLift") ? skybox.material.GetFloat("_HorizonLift") : 0);
                material.SetFloat("_SkyReflection", 1);
            }
            var ocean = rig.transform.Find("Horizon ocean");
            if (!ocean) throw new InvalidOperationException("Horizon ocean is missing.");
            ocean.GetComponent<Renderer>().sharedMaterial = SaveMaterial(material);
            if (rig.TryGetComponent<MapSelectionWorldLighting>(out var lighting)) lighting.Apply();
        }

        private static bool IsGround(string name) => name.StartsWith("Sculpted jungle landform", StringComparison.Ordinal)
            || name == "Wind sculpted dune ridges" || name == "Palm sandbar" || name == "Western headland"
            || name == "Eastern sandstone shoal" || name == "Near shore • cropped by overview"
            || name == "Only the distant coastline is visible" || name == Noddsay.Editor.ChristmasMapBuilder.IslandGround;

        private static void Refine(MeshFilter filter, string sourceFile, string name, Vector2 radius, bool desert)
        {
            // Always derive from the original authored mesh so reapplying is deterministic.
            var original = AssetDatabase.LoadAssetAtPath<Mesh>(Art + "/Meshes/" + sourceFile);
            if (!original) throw new InvalidOperationException("Original coast mesh is missing: " + sourceFile);
            var shader = Shader.Find("Noddsay/MapSelection/Coastal Terrain");
            if (!shader) throw new InvalidOperationException("Import MapSelectionCoastalTerrain.shader before refining the coast.");
            var vertices = original.vertices;
            var colors = original.colors;
            var uv = original.uv;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                // Leave the upper dunes, river banks, and landmark platforms exactly as authored.
                if (p.y >= 1.5f) continue;
                float r = new Vector2(p.x / radius.x, p.z / radius.y).magnitude;
                float outer = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.65f, .90f, r));
                float low = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.15f, 1.5f, p.y));
                float influence = outer * low;
                float angle = Mathf.Atan2(p.z / radius.y, p.x / radius.x);
                float phase = desert ? .8f : 2.3f;
                // Broad, uneven spits and small coves change the silhouette without noisy ripples.
                float shelfWidth = 1.15f + Mathf.Sin(angle * 3 + phase) * .66f
                    + Mathf.Sin(angle * 5 + .6f) * .32f;
                float cove = desert
                    ? Cove(p, new Vector2(9.3f, -7.3f), new Vector2(3.2f, 3.5f))
                        + Cove(p, new Vector2(-8.8f, -8.1f), new Vector2(2.5f, 2.8f)) * .7f
                    : Cove(p, new Vector2(-9, -4.5f), new Vector2(3.0f, 3.0f))
                        + Cove(p, new Vector2(8.1f, -6.4f), new Vector2(2.6f, 2.8f)) * .65f;
                Vector2 radial = new Vector2(p.x, p.z).normalized;
                Vector2 tangent = new Vector2(-radial.y, radial.x);
                Vector2 offset = (radial * (shelfWidth - cove * .35f)
                    + tangent * (Mathf.Sin(angle * 4 + phase) * .16f)) * influence;
                p.x += offset.x;
                p.z += offset.y;
                // Flatten the last slope into a low beach that continues below the water surface.
                float shelfHeight = -.22f + (p.y + .22f) * .36f;
                p.y = Mathf.Lerp(p.y, shelfHeight, influence) - cove * influence * .42f;
                vertices[i] = p;
            }
            // One shared vertex grid gives continuous normals across the wet/dry transition.
            // Wetness is interpolated per pixel in the coastal terrain shader, never per triangle.
            var mesh = new Mesh { name = name + " refined coast", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices; mesh.colors = colors; mesh.uv = uv;
            mesh.triangles = original.triangles;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string path = Art + "/Meshes/CoastRefined_" + name + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved)
            {
                saved.Clear(); saved.indexFormat = mesh.indexFormat; saved.vertices = mesh.vertices;
                saved.colors = mesh.colors; saved.uv = mesh.uv; saved.subMeshCount = 1;
                saved.triangles = mesh.triangles;
                saved.normals = mesh.normals; saved.bounds = mesh.bounds;
                EditorUtility.SetDirty(saved); Object.DestroyImmediate(mesh);
            }
            else { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
            filter.sharedMesh = saved;
            var renderer = filter.GetComponent<Renderer>();
            var baseMaterial = renderer.sharedMaterial;
            var terrain = new Material(shader) { name = name + " continuous shoreline" };
            terrain.SetColor("_LowColor", baseMaterial.GetColor("_LowColor"));
            terrain.SetColor("_HighColor", baseMaterial.GetColor("_HighColor"));
            terrain.SetVector("_CoastRadius", new Vector4(radius.x, radius.y, 0, 0));
            terrain.SetFloat("_WetLevel", -.22f);
            terrain.SetFloat("_WetFade", .65f);
            terrain.SetFloat("_WetDarkening", desert ? .23f : .19f);
            renderer.sharedMaterials = new[] { SaveMaterial(terrain) };
        }

        private static float Cove(Vector3 point, Vector2 center, Vector2 size)
        {
            Vector2 offset = new Vector2((point.x - center.x) / size.x, (point.z - center.y) / size.y);
            return Mathf.Exp(-offset.sqrMagnitude);
        }

        private static Texture2D BakeCoast(Transform root, MeshFilter[] filters)
        {
            int count = Resolution * Resolution;
            var heights = Enumerable.Repeat(float.NegativeInfinity, count).ToArray();
            foreach (var filter in filters)
            {
                var vertices = filter.sharedMesh.vertices;
                Matrix4x4 matrix = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                int[] triangles = filter.sharedMesh.triangles;
                for (int t = 0; t < triangles.Length; t += 3)
                    Rasterize(vertices[triangles[t]], vertices[triangles[t + 1]], vertices[triangles[t + 2]], heights);
            }
            float dx = Bounds.z / (Resolution - 1), dz = Bounds.w / (Resolution - 1);
            var distances = new float[count];
            for (int z = 0; z < Resolution; z++)
            for (int x = 0; x < Resolution; x++)
            {
                int i = z * Resolution + x;
                float px = Bounds.x + x * dx, pz = Bounds.y + z * dz;
                distances[i] = heights[i] > OceanHeight(px, pz) + .015f ? 0 : DistanceRange;
            }
            float diagonal = Mathf.Sqrt(dx * dx + dz * dz);
            for (int z = 0; z < Resolution; z++)
            for (int x = 0; x < Resolution; x++)
            {
                int i = z * Resolution + x; float d = distances[i];
                if (x > 0) d = Mathf.Min(d, distances[i - 1] + dx);
                if (z > 0) d = Mathf.Min(d, distances[i - Resolution] + dz);
                if (x > 0 && z > 0) d = Mathf.Min(d, distances[i - Resolution - 1] + diagonal);
                if (x + 1 < Resolution && z > 0) d = Mathf.Min(d, distances[i - Resolution + 1] + diagonal);
                distances[i] = d;
            }
            for (int z = Resolution - 1; z >= 0; z--)
            for (int x = Resolution - 1; x >= 0; x--)
            {
                int i = z * Resolution + x; float d = distances[i];
                if (x + 1 < Resolution) d = Mathf.Min(d, distances[i + 1] + dx);
                if (z + 1 < Resolution) d = Mathf.Min(d, distances[i + Resolution] + dz);
                if (x > 0 && z + 1 < Resolution) d = Mathf.Min(d, distances[i + Resolution - 1] + diagonal);
                if (x + 1 < Resolution && z + 1 < Resolution) d = Mathf.Min(d, distances[i + Resolution + 1] + diagonal);
                distances[i] = d;
            }
            var pixels = new Color32[count];
            for (int i = 0; i < count; i++) pixels[i] = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(distances[i] / DistanceRange) * 255), 0, 0, 255);
            var image = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false, true);
            image.SetPixels32(pixels); image.Apply();
            string path = Art + "/CoastDistance.png";
            File.WriteAllBytes(path, image.EncodeToPNG()); Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = false; importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp; importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = Resolution; importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void Rasterize(Vector3 a, Vector3 b, Vector3 c, float[] heights)
        {
            float sx = (Resolution - 1) / Bounds.z, sz = (Resolution - 1) / Bounds.w;
            Vector2 pa = new Vector2((a.x - Bounds.x) * sx, (a.z - Bounds.y) * sz);
            Vector2 pb = new Vector2((b.x - Bounds.x) * sx, (b.z - Bounds.y) * sz);
            Vector2 pc = new Vector2((c.x - Bounds.x) * sx, (c.z - Bounds.y) * sz);
            float denominator = (pb.y - pc.y) * (pa.x - pc.x) + (pc.x - pb.x) * (pa.y - pc.y);
            if (Mathf.Abs(denominator) < .0001f) return;
            int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x))), 0, Resolution - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))), 0, Resolution - 1);
            int minZ = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y))), 0, Resolution - 1);
            int maxZ = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))), 0, Resolution - 1);
            for (int z = minZ; z <= maxZ; z++)
            for (int x = minX; x <= maxX; x++)
            {
                float u = ((pb.y - pc.y) * (x - pc.x) + (pc.x - pb.x) * (z - pc.y)) / denominator;
                float v = ((pc.y - pa.y) * (x - pc.x) + (pa.x - pc.x) * (z - pc.y)) / denominator;
                float w = 1 - u - v;
                if (u < -.001f || v < -.001f || w < -.001f) continue;
                int index = z * Resolution + x;
                heights[index] = Mathf.Max(heights[index], u * a.y + v * b.y + w * c.y);
            }
        }

        private static float OceanHeight(float x, float z)
        {
            const float radius = 3500;
            float distance = Mathf.Sqrt(x * x + z * z);
            float curvature = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(50, 130, distance));
            return (Mathf.Sqrt(radius * radius - x * x - z * z) - radius) * curvature - .22f;
        }

        private static Material SaveMaterial(Material material)
        {
            string path = Art + "/Materials/" + material.name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!existing) { AssetDatabase.CreateAsset(material, path); return material; }
            EditorUtility.CopySerialized(material, existing); EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(material); return existing;
        }
    }
}
