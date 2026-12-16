using System.IO;
using Noddsay.Nodleihi.Characters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Noddsay.Nodleihi.Editor
{
    public static class NodleihiCharacterSheetExporter
    {
        [MenuItem("noddsay/Nodleihi/Export Front Character Sheet")]
        public static void Export()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("Character sheet studio");
            SceneManager.MoveGameObjectToScene(root, scene);
            var rt = RenderTexture.GetTemporary(2560, 1600, 24, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            Texture2D image = null;
            try
            {
                var cameraGo = new GameObject("Sheet camera", typeof(Camera)); cameraGo.transform.SetParent(root.transform);
                var camera = cameraGo.GetComponent<Camera>(); camera.scene = scene;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(1, .975f, .92f, 1);
                camera.orthographic = true; camera.orthographicSize = 5; camera.nearClipPlane = .1f; camera.farClipPlane = 40;
                camera.transform.position = new Vector3(0, .25f, 20); camera.transform.LookAt(new Vector3(0, .25f, 0));
                for (int i = 0; i < 8; i++)
                {
                    var d = AssetDatabase.LoadAssetAtPath<NodleihiCharacter>($"Assets/_Project/Settings/Characters/Nodleihi/Character{i + 1:00}.asset");
                    var figure = Object.Instantiate(d.modelPrefab, root.transform);
                    float scale = 3.65f / d.previewBounds.size.y;
                    figure.transform.localScale *= scale;
                    float x = 5.7f - (i % 4) * 3.8f, bottom = i < 4 ? .6f : -4.25f;
                    figure.transform.position = new Vector3(x - d.previewBounds.center.x * scale, bottom - d.previewBounds.min.y * scale, 0);
                    foreach (int side in new[] { -1, 1 })
                    {
                        var lightGo = new GameObject("Soft studio light", typeof(Light)); lightGo.transform.SetParent(root.transform);
                        lightGo.transform.position = new Vector3(x + side * 1.5f, bottom + 3, 3);
                        var light = lightGo.GetComponent<Light>(); light.type = LightType.Point; light.range = 5.5f; light.intensity = side < 0 ? 11 : 7;
                    }
                }
                camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
                image = new Texture2D(2560, 1600, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 2560, 1600), 0, 0); image.Apply();
                Directory.CreateDirectory("output/unity-nodleihi");
                File.WriteAllBytes("output/unity-nodleihi/Noddsay_8Characters_Front.png", image.EncodeToPNG());
                camera.targetTexture = null;
                Debug.Log("[Nodleihi] Exported 2560x1600 front character sheet");
            }
            finally
            {
                RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
                if (image) Object.DestroyImmediate(image);
                Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
