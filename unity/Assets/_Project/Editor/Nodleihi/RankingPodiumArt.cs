using System.Collections.Generic;
using System.IO;
using Noddsay.Nodleihi.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>
    /// Ranking podium artwork, shared by every map: three adjoining blocks in gold, silver and bronze, first
    /// place tallest in the middle with second on its left and third on its right. The blocks are modelled
    /// here and rendered with the character studio shader so they sit beside the standing figures. The same
    /// geometry tells the ranking page where each crew stands and where each block's rank numeral goes.
    /// </summary>
    public static class RankingPodiumArt
    {
        public const string Path = "Assets/_Project/Art/UI/Nodleihi/Ranking/Podium.png";
        public const int Places = 3;
        /// <summary>The whole podium in canvas units; its blocks rest on the sprite's bottom edge.</summary>
        public static readonly Vector2 SpriteSize = new Vector2(560, 120);
        /// <summary>One block's width in canvas units.</summary>
        public const float BlockWidth = BlockSpan * CanvasPerUnit;

        // World units, seen by a camera looking slightly down so each block's top is visible.
        private const float Pitch = 16, CanvasPerUnit = 80, GroundMargin = 4;
        private const int PixelsPerCanvasUnit = 3;
        private const float BlockSpan = 2.3f, Depth = 1.4f, CapHeight = .1f;
        // Indexed by place: first, second, third.
        private static readonly float[] Height = { 1.05f, .78f, .56f };
        private static readonly string[] Face = { "FFC53D", "AEBFD0", "E8975A" }, CapFace = { "FFD466", "C3D0DD", "EFAB78" }, Top = { "FFE59A", "DDE5EE", "F6C9A3" };

        private static float Cos => Mathf.Cos(Pitch * Mathf.Deg2Rad);
        private static float Sin => Mathf.Sin(Pitch * Mathf.Deg2Rad);
        /// <summary>A block's centre in canvas units from the sprite's left edge.</summary>
        public static float Centre(int place) => SpriteSize.x / 2 + (place == 0 ? 0 : place == 1 ? -BlockWidth : BlockWidth);
        /// <summary>The middle of a block's top, where its crew stands, in canvas units above the sprite's bottom edge.</summary>
        public static float StandHeight(int place) => GroundMargin + (Height[place] * Cos + Depth / 2 * Sin) * CanvasPerUnit;
        /// <summary>Height of the front face below the cap, where the rank numeral goes, in canvas units.</summary>
        public static float FaceHeight(int place) => (Height[place] - CapHeight) * Cos * CanvasPerUnit;
        /// <summary>The front face's bottom edge in canvas units above the sprite's bottom edge.</summary>
        public const float FaceBottom = GroundMargin;

        public static void Ensure() { if (!File.Exists(Path)) Render(); }

        [MenuItem("noddsay/UI/Render Ranking Podium")]
        public static void Render()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Stop Play first.");
            var shader = Shader.Find("Nodleihi/Character Studio");
            if (!shader) throw new System.InvalidOperationException("Character studio shader is missing.");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            int width = Mathf.RoundToInt(SpriteSize.x) * PixelsPerCanvasUnit, height = Mathf.RoundToInt(SpriteSize.y) * PixelsPerCanvasUnit;
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("Ranking podium studio"); SceneManager.MoveGameObjectToScene(root, scene);
            var disposable = new List<Object>();
            try
            {
                var cameraGo = new GameObject("Podium camera", typeof(Camera)); cameraGo.transform.SetParent(root.transform);
                var camera = cameraGo.GetComponent<Camera>(); camera.scene = scene;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(1, 1, 1, 0);
                camera.orthographic = true; camera.nearClipPlane = .1f; camera.farClipPlane = 40;
                camera.orthographicSize = SpriteSize.y / 2 / CanvasPerUnit; camera.aspect = SpriteSize.x / SpriteSize.y;
                camera.transform.rotation = Quaternion.Euler(Pitch, 0, 0);
                // The blocks' front bottom edge (the world origin's row) sits just above the sprite's bottom edge.
                Vector3 centre = camera.transform.up * ((SpriteSize.y / 2 - GroundMargin) / CanvasPerUnit);
                camera.transform.position = centre - camera.transform.forward * 20;

                for (int place = 0; place < Places; place++)
                {
                    float middle = (Centre(place) - SpriteSize.x / 2) / CanvasPerUnit, left = middle - BlockSpan / 2, right = middle + BlockSpan / 2;
                    float body = Height[place] - CapHeight, top = Height[place];
                    Part(root.transform, Front(left, right, 0, body, disposable), Material(shader, Face[place], disposable));
                    Part(root.transform, Front(left, right, body, top, disposable), Material(shader, CapFace[place], disposable));
                    Part(root.transform, Flat(left, right, top, disposable), Material(shader, Top[place], disposable));
                }

                var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                var previous = RenderTexture.active;
                var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
                try
                {
                    camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply(); File.WriteAllBytes(Path, image.EncodeToPNG());
                }
                finally
                {
                    camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target);
                    Object.DestroyImmediate(image);
                }
                AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(Path);
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true; importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed; importer.SaveAndReimport();
            }
            finally
            {
                foreach (var item in disposable) Object.DestroyImmediate(item);
                Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static void Part(Transform parent, Mesh mesh, Material material)
        {
            var part = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static Material Material(Shader shader, string hex, List<Object> disposable)
        {
            var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetColor("_BaseColor", NodleihiUi.Hex(hex)); material.SetFloat("_BumpScale", 0);
            disposable.Add(material);
            return material;
        }

        /// <summary>A face on the front plane, towards the camera.</summary>
        private static Mesh Front(float left, float right, float bottom, float top, List<Object> disposable) =>
            Quad("Front", new Vector3(left, bottom, 0), new Vector3(left, top, 0), new Vector3(right, top, 0), new Vector3(right, bottom, 0), Vector3.back, disposable);

        /// <summary>A block's top, from the front plane to the back.</summary>
        private static Mesh Flat(float left, float right, float height, List<Object> disposable) =>
            Quad("Top", new Vector3(left, height, 0), new Vector3(left, height, Depth), new Vector3(right, height, Depth), new Vector3(right, height, 0), Vector3.up, disposable);

        private static Mesh Quad(string name, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, List<Object> disposable)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(new[] { a, b, c, d }); mesh.SetNormals(new[] { normal, normal, normal, normal });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0); mesh.RecalculateBounds();
            disposable.Add(mesh);
            return mesh;
        }
    }
}
