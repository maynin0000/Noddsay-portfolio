using System.IO;
using Noddsay.Nodleihi.Characters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    public static class CharacterSelectionPortraits
    {
        public const string Folder = "Assets/_Project/Art/UI/Nodleihi/CharacterSelection/Portraits";
        public const string StandingFolder = "Assets/_Project/Art/Characters/Nodleihi/Standing";
        public static string PathFor(int index) => Folder + $"/Face{index + 1:00}.png";
        public static string StandingPathFor(int index) => StandingFolder + $"/Char{index + 1:00}.png";
        public static void Ensure()
        {
            for (int i = 0; i < 8; i++) if (!File.Exists(PathFor(i))) { Render(); return; }
        }
        public static void EnsureStanding()
        {
            for (int i = 0; i < 8; i++) if (!File.Exists(StandingPathFor(i))) { RenderStanding(); return; }
        }
        [MenuItem("noddsay/Character Selection/Render close-up portraits")]
        public static void Render() => Render(Folder, PathFor, 512, 600, .15f, .37f, 9);

        /// <summary>Whole figures facing the camera, feet near the bottom edge, for the ranking podium.</summary>
        [MenuItem("noddsay/Character Selection/Render standing figures")]
        public static void RenderStanding() => Render(StandingFolder, StandingPathFor, 512, 512, 0, .53f, 0);

        /// <param name="lift">Camera aim above the figure's centre, as a fraction of its height.</param>
        /// <param name="frame">Half the framed height, as a fraction of the figure's height.</param>
        /// <param name="turn">Degrees the figures turn alternately left and right.</param>
        private static void Render(string folder, System.Func<int, string> pathFor, int width, int height, float lift, float frame, float turn)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Stop Play first.");
            Directory.CreateDirectory(folder);
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("Character close-up studio"); SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var cameraGo = new GameObject("Portrait camera", typeof(Camera)); cameraGo.transform.SetParent(root.transform);
                var camera = cameraGo.GetComponent<Camera>(); camera.scene = scene;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.95f, .97f, 1, 0);
                camera.orthographic = true; camera.nearClipPlane = .1f; camera.farClipPlane = 20;
                foreach (int side in new[] { -1, 1 })
                {
                    var go = new GameObject("Studio light", typeof(Light)); go.transform.SetParent(root.transform);
                    go.transform.position = new Vector3(side * 3, 4, 4);
                    var light = go.GetComponent<Light>(); light.type = LightType.Point; light.range = 14;
                    light.intensity = side < 0 ? 24 : 14;
                }
                for (int i = 0; i < 8; i++)
                {
                    var definition = AssetDatabase.LoadAssetAtPath<NodleihiCharacter>($"Assets/_Project/Settings/Characters/Nodleihi/Character{i + 1:00}.asset");
                    var figure = Object.Instantiate(definition.modelPrefab, root.transform);
                    var studioMaterials = NodleihiCharacterPreview.ApplyStudioMaterials(figure, Shader.Find("Nodleihi/Character Studio"));
                    figure.transform.localEulerAngles = definition.previewEuler + new Vector3(0, i % 2 == 0 ? -turn : turn, 0);
                    figure.transform.localScale *= definition.previewScale;
                    var bounds = definition.previewBounds;
                    Vector3 centre = figure.transform.TransformPoint(bounds.center + Vector3.up * bounds.size.y * lift);
                    camera.orthographicSize = bounds.size.y * definition.previewScale * frame;
                    camera.transform.position = centre + Vector3.forward * 9; camera.transform.LookAt(centre);
                    var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                    var previous = RenderTexture.active;
                    var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
                    string path = pathFor(i);
                    try
                    {
                        camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                        image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG());
                    }
                    finally
                    {
                        camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target);
                        Object.DestroyImmediate(image); Object.DestroyImmediate(figure);
                        foreach(var studio in studioMaterials) Object.DestroyImmediate(studio);
                    }
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                    var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                    importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                    importer.alphaIsTransparency = true; importer.mipmapEnabled = false;
                    importer.textureCompression = TextureImporterCompression.Uncompressed; importer.SaveAndReimport();
                }
            }
            finally { Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
