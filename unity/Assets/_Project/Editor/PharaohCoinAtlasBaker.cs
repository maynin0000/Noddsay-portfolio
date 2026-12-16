using System.IO;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Editor
{
    // Bakes the 49k-triangle pharaoh coin into a 1024x512 atlas for the 64-triangle coin of PharaohCoinHoard:
    // the model's +Y side (plain) on the left half, its -Y side (the pharaoh) on the right, each seen straight on
    // with its relief shaded in (the cave shader has no normal map).
    public static class PharaohCoinAtlasBaker
    {
        public const string Folder = "Assets/_Project/Art/Maps/DesertCarpet/PharaohCoin/";
        public const string AtlasPath = Folder + "PharaohCoinAtlas.png";
        private const int Size = 512;

        public static Texture2D Atlas()
        {
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            return atlas ? atlas : Bake();
        }

        [MenuItem("noddsay/Sandbox/Bake Pharaoh Coin Atlas")]
        public static Texture2D Bake()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "PharaohCoin.fbx");
            if (!model) throw new System.InvalidOperationException("Missing " + Folder + "PharaohCoin.fbx");
            var mesh = model.GetComponentInChildren<MeshFilter>().sharedMesh;
            var albedo = new Texture2D(2, 2);
            albedo.LoadImage(File.ReadAllBytes(Folder + "Color.jpg"));
            Vector3[] positions = mesh.vertices, meshNormals = mesh.normals; Vector2[] meshUvs = mesh.uv; int[] triangles = mesh.triangles;
            var probe = new GameObject("Coin bake probe") { hideFlags = HideFlags.HideAndDontSave };
            var collider = probe.AddComponent<MeshCollider>(); collider.sharedMesh = mesh;
            var bounds = mesh.bounds; float extent = Mathf.Max(bounds.extents.x, bounds.extents.z);
            var light = new Vector3(-.45f, .75f, .5f).normalized;
            var pixels = new Color[Size * 2 * Size];
            var background = new Color(.33f, .22f, .07f);
            var hits = new bool[Size * Size]; var heights = new float[Size * Size]; var colors = new Color[Size * Size];
            for (int face = 0; face < 2; face++)
            {
                // The back is seen from below; flipping Y keeps both faces in the same "facing the viewer" frame.
                float sign = face == 0 ? 1 : -1, lowest = float.MaxValue, highest = float.MinValue;
                for (int j = 0; j < Size; j++)
                    for (int i = 0; i < Size; i++)
                    {
                        int index = j * Size + i; hits[index] = false;
                        float x = bounds.center.x + ((i + .5f) / Size * 2 - 1) * extent, z = bounds.center.z + ((j + .5f) / Size * 2 - 1) * extent;
                        var ray = new Ray(new Vector3(x, bounds.center.y + sign * (bounds.extents.y + 1), z), Vector3.down * sign);
                        if (!collider.Raycast(ray, out var hit, bounds.size.y + 2)) continue;
                        int t = hit.triangleIndex * 3; var w = hit.barycentricCoordinate;
                        int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                        var uv = meshUvs[a] * w.x + meshUvs[b] * w.y + meshUvs[c] * w.z;
                        var normal = (meshNormals[a] * w.x + meshNormals[b] * w.y + meshNormals[c] * w.z).normalized; normal.y *= sign;
                        float diffuse = Mathf.Max(0, Vector3.Dot(normal, light));
                        float spec = Mathf.Pow(Mathf.Max(0, Vector3.Dot(Vector3.Reflect(-light, normal), Vector3.up)), 20);
                        colors[index] = albedo.GetPixelBilinear(uv.x, uv.y) * (.6f + .55f * diffuse) + new Color(1, .92f, .7f) * spec * .4f;
                        heights[index] = hit.point.y * sign; hits[index] = true;
                        lowest = Mathf.Min(lowest, heights[index]); highest = Mathf.Max(highest, heights[index]);
                    }
                for (int j = 0; j < Size; j++)
                    for (int i = 0; i < Size; i++)
                    {
                        int index = j * Size + i;
                        // Recessed relief reads darker, like grime in a stamped coin.
                        var color = hits[index] ? colors[index] * Mathf.Lerp(.78f, 1f, Mathf.InverseLerp(lowest, highest, heights[index])) : background;
                        color.a = 1; pixels[j * Size * 2 + face * Size + i] = color;
                    }
            }
            Object.DestroyImmediate(probe); Object.DestroyImmediate(albedo);
            var texture = new Texture2D(Size * 2, Size, TextureFormat.RGB24, false);
            texture.SetPixels(pixels); texture.Apply();
            File.WriteAllBytes(AtlasPath, texture.EncodeToPNG()); Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(AtlasPath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
            importer.sRGBTexture = true; importer.mipmapEnabled = true; importer.wrapMode = TextureWrapMode.Repeat; importer.anisoLevel = 4;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
        }
    }
}
