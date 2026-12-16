using UnityEngine;

namespace Noddsay.Gameplay
{
    public enum RaceViewMode { Team1, Split, Team2 }

    /// <summary>Single/split view is scene data; setup menus only prepare that data.</summary>
    [DisallowMultipleComponent]
    public sealed class VisionRaceView : MonoBehaviour
    {
        [SerializeField] private Camera team1Camera, team2Camera;
        [SerializeField] private RaceViewMode view = RaceViewMode.Split;
        public RaceViewMode View => view;
        public Camera CameraOf(int team) => team == 0 ? team1Camera : team2Camera;
        public void Configure(Camera first, Camera second, RaceViewMode mode)
        { team1Camera = first; team2Camera = second; SetView(mode); }
        private void OnEnable()
        {
            SetView(view);
            if (!Application.isPlaying) return;
            var driver = GetComponent<VisionTeamBoatDriver>();
            if (driver == null) return;
            for (int team = 0; team < Noddsay.Motion.VisionPlayerState.TeamCount; team++)
            {
                var camera = CameraOf(team);
                var boat = driver.BoatOf(team);
                if (camera == null || boat == null) continue;
                var teamCamera = camera.GetComponent<RaceTeamCamera>();
                if (teamCamera == null) teamCamera = camera.gameObject.AddComponent<RaceTeamCamera>();
                teamCamera.Configure(boat.GetComponent<ItemInventory>());
            }
        }
        private void OnValidate() => SetView(view);
        public void SetView(RaceViewMode mode)
        {
            view = mode;
            if (team1Camera != null)
            {
                team1Camera.enabled = mode != RaceViewMode.Team2;
                team1Camera.rect = mode == RaceViewMode.Split ? new Rect(0, 0, .5f, 1) : new Rect(0, 0, 1, 1);
            }
            if (team2Camera != null)
            {
                team2Camera.enabled = mode != RaceViewMode.Team1;
                team2Camera.rect = mode == RaceViewMode.Split ? new Rect(.5f, 0, .5f, 1) : new Rect(0, 0, 1, 1);
            }
        }
    }
}
