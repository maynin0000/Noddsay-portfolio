using System;
using Noddsay.EnvironmentSandbox;
using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// The crocodile obstacle of a stage: one shared model, two independent team challenges.
    /// A team raft that reaches the crocodile is held still by its own boat (<see cref="KeyboardRowingBoat.SetCrocodileHeld"/>);
    /// both seats then get individual CrocClap requests through the stage <see cref="VisionInputRouter"/> and their accepted
    /// claps add up (<see cref="CrocodileChallenge"/>). An escaped raft rows through the crocodile while the other team still
    /// has to face it; the model surfaces while a team that has not escaped yet is near or held and submerges otherwise.
    /// Everything about rafts and physics stays in the boat; this component only decides and asks.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrocodileEncounter : MonoBehaviour
    {
        [SerializeField, Tooltip("Stage context: boats, router, passage and race session. Wired by the stage promotion tool.")]
        private RaceStageRoot stage;
        [SerializeField] private CrocodilePresenter presenter;
        [SerializeField, Tooltip("Solid body of the crocodile. Rafts that have not escaped yet collide with it; escaped rafts pass through.")]
        private Collider obstacle;
        [Header("Course")]
        [SerializeField, Min(0f), Tooltip("Travelled course distance where the crocodile waits (set by the stage placement tool).")]
        private float routeDistance;
        [SerializeField, Min(1f), Tooltip("A raft this far before the crocodile makes it surface.")] private float revealDistance = 18f;
        [SerializeField, Min(.1f), Tooltip("Route or hull distance to the crocodile that counts as caught.")] private float captureClearance = 4f;
        [Header("Escape")]
        [SerializeField, Min(1), Tooltip("Accepted CrocClap motions of a team (both seats combined) needed to escape.")] private int requiredClaps = 3;
        [SerializeField, Min(.5f), Tooltip("windowMs of each CrocClap request; the camera module adds its own grace.")] private float clapWindowSeconds = 4f;
        [SerializeField, Min(0f), Tooltip("Pause before a seat is asked again after an expired or refused request.")] private float retryDelaySeconds = .5f;
        [SerializeField, Min(0f), Tooltip("Duration of transient encounter notices; the held instructions stay until release.")] private float noticeSeconds = 2f;

        private readonly CrocodileChallenge challenge = new CrocodileChallenge(1);
        private readonly float[,] retryAt = new float[CrocodileChallenge.TeamCount, CrocodileChallenge.SeatsPerTeam];
        private readonly int[] holds = new int[CrocodileChallenge.TeamCount], escapes = new int[CrocodileChallenge.TeamCount];
        private readonly bool[] passThrough = new bool[CrocodileChallenge.TeamCount];
        private readonly Collider[][] boatColliders = new Collider[CrocodileChallenge.TeamCount][];
        private readonly Action<string, int>[] respawnHandlers = new Action<string, int>[CrocodileChallenge.TeamCount];
        private readonly Action[] restartHandlers = new Action[CrocodileChallenge.TeamCount];
        private readonly KeyboardRowingBoat[] subscribedBoats = new KeyboardRowingBoat[CrocodileChallenge.TeamCount];
        private readonly MotionCode[] clapCodes = { MotionCode.CrocClap };
        private VisionInputRouter subscribedRouter;
        private bool engaged;

        public float RouteDistance => routeDistance;
        public int Required => challenge.Required;
        public float NoticeSeconds => noticeSeconds;
        public CrocodileTeamState State(int team) => challenge.State(team);
        public int Claps(int team) => challenge.Claps(team);
        public int PendingRequest(int team, int seat) => challenge.Request(team, seat);
        /// <summary>How often a team was caught / escaped since its last boat restart (HUD, tests).</summary>
        public int HoldCount(int team) => team >= 0 && team < holds.Length ? holds[team] : 0;
        public int EscapeCount(int team) => team >= 0 && team < escapes.Length ? escapes[team] : 0;
        public bool IsSurfaced => presenter != null && presenter.IsSurfaced;
        /// <summary>The state or clap count of a team changed; the HUD rebuilds its text here instead of polling.</summary>
        public event Action<int> TeamChanged;
        /// <summary>Short transient HUD notices: team index and text (caught, escaped).</summary>
        public event Action<int, string> Notice;

        private VisionInputRouter Router => stage != null ? stage.Router : null;
        private RaceSession Race => stage != null ? stage.Race : null;

        private void Awake()
        {
            if (presenter == null) presenter = GetComponent<CrocodilePresenter>();
            if (obstacle == null) obstacle = GetComponent<Collider>();
            challenge.Required = requiredClaps;
        }

        private void OnEnable()
        {
            // Delegates are not restored by Editor hot reload; Awake is not called again in that path.
            for (int team = 0; team < respawnHandlers.Length; team++)
            {
                int t = team;
                if (respawnHandlers[team] == null) respawnHandlers[team] = (reason, checkpoint) => OnRespawned(t);
                if (restartHandlers[team] == null) restartHandlers[team] = () => OnRestarted(t);
            }
            challenge.Required = requiredClaps;
            Subscribe();
        }

        private void OnDisable()
        {
            ResetAll();
            Unsubscribe();
        }

        private void Subscribe()
        {
            Unsubscribe();
            subscribedRouter = Router;
            if (subscribedRouter != null) { subscribedRouter.GestureReceived += OnGesture; subscribedRouter.RequestExpired += OnRequestExpired; }
            for (int team = 0; team < CrocodileChallenge.TeamCount; team++)
            {
                var boat = stage != null ? stage.Boat(team) : null;
                subscribedBoats[team] = boat;
                if (boat != null) { boat.Respawned += respawnHandlers[team]; boat.Restarted += restartHandlers[team]; }
            }
        }

        private void Unsubscribe()
        {
            if (subscribedRouter != null) { subscribedRouter.GestureReceived -= OnGesture; subscribedRouter.RequestExpired -= OnRequestExpired; }
            subscribedRouter = null;
            for (int team = 0; team < CrocodileChallenge.TeamCount; team++)
            {
                var boat = subscribedBoats[team];
                if (boat != null) { boat.Respawned -= respawnHandlers[team]; boat.Restarted -= restartHandlers[team]; }
                subscribedBoats[team] = null;
            }
        }

        private void Update()
        {
            var race = Race;
            if (race == null || !race.IsRacing)
            {
                if (engaged) ResetAll(); // countdown, finish, abort: nothing stays held or surfaced
                return;
            }
            if (subscribedRouter != Router) Subscribe(); // stage wired after enable (editor playtest)
            bool wantSurfaced = false;
            for (int team = 0; team < CrocodileChallenge.TeamCount; team++)
            {
                var boat = stage.Boat(team);
                if (boat == null) continue;
                switch (challenge.State(team))
                {
                    case CrocodileTeamState.Idle:
                        if (boat.HasFinished) continue;
                        float ahead = routeDistance - TropicalRiverCourse.Project(boat.Body.position).Distance;
                        if (ahead > revealDistance || ahead < -captureClearance) continue;
                        wantSurfaced = true;
                        if (presenter.IsSurfaced && CanCapture(team, boat) && (ahead <= captureClearance || HullGap(boat) <= captureClearance)) Hold(team, boat);
                        break;
                    case CrocodileTeamState.Held:
                        wantSurfaced = true;
                        EnsureRequests(team);
                        break;
                }
            }
            if (wantSurfaced) presenter.Surface(); else presenter.Submerge();
            engaged |= wantSurfaced;
        }

        private bool CanCapture(int team, KeyboardRowingBoat boat)
        {
            var passage = stage.Passage;
            // A raft on wings flies over the crocodile (and through its body, KeyboardRowingBoat.UpdateWingsPassThrough).
            return boat.IsAfloat && !boat.IsAirborne && !boat.IsWingsGranted && !boat.IsEscapeHeld && !boat.IsCrocodileHeld && (passage == null || !passage.IsPassing(team));
        }

        private float HullGap(KeyboardRowingBoat boat)
        {
            if (obstacle == null) return float.PositiveInfinity;
            Vector3 hull = boat.Body.position;
            return Vector3.ProjectOnPlane(obstacle.ClosestPoint(hull) - hull, Vector3.up).magnitude;
        }

        private void Hold(int team, KeyboardRowingBoat boat)
        {
            if (!challenge.Hold(team)) return;
            boat.SetCrocodileHeld(true);
            GameplayLogRecorder.Touch(boat,transform,"OBSTACLE","crocodile");
            SetPassThrough(team, false);
            holds[team]++;
            for (int seat = 0; seat < CrocodileChallenge.SeatsPerTeam; seat++) retryAt[team, seat] = 0f;
            EnsureRequests(team);
            TeamChanged?.Invoke(team);
            Notice?.Invoke(team, "악어에게 잡혔어요! 둘 다 악어 박수!");
        }

        /// <summary>Asks every seat of a held team that has no live request for one CrocClap (one motion per request).</summary>
        private void EnsureRequests(int team)
        {
            var router = Router;
            if (router == null || !router.HasSource || router.Round != RoundState.Start) return;
            for (int seat = 0; seat < CrocodileChallenge.SeatsPerTeam; seat++)
            {
                int pending = challenge.Request(team, seat);
                // A source or round change drops requests without a callback: forget ours and ask again.
                if (pending > 0 && !router.IsRequestPending(pending)) { challenge.ClearRequest(team, seat); retryAt[team, seat] = Time.time + retryDelaySeconds; }
                if (!challenge.NeedsRequest(team, seat) || Time.time < retryAt[team, seat]) continue;
                int id = router.AllocateRequestId();
                bool accepted = router.Request(new MotionRequest
                {
                    requestId = id, playerSlot = CrocodileChallenge.SeatSlot(team, seat), team = (Team)team,
                    motionCodes = clapCodes, windowMs = Mathf.RoundToInt(clapWindowSeconds * 1000f)
                });
                if (accepted) challenge.SetRequest(team, seat, id);
                else retryAt[team, seat] = Time.time + retryDelaySeconds;
            }
        }

        private void OnGesture(GestureEvent e)
        {
            if (e == null) return;
            int team = challenge.Accept(e.requestId, e.motionCode, e.playerSlot);
            if (team < 0) return; // not ours, wrong seat, duplicate or stale: never counts
            if (challenge.IsComplete(team)) Release(team);
            else { EnsureRequests(team); TeamChanged?.Invoke(team); }
        }

        private void OnRequestExpired(int requestId)
        {
            if (challenge.Expire(requestId, out int team, out int seat)) retryAt[team, seat] = Time.time + retryDelaySeconds;
        }

        private void Release(int team)
        {
            CancelRequests(team);
            if (!challenge.Release(team)) return;
            var boat = stage.Boat(team);
            if (boat != null) boat.SetCrocodileHeld(false);
            SetPassThrough(team, true);
            escapes[team]++;
            TeamChanged?.Invoke(team);
            Notice?.Invoke(team, "탈출 성공! 다시 노를 저어요");
        }

        private void CancelRequests(int team)
        {
            var router = Router;
            for (int seat = 0; seat < CrocodileChallenge.SeatsPerTeam; seat++)
            {
                int id = challenge.ClearRequest(team, seat);
                if (id > 0 && router != null) router.Cancel(id);
            }
        }

        /// <summary>A held raft that a respawn moved is out of the jaws; it is caught again if it is still near. An escaped team stays escaped.</summary>
        private void OnRespawned(int team)
        {
            if (challenge.State(team) != CrocodileTeamState.Held) return;
            ResetTeam(team, stage != null ? stage.Boat(team) : null);
            TeamChanged?.Invoke(team);
        }

        private void OnRestarted(int team)
        {
            ResetTeam(team, stage != null ? stage.Boat(team) : null);
            holds[team] = escapes[team] = 0;
            for (int seat = 0; seat < CrocodileChallenge.SeatsPerTeam; seat++) retryAt[team, seat] = 0f;
            TeamChanged?.Invoke(team);
        }

        private void ResetTeam(int team, KeyboardRowingBoat boat)
        {
            CancelRequests(team);
            if (boat != null && challenge.State(team) == CrocodileTeamState.Held) boat.SetCrocodileHeld(false);
            challenge.Reset(team);
            SetPassThrough(team, false);
        }

        private void ResetAll()
        {
            for (int team = 0; team < CrocodileChallenge.TeamCount; team++)
            {
                bool changed = challenge.State(team) != CrocodileTeamState.Idle;
                ResetTeam(team, stage != null ? stage.Boat(team) : null);
                if (changed) TeamChanged?.Invoke(team);
            }
            if (presenter != null) presenter.ApplyHidden();
            engaged = false;
        }

        /// <summary>An escaped raft rows through the shared body; a raft that still has to face it collides normally.</summary>
        private void SetPassThrough(int team, bool ignore)
        {
            if (obstacle == null || passThrough[team] == ignore) return;
            var boat = stage != null ? stage.Boat(team) : null;
            if (boat == null) return;
            if (boatColliders[team] == null) boatColliders[team] = boat.GetComponentsInChildren<Collider>(true);
            foreach (var collider in boatColliders[team])
                if (collider != null) Physics.IgnoreCollision(collider, obstacle, ignore);
            passThrough[team] = ignore;
        }
    }
}
