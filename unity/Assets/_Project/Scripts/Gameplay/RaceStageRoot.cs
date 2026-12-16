using Noddsay.Motion;
using Noddsay.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// Explicit context of a race stage scene (Stage01_River …): the two authored team rafts, the two chase
    /// cameras and the single input rig that owns the webcam. A loader (RiverStage) connects to this root only;
    /// nothing is found by object name, child order or "first boat in the scene".
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RaceStageRoot : MonoBehaviour
    {
        [Header("Teams (0 = 1팀 1P·2P, 1 = 2팀 3P·4P)")]
        [SerializeField] private KeyboardRowingBoat[] boats = new KeyboardRowingBoat[VisionPlayerState.TeamCount];
        [SerializeField] private BoatFollowCamera[] cameras = new BoatFollowCamera[VisionPlayerState.TeamCount];
        [Header("Input rig (one webcam owner)")]
        [SerializeField] private VisionInputRouter router;
        [SerializeField] private VisionTeamBoatDriver driver;
        [SerializeField] private VisionLowLogPassage passage;
        [SerializeField] private VisionCameraFeed feed;
        [SerializeField] private VisionRaceView view;
        [SerializeField, Tooltip("IMGUI check overlay for stand-alone stage play; the product HUD turns it off.")]
        private VisionInputHud debugOverlay;
        [SerializeField, Tooltip("Keyboard FakeMotionSource (development input through the same router path).")]
        private FakeMotionSource keyboardSource;
        [SerializeField, Tooltip("Real webcam module. May be absent on machines without the camera module.")]
        private CameraMotionSource cameraSource;
        [SerializeField] private RaceSession race;
        [SerializeField, Tooltip("Crocodile obstacle of this stage (optional; a stage may have none).")]
        private CrocodileEncounter crocodile;
        [SerializeField, Tooltip("Item use, effects and the lightning defence of this stage (same object as the race session).")]
        private RaceItemEffects items;

        public VisionInputRouter Router => router;
        public VisionTeamBoatDriver Driver => driver;
        public VisionLowLogPassage Passage => passage;
        public VisionCameraFeed Feed => feed;
        public VisionRaceView View => view;
        public RaceSession Race => race;
        public CrocodileEncounter Crocodile => crocodile;
        public RaceItemEffects Items => items;
        public FakeMotionSource KeyboardSource => keyboardSource;
        public CameraMotionSource CameraSource => cameraSource;
        public int TeamCount => VisionPlayerState.TeamCount;

        public KeyboardRowingBoat Boat(int team) => team >= 0 && team < boats.Length ? boats[team] : null;
        public BoatFollowCamera Follow(int team) => team >= 0 && team < cameras.Length ? cameras[team] : null;
        public Camera Camera(int team) { var follow = Follow(team); return follow ? follow.GetComponent<Camera>() : null; }
        public ItemInventory Inventory(int team) { var boat = Boat(team); return boat ? boat.GetComponent<ItemInventory>() : null; }
        public AudioListener Listener { get { var camera = Camera(0); return camera ? camera.GetComponent<AudioListener>() : null; } }

        /// <summary>True when every reference a race needs is assigned.</summary>
        public bool IsComplete
        {
            get
            {
                if (router == null || driver == null || view == null || race == null) return false;
                for (int team = 0; team < VisionPlayerState.TeamCount; team++)
                    if (Boat(team) == null || Follow(team) == null) return false;
                return Boat(0) != Boat(1) && Follow(0) != Follow(1);
            }
        }

        /// <summary>Whether the keyboard source may drive a product session: editor or development builds only.</summary>
        public static bool KeyboardInputAllowed => Application.isEditor || Debug.isDebugBuild;

        /// <summary>The stage root of an additively loaded scene, or null. Only root objects are inspected.</summary>
        public static RaceStageRoot FindIn(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var context = root.GetComponent<RaceStageRoot>();
                if (context != null) return context;
            }
            return null;
        }

        private void Awake()
        {
            if (race == null) race = GetComponent<RaceSession>();
            if (items == null) items = GetComponent<RaceItemEffects>();
        }

        public void SetDebugOverlay(bool on)
        {
            if (debugOverlay != null) debugOverlay.enabled = on;
        }

        /// <summary>
        /// Binds the router to the webcam module or to the keyboard fake. Returns the mode actually applied:
        /// a release build never switches to keyboard input. Missing input fails closed.
        /// </summary>
        public bool SelectInputSource(bool keyboard)
        {
            if (router == null) return false;
            bool wantKeyboard = keyboard && KeyboardInputAllowed && keyboardSource != null;
            if (!wantKeyboard && cameraSource == null)
            {
                Debug.LogError("[Stage] CameraMotionSource is missing on this stage; input is unavailable.", this);
            }
            if (cameraSource != null) cameraSource.enabled = !wantKeyboard;
            if (keyboardSource != null) keyboardSource.enabled = wantKeyboard;
            router.MotionSourceComponent = wantKeyboard ? (MonoBehaviour)keyboardSource : cameraSource;
            return wantKeyboard;
        }

        public bool IsKeyboardInput => router != null && router.MotionSourceComponent is FakeMotionSource;

        /// <summary>Seats a Humanoid rower prefab on one side of a team raft through the raft's explicit crew seats.</summary>
        public bool SeatCrew(int team, int side, GameObject rowerPrefab)
        {
            var boat = Boat(team);
            var crew = boat != null ? boat.GetComponent<RaftCrew>() : null;
            if (crew == null || rowerPrefab == null) return false;
            try { crew.Select(side, rowerPrefab); return true; }
            catch (System.ArgumentException e) { Debug.LogWarning("[Stage] " + e.Message, boat); return false; }
        }

        /// <summary>Editor wiring helper; runtime code never searches for these.</summary>
        public void Configure(KeyboardRowingBoat[] teamBoats, BoatFollowCamera[] teamCameras, VisionInputRouter inputRouter,
            VisionTeamBoatDriver boatDriver, VisionLowLogPassage logPassage, VisionCameraFeed cameraFeed, VisionRaceView raceView,
            VisionInputHud overlay, FakeMotionSource fake, CameraMotionSource camera, RaceSession session, CrocodileEncounter crocodileObstacle = null,
            RaceItemEffects itemEffects = null)
        {
            boats = teamBoats; cameras = teamCameras; router = inputRouter; driver = boatDriver; passage = logPassage;
            feed = cameraFeed; view = raceView; debugOverlay = overlay; keyboardSource = fake; cameraSource = camera; race = session;
            crocodile = crocodileObstacle;
            items = itemEffects;
        }
    }
}
