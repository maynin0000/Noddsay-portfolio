using System;
using System.Collections;
using Noddsay.Core;
using Noddsay.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Noddsay.UI.Flow
{
    /// <summary>
    /// Loads a stage scene additively during preparation and connects to its explicit <see cref="RaceStageRoot"/>.
    /// The stage owns its rafts, cameras and input rig; this loader only hides the UI scene's camera/listener while
    /// the stage is up, exposes the root, and unloads it again. Nothing is spawned or cloned here.
    /// </summary>
    public sealed class RiverStage : MonoBehaviour
    {
        [SerializeField, Tooltip("Which map scene to load. Comes from the stage catalog / map selection.")]
        private StageDefinition stage;
        [SerializeField, Tooltip("The UI scene camera (with its AudioListener) that steps aside while a stage is loaded. Empty = first active camera of this scene.")]
        private Camera homeCamera;

        public StageDefinition Stage { get => stage; set { if (!IsLoaded && (!IsLoading || cancelled)) stage = value; } }
        public bool IsLoaded { get; private set; }
        public bool IsLoading { get; private set; }
        /// <summary>Why the last load failed (missing scene, missing root); null after a successful load.</summary>
        public string Error { get; private set; }
        public RaceStageRoot Root { get; private set; }
        public RaceSession Race => Root != null ? Root.Race : null;
        /// <summary>Team rafts of the loaded stage (index = team). Empty slots while nothing is loaded.</summary>
        public KeyboardRowingBoat[] Boats { get; } = new KeyboardRowingBoat[2];
        public BoatFollowCamera[] Cameras { get; } = new BoatFollowCamera[2];
        public event Action Loaded, Unloaded;

        private Scene scene;
        private Scene homeScene;
        private Camera hiddenCamera;
        private AudioListener hiddenListener;
        private AsyncOperation unloading;

        private Coroutine loading;
        private int loadVersion;
        private bool cancelled;

        /// <summary>Starts the load if needed and waits until it finished or was cancelled. Safe to yield from any owner.</summary>
        public IEnumerator LoadRoutine()
        {
            while (IsLoading && cancelled) yield return null; // a cancelled load winds down first
            if (!IsLoaded && !IsLoading)
            {
                if (stage == null) { Error = "스테이지 설정이 없어요."; Debug.LogWarning("[RiverStage] " + Error, this); yield break; }
                loading = StartCoroutine(Load(++loadVersion));
            }
            while (IsLoading) yield return null;
        }

        /// <summary>The load itself runs on this component, so a cancel while the scene streams in still ends with the scene unloaded.</summary>
        private IEnumerator Load(int version)
        {
            IsLoading = true; cancelled = false; Error = null;
            homeScene = gameObject.scene;
            // A previous stage (retry) must be gone before the same scene loads again: no duplicate roots, cameras or listeners.
            while (unloading != null && !unloading.isDone) yield return null;
            unloading = null;
            HideHomeCamera();

            AsyncOperation op = null;
            if (Application.CanStreamedLevelBeLoaded(stage.sceneName))
                op = SceneManager.LoadSceneAsync(stage.sceneName, LoadSceneMode.Additive);
#if UNITY_EDITOR
            else
                op = EditorSceneManager.LoadSceneAsyncInPlayMode(stage.scenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#endif
            if (op == null)
            {
                Error = "맵 씬이 Build Settings에 없어요: " + stage.sceneName;
                Debug.LogWarning("[RiverStage] " + Error, this);
                RestoreHomeCamera(); IsLoading = false; cancelled = false;
                yield break;
            }
            while (!op.isDone) yield return null;

            scene = NewestLoadedScene(stage.sceneName);
            // Hide the stand-alone debug panels before the loaded scene gets its first GUI frame.
            var loadedRoot = RaceStageRoot.FindIn(scene);
            if (loadedRoot != null) loadedRoot.SetDebugOverlay(false);
            if (version != loadVersion)
            {
                // Unload() was called while the scene streamed in: drop it right away.
                if (scene.IsValid() && scene.isLoaded && SceneManager.sceneCount > 1) unloading = SceneManager.UnloadSceneAsync(scene);
                scene = default;
                IsLoading = false; cancelled = false;
                yield break;
            }
            SceneManager.SetActiveScene(scene); // the stage's sky, fog and lighting settings apply
            yield return null; // one frame of Awake/Start inside the stage
            if (version != loadVersion) { IsLoading = false; cancelled = false; UnloadScene(); yield break; }

            Root = RaceStageRoot.FindIn(scene);
            if (Root == null || !Root.IsComplete)
            {
                Error = Root == null ? "맵 씬에 RaceStageRoot가 없어요: " + stage.sceneName : "RaceStageRoot의 보트·카메라·입력 참조가 비어 있어요.";
                Debug.LogWarning("[RiverStage] " + Error, this);
                Root = null;
                IsLoading = false; cancelled = false;
                UnloadScene();
                yield break;
            }
            for (int team = 0; team < 2; team++) { Boats[team] = Root.Boat(team); Cameras[team] = Root.Follow(team); }
            if (Root.Race != null) Root.Race.Hold();
            IsLoading = false;
            IsLoaded = true;
            Loaded?.Invoke();
        }

        /// <summary>The most recently added loaded scene with this name; a stage that is still unloading never wins.</summary>
        private static Scene NewestLoadedScene(string name)
        {
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var candidate = SceneManager.GetSceneAt(i);
                if (candidate.isLoaded && candidate.name == name) return candidate;
            }
            return SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        }

        private void HideHomeCamera()
        {
            // The stage camera carries the AudioListener; the UI camera steps aside so only one listener is active.
            // Camera.main is ambiguous while a previous stage is still unloading, so the home camera is an explicit reference.
            var home = homeCamera;
            if (!home)
                foreach (var candidate in Camera.allCameras)
                    if (candidate.gameObject.scene == homeScene) { home = candidate; break; }
            if (home && home.gameObject.scene == homeScene)
            {
                hiddenCamera = home;
                hiddenListener = home.GetComponent<AudioListener>();
                if (hiddenListener) hiddenListener.enabled = false;
                hiddenCamera.gameObject.SetActive(false);
            }
        }

        private void RestoreHomeCamera()
        {
            if (!hiddenCamera) return;
            hiddenCamera.gameObject.SetActive(true);
            if (hiddenListener) hiddenListener.enabled = true;
            hiddenCamera = null; hiddenListener = null;
        }

        /// <summary>Left half = team 1, right half = team 2; false shows team 1 full screen (result).</summary>
        public void SetSplit(bool split)
        {
            if (Root == null || Root.View == null) return;
            Root.View.SetView(split ? RaceViewMode.Split : RaceViewMode.Team1);
        }

        public void ResetBoats()
        {
            foreach (var boat in Boats) if (boat) boat.Restart();
            foreach (var cam in Cameras) if (cam) cam.Snap();
        }

        public void Unload()
        {
            if (!IsLoaded && !IsLoading) return;
            bool wasLoading = IsLoading;
            // Scene unloading is asynchronous. Release capture and input before returning to a tutorial/menu.
            if (Root != null)
            {
                if (Root.Race != null) Root.Race.Abort();
                Root.SetDebugOverlay(false);
                if (Root.Router != null) Root.Router.MotionSourceComponent = null;
                if (Root.Feed != null) Root.Feed.enabled = false;
                if (Root.CameraSource != null) Root.CameraSource.enabled = false;
                if (Root.KeyboardSource != null) Root.KeyboardSource.enabled = false;
            }
            loadVersion++;
            IsLoaded = false;
            // A load in flight finishes on its own and unloads the scene it brought in (see Load); IsLoading stays true until then.
            if (wasLoading) { cancelled = true; RestoreHomeCamera(); Root = null; Unloaded?.Invoke(); return; }
            IsLoading = false;
            Root = null;
            for (int i = 0; i < 2; i++) { Boats[i] = null; Cameras[i] = null; }
            UnloadScene();
            Unloaded?.Invoke();
        }

        private void UnloadScene()
        {
            RestoreHomeCamera();
            // While Play stops, Unity already tears the scenes down: do not touch them.
            if (homeScene.IsValid() && homeScene.isLoaded) SceneManager.SetActiveScene(homeScene);
            if (scene.IsValid() && scene.isLoaded && SceneManager.sceneCount > 1) unloading = SceneManager.UnloadSceneAsync(scene);
            scene = default;
        }

        private void OnDestroy()
        {
            if (!IsLoaded && !IsLoading) return;
            IsLoaded = false; IsLoading = false; Root = null;
        }
    }
}
