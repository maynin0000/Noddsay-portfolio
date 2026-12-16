using UnityEngine;

namespace Noddsay.Gameplay
{
    public enum RaceIntroPhase { Inactive, WaitingForRecognition, Orbiting, Splitting, Ready,
        ClosingIn, Team1Greeting, MovingToTeam2, Team2Greeting, PullingBack }

    /// <summary>
    /// Temporary owner of the stage's authored cameras. Readiness comes from the UI/input flow;
    /// this component only composes shots and hands the cameras back to their chase controllers.
    /// No scene names, world coordinates, input source or race clock belong here.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RaceIntroDirector : MonoBehaviour
    {
        public RaceIntroPhase Phase { get; private set; }
        public float DockProgress { get; private set; }
        public bool IsReady => Phase == RaceIntroPhase.Ready;

        private RaceStageRoot stage;
        private RaceIntroSettings settings;
        private float elapsed;
        private RaceViewMode previousView;
        private readonly Camera[] lenses = new Camera[2];
        private readonly BoatFollowCamera[] follows = new BoatFollowCamera[2];
        private readonly Pose[] chase = new Pose[2];
        private readonly float[] chaseFov = new float[2];
        private readonly bool[] followEnabled = new bool[2];
        private Pose rear;
        private Pose introWide, team1Close, team2Close;
        private RaftCrew[] crews;

        public void Begin(RaceStageRoot context, RaceIntroSettings profile)
        {
            Release();
            if (!context || !context.IsComplete || !profile) return;
            stage = context; settings = profile; previousView = stage.View.View;
            crews = new[] { stage.Boat(0).GetComponent<RaftCrew>(), stage.Boat(1).GetComponent<RaftCrew>() };
            for (int team = 0; team < lenses.Length; team++)
            {
                lenses[team] = stage.Camera(team);
                follows[team] = stage.Follow(team);
                followEnabled[team] = follows[team].enabled;
                follows[team].Snap();
                chase[team] = new Pose(lenses[team].transform.position, lenses[team].transform.rotation);
                chaseFov[team] = lenses[team].fieldOfView;
                follows[team].enabled = false;
            }
            ResetRecognition();
        }

        public void Tick(bool recognized, float deltaTime)
        {
            if (!stage || !settings || Phase == RaceIntroPhase.Inactive) return;
            if (!recognized)
            {
                if (Phase != RaceIntroPhase.WaitingForRecognition) ResetRecognition();
                ApplyOrbit(0);
                return;
            }
            if (Phase == RaceIntroPhase.WaitingForRecognition)
            {
                introWide = new Pose(lenses[0].transform.position, lenses[0].transform.rotation);
                team1Close = CloseShot(0); team2Close = CloseShot(1);
                Phase = RaceIntroPhase.ClosingIn; elapsed = 0;
            }
            if (Phase == RaceIntroPhase.ClosingIn || Phase == RaceIntroPhase.Team1Greeting || Phase == RaceIntroPhase.MovingToTeam2
                || Phase == RaceIntroPhase.Team2Greeting || Phase == RaceIntroPhase.PullingBack)
            {
                TickGreetings(Mathf.Max(0, deltaTime));
                return;
            }
            if (Phase == RaceIntroPhase.Orbiting)
            {
                elapsed += Mathf.Max(0, deltaTime);
                float raw = Mathf.Clamp01(elapsed / Mathf.Max(.01f, settings.orbitSeconds));
                DockProgress = Ease(settings.orbitEase, raw);
                ApplyOrbit(DockProgress);
                if (raw < 1) return;
                rear = new Pose(lenses[0].transform.position, lenses[0].transform.rotation);
                stage.View.SetView(RaceViewMode.Split);
                Phase = RaceIntroPhase.Splitting; elapsed = 0;
                ApplySplit(0);
                return;
            }
            if (Phase == RaceIntroPhase.Splitting)
            {
                elapsed += Mathf.Max(0, deltaTime);
                float raw = Mathf.Clamp01(elapsed / Mathf.Max(.01f, settings.splitSeconds));
                ApplySplit(Ease(settings.splitEase, raw));
                if (raw < 1) return;
                Phase = RaceIntroPhase.Ready;
                // Both halves are already at the chase pose; returning ownership has no jump.
                RestoreFollows();
            }
        }

        private static float Ease(AnimationCurve curve, float t) =>
            t >= 1 ? 1 : t <= 0 ? 0 : Mathf.Clamp01(curve.Evaluate(t));

        private void ResetRecognition()
        {
            SetGreeting(-1);
            Phase = RaceIntroPhase.WaitingForRecognition; elapsed = DockProgress = 0;
            foreach (var follow in follows) if (follow) follow.enabled = false;
            foreach (var lens in lenses) if (lens) lens.ResetProjectionMatrix();
            stage.View.SetView(RaceViewMode.Team1);
            ApplyOrbit(0);
        }

        private Pose CloseShot(int team)
        {
            var boat = stage.Boat(team).transform;
            Vector3 face = boat.position + boat.up * settings.aimHeight;
            var crew = crews[team];
            if (crew && crew.Seat(0) && crew.Seat(1)) face = (crew.Seat(0).FaceFocus + crew.Seat(1).FaceFocus) * .5f;
            Vector3 forward = Vector3.ProjectOnPlane(boat.forward, Vector3.up).normalized;
            // A front shot, level with the faces. Lane positions and headings come from the actual boats.
            float halfFov = settings.closeFieldOfView * Mathf.Deg2Rad * .5f;
            float halfHorizontal = Mathf.Atan(Mathf.Tan(halfFov) * lenses[0].aspect);
            float span = crew && crew.Seat(0) && crew.Seat(1) ? Vector3.Distance(crew.Seat(0).FaceFocus, crew.Seat(1).FaceFocus) * .5f + 1.1f : 2f;
            float distance = Mathf.Max(settings.closeDistance, span / Mathf.Sin(Mathf.Min(halfFov, halfHorizontal)));
            Vector3 position = boat.position + forward * distance + Vector3.up * settings.closeHeight;
            return new Pose(position, Quaternion.LookRotation(face-position, Vector3.up));
        }

        private void TickGreetings(float deltaTime)
        {
            elapsed += deltaTime;
            float duration = Phase == RaceIntroPhase.ClosingIn ? settings.closeInSeconds
                : Phase == RaceIntroPhase.MovingToTeam2 ? settings.teamMoveSeconds
                : Phase == RaceIntroPhase.PullingBack ? settings.pullBackSeconds : settings.greetingSeconds;
            float raw = Mathf.Clamp01(elapsed / Mathf.Max(.01f, duration));
            float t = Mathf.SmoothStep(0, 1, raw);
            SetGreeting(Phase == RaceIntroPhase.Team1Greeting ? 0 : Phase == RaceIntroPhase.Team2Greeting ? 1 : -1);
            switch (Phase)
            {
                case RaceIntroPhase.ClosingIn: ApplyShot(introWide, team1Close, t, settings.fieldOfView, settings.closeFieldOfView); break;
                case RaceIntroPhase.Team1Greeting: ApplyShot(team1Close, team1Close, 1, settings.closeFieldOfView, settings.closeFieldOfView); break;
                case RaceIntroPhase.MovingToTeam2: ApplyShot(team1Close, team2Close, t, settings.closeFieldOfView, settings.closeFieldOfView); break;
                case RaceIntroPhase.Team2Greeting: ApplyShot(team2Close, team2Close, 1, settings.closeFieldOfView, settings.closeFieldOfView); break;
                case RaceIntroPhase.PullingBack: ApplyShot(team2Close, introWide, t, settings.closeFieldOfView, settings.fieldOfView); break;
            }
            if (raw < 1) return;
            Phase = Phase == RaceIntroPhase.ClosingIn ? RaceIntroPhase.Team1Greeting
                : Phase == RaceIntroPhase.Team1Greeting ? RaceIntroPhase.MovingToTeam2
                : Phase == RaceIntroPhase.MovingToTeam2 ? RaceIntroPhase.Team2Greeting
                : Phase == RaceIntroPhase.Team2Greeting ? RaceIntroPhase.PullingBack : RaceIntroPhase.Orbiting;
            elapsed = 0;
            if (Phase == RaceIntroPhase.Orbiting) SetGreeting(-1);
        }

        private void ApplyShot(Pose from, Pose to, float t, float fromFov, float toFov)
        {
            lenses[0].transform.SetPositionAndRotation(Vector3.Lerp(from.position, to.position, t), Quaternion.Slerp(from.rotation, to.rotation, t));
            lenses[0].fieldOfView = Mathf.Lerp(fromFov, toFov, t);
        }

        private void SetGreeting(int focusTeam)
        {
            if (crews == null) return;
            for (int team = 0; team < crews.Length; team++)
                for (int seat = 0; seat < 2; seat++)
                    if (crews[team] && crews[team].Seat(seat)) crews[team].Seat(seat).SetIntroGreeting(team == focusTeam);
        }

        private void ApplyOrbit(float t)
        {
            Vector3 centre = (stage.Boat(0).transform.position + stage.Boat(1).transform.position) * .5f;
            Vector3 forward = Vector3.ProjectOnPlane(stage.Boat(0).transform.forward + stage.Boat(1).transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .001f) forward = stage.Boat(0).transform.forward;
            Quaternion heading = Quaternion.LookRotation(forward, Vector3.up);
            float radius = Vector3.Distance(stage.Boat(0).transform.position, stage.Boat(1).transform.position) * .5f + settings.framingPadding;
            // Fit the complete group even when another map has wider lanes or a narrower display.
            float vertical = settings.fieldOfView * Mathf.Deg2Rad * .5f;
            float horizontal = Mathf.Atan(Mathf.Tan(vertical) * lenses[0].aspect);
            float fit = radius / Mathf.Sin(Mathf.Min(vertical, horizontal));
            float distance = Mathf.Max(fit, Mathf.Lerp(settings.frontDistance, settings.rearDistance, t));
            Vector3 offset = Quaternion.Euler(0, Mathf.Lerp(settings.frontYaw, 0, t), 0) * Vector3.back * distance;
            offset.y = Mathf.Lerp(settings.frontHeight, settings.rearHeight, t);
            Vector3 position = centre + heading * offset;
            lenses[0].transform.SetPositionAndRotation(position, Quaternion.LookRotation(centre + Vector3.up * settings.aimHeight - position, Vector3.up));
            lenses[0].fieldOfView = settings.fieldOfView;
        }

        private void ApplySplit(float t)
        {
            for (int team = 0; team < lenses.Length; team++)
            {
                var lens = lenses[team];
                lens.transform.SetPositionAndRotation(Vector3.Lerp(rear.position, chase[team].position, t), Quaternion.Slerp(rear.rotation, chase[team].rotation, t));
                lens.fieldOfView = Mathf.Lerp(settings.fieldOfView, chaseFov[team], t);
                // Off-axis frusta initially reproduce the two halves of the SAME full-screen shot.
                // Their centres then converge on each team's normal symmetric chase projection.
                var projection = Matrix4x4.Perspective(lens.fieldOfView, lens.aspect, lens.nearClipPlane, lens.farClipPlane);
                projection.m02 = (team == 0 ? -1f : 1f) * (1 - t);
                lens.projectionMatrix = projection;
            }
        }

        private void RestoreFollows()
        {
            for (int team = 0; team < lenses.Length; team++)
            {
                if (lenses[team]) { lenses[team].ResetProjectionMatrix(); lenses[team].fieldOfView = chaseFov[team]; }
                if (follows[team]) follows[team].enabled = followEnabled[team];
            }
        }

        /// <summary>Called on navigation, unload, disable and destruction; also safe before Begin.</summary>
        public void Release()
        {
            if (Phase == RaceIntroPhase.Inactive) return;
            SetGreeting(-1);
            RestoreFollows();
            if (stage && stage.View) stage.View.SetView(previousView);
            for (int team = 0; team < follows.Length; team++) if (follows[team]) follows[team].Snap();
            Phase = RaceIntroPhase.Inactive; DockProgress = elapsed = 0;
            stage = null; settings = null;
            crews = null;
        }

        private void OnDisable() => Release();
        private void OnDestroy() => Release();
    }
}
