using System;
using Noddsay.Nodleihi.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace Noddsay.Nodleihi.Editor
{
    public static class CharacterSelectionWorkspace
    {
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox/Sandbox_CharacterSelection_UI.unity";
        [MenuItem("noddsay/Character Selection/Open UI workspace")]
        public static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            // Unity's normal save prompt protects any open, authored scene edits.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!System.IO.File.Exists(ScenePath)) Create();
            EditorSceneManager.OpenScene(ScenePath);
        }
        public static void Create()
        {
            if (System.IO.File.Exists(ScenePath)) return;
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab");
                var root = (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
                var flow = root.GetComponent<NodleihiFlow>(); flow.startPage = NodleihiPage.Character;
                flow.PreviewPage(NodleihiPage.Character);
                PrefabUtility.RecordPrefabInstancePropertyModifications(flow);
                foreach (var page in flow.pages) PrefabUtility.RecordPrefabInstancePropertyModifications(page);
                var camera = new GameObject("UI workspace camera", typeof(Camera));
                SceneManager.MoveGameObjectToScene(camera, scene); camera.tag = "MainCamera";
                camera.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor;
                camera.GetComponent<Camera>().backgroundColor = NodleihiUi.Cream;
                camera.transform.position = new Vector3(0, 0, -10);
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                SceneManager.MoveGameObjectToScene(events, scene);
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
                // The page remains a nested production prefab. Use Prefab Mode to edit it for both scenes.
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
