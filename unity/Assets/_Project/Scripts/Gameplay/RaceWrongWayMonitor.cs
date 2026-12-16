using Noddsay.EnvironmentSandbox;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>Debounced observation only. Never changes the boat, input, or progress.</summary>
    public sealed class WrongWayTracker
    {
        private readonly RaceWrongWaySettings settings;
        private float accumulating, recovering;
        public bool Active { get; private set; }
        public WrongWayTracker(RaceWrongWaySettings settings) => this.settings = settings;
        public void Reset() { accumulating = recovering = 0; Active = false; }
        public void Tick(bool racing, bool recentReverseThrust, float alongCourseVelocity, float alignment, float delta)
        {
            if (!racing || !settings) { Reset(); return; }
            bool reverse = recentReverseThrust && alongCourseVelocity <= -settings.minimumReverseSpeed
                && alignment <= -settings.minimumAlignment;
            if (reverse)
            {
                recovering = 0; accumulating += Mathf.Max(0, delta);
                if (accumulating >= settings.activationSeconds) Active = true;
            }
            else
            {
                accumulating = 0; recovering += Mathf.Max(0, delta);
                if (recovering >= settings.recoverySeconds) Active = false;
            }
        }
    }

    public sealed class RaceWrongWayMonitor : MonoBehaviour
    {
        public RaceWrongWaySettings settings;
        private RaceStageRoot stage;
        private bool listening;
        private readonly float[] lastStroke = { float.NegativeInfinity, float.NegativeInfinity };
        private readonly bool[] reverseThrust = new bool[2];
        private readonly WrongWayTracker[] trackers = new WrongWayTracker[2];
        public bool IsWrongWay(int team) => team >= 0 && team < trackers.Length && trackers[team] != null && trackers[team].Active;
        public void Bind(RaceStageRoot root) { Detach(); stage = root; Reset(); if (isActiveAndEnabled) Attach(); }
        private void OnEnable() { Reset(); Attach(); }
        private void OnDisable() { Detach(); Reset(); }
        private void Reset()
        {
            for (int t = 0; t < trackers.Length; t++) { trackers[t] = new WrongWayTracker(settings); lastStroke[t] = float.NegativeInfinity; reverseThrust[t] = false; }
        }
        private void Attach()
        {
            if (listening || !stage) return;
            for (int t = 0; t < stage.TeamCount; t++) if (stage.Boat(t)) stage.Boat(t).StrokeAccepted += OnStroke;
            listening = true;
        }
        private void Detach()
        {
            if (listening && stage) for (int t = 0; t < stage.TeamCount; t++) if (stage.Boat(t)) stage.Boat(t).StrokeAccepted -= OnStroke;
            listening = false;
        }
        private static Vector3 CourseForward(KeyboardRowingBoat boat) => Vector3.ProjectOnPlane(
            boat.CourseForward, Vector3.up).normalized;
        private void OnStroke(KeyboardRowingBoat boat, KeyboardRowingBoat.OarSide side, KeyboardRowingBoat.StrokeDirection direction)
        {
            if (!stage || !settings) return;
            for (int t = 0; t < stage.TeamCount; t++) if (stage.Boat(t) == boat)
            {
                lastStroke[t] = Time.time;
                var thrust = Vector3.ProjectOnPlane(boat.transform.forward, Vector3.up).normalized
                    * (direction == KeyboardRowingBoat.StrokeDirection.Forward ? 1 : -1);
                reverseThrust[t] = Vector3.Dot(thrust, CourseForward(boat)) <= -settings.minimumAlignment;
            }
        }
        private void Update()
        {
            for (int t = 0; t < trackers.Length; t++)
            {
                if (trackers[t] == null) trackers[t] = new WrongWayTracker(settings);
                var boat = stage ? stage.Boat(t) : null;
                if (!stage || !stage.Race || !boat || !settings) { trackers[t].Reset(); continue; }
                var velocity = Vector3.ProjectOnPlane(boat.CourseVelocity, Vector3.up);
                var forward = CourseForward(boat);
                trackers[t].Tick(stage.Race.IsRacing && stage.Race.FinishTime(t) < 0,
                    reverseThrust[t] && Time.time - lastStroke[t] <= settings.strokeMemorySeconds,
                    Vector3.Dot(velocity, forward), velocity.sqrMagnitude > .0001f ? Vector3.Dot(velocity.normalized, forward) : 0,
                    Time.deltaTime);
            }
        }
    }
}
