using System.IO;
using Noddsay.UI.Flow.Screens;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Noddsay.UI.Flow.Editor
{
    /// <summary>Renders isolated prefab previews without changing the user's open scene.</summary>
    public static class JungleEntryPreview
    {
        public static void Capture(string prefabName, string output, int width = 1920, int height = 1080)
        {
            var previousScene = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            RenderTexture target = null;
            Texture2D pixels = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                var cameraObject = new GameObject("Entry Preview Camera", typeof(Camera));
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
                var camera = cameraObject.GetComponent<Camera>();
                camera.scene = scene;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.04f, .18f, .23f);
                camera.cullingMask = 1 << 5;
                camera.orthographic = true;
                camera.transform.position = new Vector3(0, 0, -10);
                target = new RenderTexture(width, height, 24);
                camera.targetTexture = target;
                var canvasObject = new GameObject("Entry Preview Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasObject.layer = 5;
                SceneManager.MoveGameObjectToScene(canvasObject, scene);
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                var scaler = canvasObject.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280, 720);
                scaler.matchWidthOrHeight = .5f;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/Screens/" + prefabName + ".prefab");
                var screen = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                screen.transform.SetParent(canvas.transform, false);
                screen.SetActive(true);
                screen.GetComponent<CanvasGroup>().alpha = 1;
                var splash = screen.GetComponent<SplashScreen>();
                if (splash) { splash.loadingFill.fillAmount = .6f; splash.loadingLabel.text = "불러오는 중… 60%"; }
                Canvas.ForceUpdateCanvases();
                var layout = screen.GetComponent<EntryScreenLayout>();
                if (layout) layout.SendMessage("LateUpdate");
                foreach (var text in screen.GetComponentsInChildren<TMP_Text>(true)) text.ForceMeshUpdate();
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                File.WriteAllBytes(output, pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                if (pixels) Object.DestroyImmediate(pixels);
                EditorSceneManager.CloseScene(scene, true);
                if (previousScene.IsValid()) SceneManager.SetActiveScene(previousScene);
                if (target) { target.Release(); Object.DestroyImmediate(target); }
            }
        }
    }
}
