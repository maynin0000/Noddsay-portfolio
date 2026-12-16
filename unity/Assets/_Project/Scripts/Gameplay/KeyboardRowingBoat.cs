using System;
using Noddsay.Core;
using Noddsay.EnvironmentSandbox;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// Two independent paddle strokes driving a buoyant prototype canoe. The canoe floats on the
    /// river's height profile, pitches with the slope, fights the current in the rapids and must
    /// duck (hold S) under low logs. A fall returns it to the last checkpoint it earned; an emergency
    /// escape (E) puts it back on the centreline where it is. Motion recognition later feeds the same
    /// public entry points.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class KeyboardRowingBoat : MonoBehaviour
    {
        private IRowingCourseMotor courseMotor;
        public IRowingCourseMotor CourseMotor => courseMotor ??= GetComponent<IRowingCourseMotor>();
        public Vector3 CourseForward => CourseMotor != null ? CourseMotor.CourseForward : TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(RouteDistance));
        public Vector3 CourseVelocity => CourseMotor != null ? CourseMotor.Velocity : Body.linearVelocity;
        public enum OarSide { Left, Right }
        public enum StrokeDirection { Forward, Backward }
        /// <summary>Timed stuns an item can put on the hull; each source is tracked on its own (see <see cref="ApplyStun"/>).</summary>
        /// <summary>Snowball: the rolling snowball on the Christmas run (ChristmasSnowball) dazes a sled it reaches.</summary>
        public enum StunSource { Siren = 0, LightningArrow = 1, Snowball = 2 }
        private const int ExternalStunSourceCount = 3;

        [Header("Each key press is one stroke (A/D forward, Z/C backward)")]
        [SerializeField, Min(0f), Tooltip("Speed one forward stroke adds. 0.95 → 1.9 on 2026-11-06 (S15P31A206-224): one stroke goes about 2.7x as far, steady rowing about 2x (up to maximumSpeed).")]
        private float strokeSpeed = 1.9f;
        [SerializeField, Min(0f)] private float strokeTurnDegrees = 24f;
        [SerializeField, Min(0.05f)] private float strokeCooldown = 0.22f;
        [SerializeField, Min(0.1f), Tooltip("Top rowing speed. 7.5 → 8 on 2026-11-08 (S15P31A206-226).")] private float maximumSpeed = 8f;
        [SerializeField, Min(0f), Tooltip("Speed one backstroke adds against the heading; it also turns the boat the other way.")]
        private float backstrokeSpeed = 0.7f;
        [SerializeField, Min(0.1f)] private float maximumReverseSpeed = 3f;
        [Header("Water handling")]
        [SerializeField] private float floatingHeight = 0.03f;
        [SerializeField, Min(0f), Tooltip("Forward water drag (per second). 0.55 → 0.35 on 2026-11-08 (S15P31A206-226): with camera strokes every 0.4-0.7 s the old drag balanced the strokes near 5 m/s, short of top speed.")] private float forwardDrag = 0.35f;
        [SerializeField, Min(0f), Tooltip("Constant deceleration on top of the drag, so a coasting boat comes to a full stop instead of creeping forever.")]
        private float restingDeceleration = 0.3f;
        [SerializeField, Min(0f)] private float sidewaysDrag = 4f;
        [SerializeField, Min(0f)] private float turnDrag = 2.5f;
        [SerializeField, Min(1f)] private float buoyancySpring = 35f;
        [SerializeField, Min(0f)] private float buoyancyDamping = 12f;
        [SerializeField, Min(0f), Tooltip("Downward speed kept when the canoe plunges into water after a fall.")]
        private float splashEntrySpeed = 6f;
        [SerializeField, Min(0.2f), Tooltip("A boat that has come to rest out of the water (on a rock beside the plunge pool, say) returns to its checkpoint after this long.")]
        private float strandedRecoverySeconds = 1.2f;
        [Header("Riding up on rocks and rafts (S15P31A206-278)")]
        [SerializeField, Min(0.1f), Tooltip("Cap on the physics push-out of overlapping colliders. Unity's 10 m/s default lifted a raft wedged on a rock or another raft into the air.")]
        private float maximumDepenetrationSpeed = 2f;
        [SerializeField, Min(0f), Tooltip("Sideways speed that slides a raft sitting on a rock or another raft off it, away from the contact.")]
        private float rideSlideSpeed = 2f;
        [SerializeField, Min(0f), Tooltip("Extra downward pull (m/s², on top of gravity) on a raft sitting on a rock or another raft.")]
        private float rideDownPull = 15f;
        [SerializeField, Min(0.5f), Tooltip("A raft still sitting on a rock or another raft after this long goes back to the centreline at its current progress, not to its last checkpoint.")]
        private float rideRecoverySeconds = 2.5f;
        [Header("Bouncing off banks, walls and rocks (no stun since S15P31A206-255: the crew rows again at once)")]
        [SerializeField, Range(0f, 1f), Tooltip("Fraction of the approach speed thrown back along the wall normal.")]
        private float wallBounce = 0.55f;
        [SerializeField, Range(0f, 1f), Tooltip("Fraction of the speed along the wall lost in the scrape.")]
        private float wallFriction = 0.5f;
        [SerializeField, Min(0f), Tooltip("Slower approaches slide along the wall instead of bouncing.")]
        private float wallBounceMinimumSpeed = 0.5f;
        [SerializeField, Min(0f), Tooltip("A bounce pushes the boat off the wall at least this fast (never faster than it arrived), so even a slow bump is visible.")]
        private float wallReboundMinimumSpeed = 2f;
        [SerializeField, Min(0f), Tooltip("Sideways water drag is relaxed for this long after a bounce; otherwise a glancing rebound is damped away before it moves the hull.")]
        private float wallReboundSeconds = 0.9f;
        [SerializeField, Min(0f), Tooltip("Yaw kick at full speed, turning the nose away from the wall.")]
        private float wallHitTurnDegrees = 50f;
        [Header("Ducking under low logs (hold S)")]
        [SerializeField, Range(0f, 1f), Tooltip("Fraction of the speed through the log thrown back upstream when the rowers hit it upright.")]
        private float logBounce = 0.45f;
        [SerializeField, Min(0f), Tooltip("An upright log hit pushes the boat back at least this fast (never faster than it arrived).")]
        private float logReboundMinimumSpeed = 1.5f;
        [SerializeField, Tooltip("Trigger volume for the seated rowers' heads, relative to the hull.")]
        private Vector3 rowerHeadCenter = new Vector3(0f, 1.6f, -0.65f);
        [SerializeField] private Vector3 rowerHeadSize = new Vector3(2.4f, 0.8f, 1.4f);
        [Header("Emergency escape (E) and respawns")]
        [SerializeField, Min(0f), Tooltip("The boat blinks and cannot row for this long after an escape.")]
        private float escapeHoldSeconds = 3f;
        [SerializeField, Min(0f), Tooltip("Standalone fallback: seconds from SOS activation to its next use. Registered races use GameRules.")]
        private float escapeCooldownSeconds = 20f;
        [SerializeField, Min(0f), Tooltip("How far behind its earned progress an escape puts the boat on the centreline.")]
        private float escapeSetback = 4f;
        [Header("Finish run-out")]
        [SerializeField, Min(0f), Tooltip("After the finish plane the hull glides on until its origin is this far beyond it, so a finished boat never parks on the line in front of the other team. Keep it longer than the hull (5.4 m).")]
        private float finishRunOutDistance = 7f;
        [SerializeField, Min(.1f), Tooltip("Slowest glide speed of the run-out; a faster arrival keeps its speed, up to the rowing maximum.")]
        private float finishRunOutSpeed = 3.5f;
        [Header("Paddle visuals")]
        [SerializeField, Min(0.01f), Tooltip("One full stroke: reach to the catch, drive through the water, lift out, swing back to rest.")]
        private float strokeAnimationSeconds = 0.7f;
        [SerializeField, Range(0f, 80f), Tooltip("How far ahead of the rower the blade reaches at the catch, in degrees along the hull.")]
        private float oarCatchSweep = 32f;
        [SerializeField, Range(0f, 80f), Tooltip("How far astern the blade ends the drive.")]
        private float oarFinishSweep = 42f;
        [SerializeField, Range(0f, 45f), Tooltip("How far the blade is pushed down into the water through the drive.")]
        private float oarDriveDip = 15f;
        [SerializeField, Range(0f, 45f), Tooltip("How far the blade is lifted clear of the water on the way back.")]
        private float oarLiftDip = 13f;
        [SerializeField, Range(0f, 90f), Tooltip("Roll of the blade about the shaft while it swings back through the air (feathering).")]
        private float oarFeather = 55f;
        [SerializeField] private Transform leftOar;
        [SerializeField] private Transform rightOar;
        [Header("Input")]
        [SerializeField, Tooltip("Development keyboard (A/D forward, Z/C back, S duck, E escape, R restart). VisionTeamBoatDriver disables it while an IMotionSource is active to avoid duplicate input.")]
        private bool keyboardControl = true;

        /// <summary>
        /// Angles of one oar relative to its rest pose: sweep along the hull (+ towards the bow),
        /// dip of the blade (+ into the water) and feather (roll about the shaft).
        /// </summary>
        public struct OarPose
        {
            public float Sweep, Dip, Feather;
            public OarPose(float sweep, float dip, float feather) { Sweep = sweep; Dip = dip; Feather = feather; }
            public static OarPose Lerp(OarPose a, OarPose b, float t) =>
                new OarPose(Mathf.Lerp(a.Sweep, b.Sweep, t), Mathf.Lerp(a.Dip, b.Dip, t), Mathf.Lerp(a.Feather, b.Feather, t));
        }

        // Fractions of the stroke animation spent on each phase, in order: reach, drive, release; the rest is the recovery.
        private const float ReachEnd = 0.15f, DriveEnd = 0.6f, ReleaseEnd = 0.72f;

        private Rigidbody body;
        private Vector3 startPosition;
        private Quaternion startRotation, leftRest, rightRest;
        private float leftStrokeTime = -100f, rightStrokeTime = -100f;
        /// <summary>Where each oar was when its latest stroke began (the reach blends from there) and where it is now.</summary>
        private OarPose leftOarFrom, rightOarFrom, leftOarPose, rightOarPose;
        /// <summary>Strokes queued for the next physics step per oar: +1 forward, -1 backward.</summary>
        private int pendingLeft, pendingRight;
        private StrokeDirection leftStrokeDirection, rightStrokeDirection;
        /// <summary>Planar velocity written by the last physics step, i.e. the speed a wall is hit with.</summary>
        private Vector3 lastPlanarVelocity;
        private float wallHitImmunityUntil = -100f, wallReboundUntil = -100f;
        private float startedAt = -1f, finishedAt;
        private Vector3 previousPhysicsPosition;
        private float routeDistance;
        private bool leftDucking, rightDucking, keyboardDucking;
        private float stunnedUntil = -100f, obstacleImmunityUntil = -100f, pitch;
        /// <summary>Item stuns (siren, lightning arrow) as independent sources; impact stuns stay in <see cref="stunnedUntil"/>.</summary>
        private readonly TimedStunSources externalStuns = new TimedStunSources(ExternalStunSourceCount);
        private float escapeHoldUntil = -100f, escapeReadyAt = -100f;
        private GameRules emergencyRules;
        /// <summary>How long the boat has sat still out of the water; a fall that misses the pool must not strand it.</summary>
        private float strandedSeconds;
        /// <summary>Where the out-of-water hull was when <see cref="strandedSeconds"/> started counting.</summary>
        private Vector3 strandedAnchor;
        /// <summary>Last time the hull touched a rock or another raft above the water, the planar way off that contact, and how long it has sat there.</summary>
        private float rideContactUntil = -100f, rideSeconds;
        private Vector3 rideAway;
        private Renderer[] blinkRenderers;
        private bool[] previousRenderingOff;
        private bool blinkHidden;
        private RigidbodyConstraints? constraintsBeforeEscape;
        private RigidbodyConstraints? constraintsBeforeCrocodile;
        private const float FinishRunOutBraking = 4f, FinishRunOutSeconds = 5f;
        /// <summary>The finished hull is still gliding past the line; false once it has parked beyond it.</summary>
        private bool finishRunOut;
        /// <summary>Collisions with the other boats are switched off from the finish until the next restart.</summary>
        private bool ghostForBoats;
        /// <summary>Internal gates every 5% of the course that stop shortcuts; the visible respawn checkpoints are coarser.</summary>
        private const int RouteCheckpointCount = 20;

        public Rigidbody Body => body != null ? body : GetComponent<Rigidbody>();
        /// <summary>Whether the development keyboard moves this boat. Turning it off releases a duck the keyboard was holding.</summary>
        public bool KeyboardControl
        {
            get => keyboardControl;
            set
            {
                keyboardControl = value;
                if (value || !keyboardDucking) return;
                keyboardDucking = false;
                SetDucking(OarSide.Left, false);
                SetDucking(OarSide.Right, false);
            }
        }
        public bool KeyboardInput { get => KeyboardControl; set => KeyboardControl = value; }
        public int LeftStrokes { get; private set; }
        public int RightStrokes { get; private set; }
        /// <summary>Backward strokes per rower; they are included in the stroke totals above.</summary>
        public int LeftBackstrokes { get; private set; }
        public int RightBackstrokes { get; private set; }
        /// <summary>Direction of the latest stroke on each side, for the oar and rower animations.</summary>
        public StrokeDirection LeftStrokeDirection => leftStrokeDirection;
        public StrokeDirection RightStrokeDirection => rightStrokeDirection;
        public int WallHits { get; private set; }
        /// <summary>When the hull last bounced off a bank or wall; the HUD flashes and the camera shakes on it.</summary>
        public float LastWallHitTime { get; private set; } = -100f;
        private bool riverFinished;
        public bool HasFinished { get => CourseMotor != null ? CourseMotor.Finished : riverFinished; private set => riverFinished = value; }
        public float Progress => HasFinished ? 1f : (CourseMotor != null ? CourseMotor.Progress : Mathf.Clamp01(routeDistance / TropicalRiverCourse.ApproximateLength));
        public float RouteDistance => CourseMotor != null ? CourseMotor.Distance : routeDistance;
        public int PassedCheckpoints { get; private set; }
        public int CheckpointCount => RouteCheckpointCount;
        public int FallRecoveries { get; private set; }
        /// <summary>Index into <see cref="TropicalRiverCourse.Checkpoints"/> of the last visible checkpoint earned; -1 before the first.</summary>
        public int LastCheckpointIndex { get; private set; } = -1;
        /// <summary>Number of the last earned checkpoint, which is where a fall returns to; 0 means the start.</summary>
        public int LastCheckpointNumber => LastCheckpointIndex + 1;
        public int EmergencyEscapes { get; private set; }
        public float LastRespawnTime { get; private set; } = -100f;
        /// <summary>True during the stop after an emergency escape: the boat blinks and ignores strokes.</summary>
        public bool IsEscapeHeld => Time.time < escapeHoldUntil;
        public float EscapeHoldRemaining => Mathf.Max(0f, escapeHoldUntil - Time.time);
        public float EscapeCooldownRemaining => Mathf.Max(0f, escapeReadyAt - Time.time);
        /// <summary>Total recharge time from activation; the emergency stop is part of this interval.</summary>
        public float EscapeCooldownDuration => emergencyRules ? emergencyRules.EmergencyCooldownSeconds : Mathf.Max(0f, escapeCooldownSeconds);
        public float EscapeReadyFraction => EscapeCooldownDuration > 0f ? Mathf.Clamp01(1f - EscapeCooldownRemaining / EscapeCooldownDuration) : 1f;
        /// <summary>The same gate used by HUD, motion and direct keyboard escape requests.</summary>
        public bool CanEscape => isActiveAndEnabled && Application.isPlaying && !HasFinished && !IsAirborne && !IsEscapeHeld && !IsCrocodileHeld && (CourseMotor == null || CourseMotor.CanRow) && EscapeCooldownRemaining <= 0f;
        /// <summary>Inject the race's shared policy without changing authored standalone tuning or the active timer.</summary>
        public void ConfigureEmergencyReset(GameRules value) => emergencyRules = value;
        /// <summary>A visible checkpoint was earned: its index and the race time in seconds.</summary>
        public event Action<int, float> CheckpointPassed;
        /// <summary>The boat returned to its initial round state; obstacles reset their own team state.</summary>
        public event Action Restarted;
        /// <summary>Raised only after this boat accepts a stroke, including direct development input.</summary>
        public event Action<KeyboardRowingBoat, OarSide, StrokeDirection> StrokeAccepted;
        public event Action<KeyboardRowingBoat, OarSide, string> StrokeRejected;
        /// <summary>The boat was put back on the course: the race log reason (ESCAPE or OUT_OF_BOUNDS) and the checkpoint index it returned to (-1 = the start).</summary>
        public event Action<string, int> Respawned;
        public int LogHits { get; private set; }
        public float LastLogHitTime { get; private set; } = -100f;
        /// <summary>True while flying above the river, as over the plunge; false once back on the water.</summary>
        public bool IsAirborne { get; private set; }
        /// <summary>When the canoe last hit the water after a fall; the camera shakes on it.</summary>
        public float LastSplashTime { get; private set; } = -100f;
        public float NextCheckpointDistance => CheckpointDistance(PassedCheckpoints);
        public float Speed => CourseMotor != null ? Mathf.Abs(CourseMotor.Speed) : new Vector2(Body.linearVelocity.x, Body.linearVelocity.z).magnitude;
        /// <summary>How far the hull origin sits under its resting waterline right now (negative when above it).</summary>
        public float Submersion => SurfaceHeight + floatingHeight - Body.position.y;
        public float ElapsedSeconds => startedAt < 0 ? 0 : (HasFinished ? finishedAt : Time.time) - startedAt;
        public float LeftStrokePulse => StrokePulse(leftStrokeTime);
        public float RightStrokePulse => StrokePulse(rightStrokeTime);
        /// <summary>Current oar angles relative to rest, for anything that moves with the oar.</summary>
        public OarPose LeftOarPose => leftOarPose;
        public OarPose RightOarPose => rightOarPose;
        /// <summary>The animated paddle pivot used by the seated humanoid's hand constraints.</summary>
        public Transform GetOar(OarSide side) => side == OarSide.Left ? leftOar : rightOar;
        /// <summary>Rower body position that matches the oar: -1 reaching forward at the catch, +1 leaning back at the finish, 0 at rest.</summary>
        public float LeftStrokeSwing => StrokeSwing(leftOarPose);
        public float RightStrokeSwing => StrokeSwing(rightOarPose);
        /// <summary>How far the blade is held up out of the water, 0 (resting or in the water) to 1 (fully lifted on the recovery).</summary>
        public float LeftStrokeLift => StrokeLift(leftOarPose);
        public float RightStrokeLift => StrokeLift(rightOarPose);
        /// <summary>True while both rowers are crouched below the log clearance height.</summary>
        public bool IsDucking => leftDucking && rightDucking;
        /// <summary>How far the hull coasts in <paramref name="seconds"/> with nobody rowing, starting at <paramref name="speed"/> and never
        /// slower than <paramref name="floorSpeed"/>: the forward water drag and resting deceleration of FixedUpdate, without current or boosts.</summary>
        public float CoastDistance(float speed, float seconds, float floorSpeed)
        {
            if (seconds <= 0f) return 0f;
            floorSpeed = Mathf.Max(0f, floorSpeed);
            if (speed <= floorSpeed) return floorSpeed * seconds;
            float k = forwardDrag, c = restingDeceleration;
            if (k > 1e-4f)
            {
                // dv/dt = -k v - c  →  v(t) = (v0 + c/k) e^(-kt) - c/k
                float a = speed + c / k, b = floorSpeed + c / k;
                float t = b > 0f ? Mathf.Min(seconds, Mathf.Log(a / b) / k) : seconds;
                return a / k * (1f - Mathf.Exp(-k * t)) - c / k * t + floorSpeed * (seconds - t);
            }
            float u = c > 0f ? Mathf.Min(seconds, (speed - floorSpeed) / c) : seconds;
            return speed * u - .5f * c * u * u + floorSpeed * (seconds - u);
        }
        /// <summary>No strokes right now: an impact or item stun, the emergency-escape hold, a crocodile hold, or a course motor that does not let the crew row.</summary>
        public bool IsStunned => IsDazed || IsEscapeHeld || IsCrocodileHeld || (CourseMotor != null && !CourseMotor.CanRow);
        /// <summary>
        /// True while a real stun runs (wall or log impact, siren, lightning arrow). Unlike <see cref="IsStunned"/> it excludes the
        /// escape and crocodile holds, which are separate states with their own presentation; the daze effect follows this.
        /// </summary>
        public bool IsDazed => StunRemaining > 0f;
        /// <summary>Seconds until every impact and item stun has ended; 0 when none runs.</summary>
        public float StunRemaining => Mathf.Max(0f, Mathf.Max(stunnedUntil - Time.time, externalStuns.Remaining(Time.time)));
        public bool IsStunnedBy(StunSource source) => externalStuns.IsActive((int)source, Time.time);
        public float StunRemainingOf(StunSource source) => externalStuns.RemainingOf((int)source, Time.time);

        /// <summary>
        /// An item stuns the hull for <paramref name="seconds"/> (positive infinity: until <see cref="ClearStun"/>). A source only ever
        /// extends its own end time, so a short hit never cuts a longer one short, and clearing one source leaves the other sources and
        /// the impact stun alone. Queued strokes are dropped and a wings flight ends. False while finished, not playing or not extended.
        /// </summary>
        public bool ApplyStun(StunSource source, float seconds)
        {
            if (!Application.isPlaying || HasFinished || float.IsNaN(seconds) || seconds <= 0f) return false;
            if (!externalStuns.Apply((int)source, Time.time + seconds)) return false;
            pendingLeft = pendingRight = 0;
            StopWings();
            GameAudio.Play("Stun");
            return true;
        }

        /// <summary>Ends one item stun source only.</summary>
        public void ClearStun(StunSource source) => externalStuns.Clear((int)source);
        /// <summary>True while a crocodile holds the hull: no strokes, no escape, no boost until the team claps free.</summary>
        public bool IsCrocodileHeld { get; private set; }
        /// <summary>Water level under the hull, following the rapids climb, sky river and cave drop.</summary>
        public float SurfaceHeight => CourseMotor != null ? CourseMotor.SurfaceHeight : SurfaceAt(Body.position);
        public bool IsAfloat
        {
            get
            {
                if (CourseMotor != null) return CourseMotor.CanRow;
                Vector3 position = Body.position;
                float relative = position.y - (SurfaceAt(position) + floatingHeight);
                return IsOverRiver(position) && relative < 0.7f && relative > -4f;
            }
        }

        private void Awake()
        {
            AllBoats.Add(this);
            body = GetComponent<Rigidbody>();
            body.maxDepenetrationVelocity = maximumDepenetrationSpeed;
            startPosition = body.position;
            startRotation = body.rotation;
            if (CourseMotor == null) ResetRouteState();
            if (leftOar != null) leftRest = leftOar.localRotation;
            if (rightOar != null) rightRest = rightOar.localRotation;
            // Logs are detected against the rowers' heads, not the hull, so ducking has a physical meaning.
            var heads = new GameObject("Rower heads | duck under logs");
            heads.transform.SetParent(transform, false);
            var box = heads.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = rowerHeadCenter;
            box.size = rowerHeadSize;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboardControl)
            {
                if (keyboard.rKey.wasPressedThisFrame) Restart();
                if (keyboard.eKey.wasPressedThisFrame) TryEscape();
                if (keyboard.aKey.wasPressedThisFrame) TryStroke(OarSide.Left);
                if (keyboard.dKey.wasPressedThisFrame) TryStroke(OarSide.Right);
                // Each rower backs water with the key under their forward key: Z for the left oar, C for the right.
                if (keyboard.zKey.wasPressedThisFrame) TryStroke(OarSide.Left, StrokeDirection.Backward);
                if (keyboard.cKey.wasPressedThisFrame) TryStroke(OarSide.Right, StrokeDirection.Backward);
                // Only key edges write the crouch, so motion recognition or tests can set it without the keyboard clearing it.
                bool duck = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed;
                if (duck != keyboardDucking)
                {
                    keyboardDucking = duck;
                    SetDucking(OarSide.Left, duck);
                    SetDucking(OarSide.Right, duck);
                }
            }
            leftOarPose = EvaluateStroke(leftStrokeTime, leftStrokeDirection, leftOarFrom);
            rightOarPose = EvaluateStroke(rightStrokeTime, rightStrokeDirection, rightOarFrom);
            AnimateOar(leftOar, leftRest, leftOarPose, -1f);
            AnimateOar(rightOar, rightRest, rightOarPose, 1f);
            Blink();
        }

        /// <summary>Hides the boat 4 times a second while an escape hold runs, then shows it again.</summary>
        private void Blink()
        {
            bool hide = IsEscapeHeld && Mathf.FloorToInt(EscapeHoldRemaining * 8f) % 2 == 1;
            if (hide == blinkHidden) return;
            if (!hide)
            {
                RestoreVisibility();
                return;
            }

            blinkRenderers = GetComponentsInChildren<Renderer>(true);
            previousRenderingOff = new bool[blinkRenderers.Length];
            for (int i = 0; i < blinkRenderers.Length; i++)
            {
                previousRenderingOff[i] = blinkRenderers[i].forceRenderingOff;
                blinkRenderers[i].forceRenderingOff = true;
            }
            blinkHidden = true;
        }

        private void RestoreVisibility()
        {
            if (!blinkHidden) return;
            for (int i = 0; i < blinkRenderers.Length; i++)
                if (blinkRenderers[i] != null) blinkRenderers[i].forceRenderingOff = previousRenderingOff[i];
            blinkHidden = false;
        }

        private void ReleaseEscapeConstraints()
        {
            if (!constraintsBeforeEscape.HasValue) return;
            Body.constraints = constraintsBeforeEscape.Value;
            constraintsBeforeEscape = null;
        }

        /// <summary>
        /// A crocodile (CrocodileEncounter) grabs or frees the hull. Planar motion and yaw are frozen on top of the
        /// current constraints and restored exactly on release; buoyancy keeps working. Queued strokes are dropped on
        /// both edges so nothing fires the moment the raft is free.
        /// </summary>
        public void SetCrocodileHeld(bool held)
        {
            if (held == IsCrocodileHeld) return;
            body = Body;
            IsCrocodileHeld = held;
            pendingLeft = pendingRight = 0;
            if (held)
            {
                StopWings();
                constraintsBeforeCrocodile = body.constraints;
                if (!body.isKinematic)
                {
                    body.linearVelocity = new Vector3(0f, body.linearVelocity.y, 0f);
                    body.angularVelocity = Vector3.zero;
                }
                body.constraints |= RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ
                    | RigidbodyConstraints.FreezeRotationY;
            }
            else if (constraintsBeforeCrocodile.HasValue)
            {
                body.constraints = constraintsBeforeCrocodile.Value;
                constraintsBeforeCrocodile = null;
            }
        }

        /// <summary>
        /// Emergency escape for a stuck or wedged boat: back onto the centreline a few metres behind
        /// its earned progress, stopped and blinking for the hold time. Inside the one-way sections
        /// (rapids current, lip run, the plunge) it goes to that section's safe water instead. Returns
        /// false while finished, airborne, held or cooling down.
        /// </summary>
        public bool TryEscape()
        {
            if (!CanEscape) return false;
            RecoverToCentre(emergencyRules ? emergencyRules.EmergencyStopSeconds : Mathf.Max(0f, escapeHoldSeconds));
            escapeReadyAt = Time.time + EscapeCooldownDuration;
            EmergencyEscapes++;
            Respawned?.Invoke("ESCAPE", LastCheckpointIndex);
            return true;
        }

        private void RecoverToCentre(float holdSeconds)
        {
            body = Body;
            float distance = Mathf.Max(StartDistance, routeDistance - escapeSetback);
            if (CourseMotor != null)
            {
                CourseMotor.Recover(escapeSetback);
                LastRespawnTime = Time.time;
                stunnedUntil = -100f;
                escapeHoldUntil = Time.time + holdSeconds;
                Blink();
                return;
            }
            distance = TropicalRiverCourse.EscapeDistance(distance, routeDistance);
            ReleaseEscapeConstraints();
            constraintsBeforeEscape = body.constraints;
            // Keep vertical buoyancy active while preventing current or collisions from moving the boat away.
            body.constraints |= RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ
                | RigidbodyConstraints.FreezeRotationY;
            // Teleport after changing constraints: the physics lock must use the new position.
            PlaceOnCourse(distance);
            stunnedUntil = -100f;
            escapeHoldUntil = Time.time + holdSeconds;
            Blink();
        }

        /// <summary>
        /// Shared entry point for keyboard input and future motion recognition, one call per rower and
        /// stroke. A forward left stroke turns the boat right; a backward left stroke slows it and
        /// turns it left. Both directions share the oar's cooldown.
        /// </summary>
        public bool TryStroke(OarSide side, StrokeDirection direction = StrokeDirection.Forward)
        {
            if (!isActiveAndEnabled || !Application.isPlaying || HasFinished) return false;
            if (IsStunned) return RejectStroke(side, IsEscapeHeld ? "ESCAPE_HELD" : "STUNNED");
            if (!IsAfloat && !IsRidingObstacle) return RejectStroke(side, "AIRBORNE");
            float last = side == OarSide.Left ? leftStrokeTime : rightStrokeTime;
            if (Time.time - last < strokeCooldown) return RejectStroke(side, "COOLDOWN");
            if (CourseMotor != null && !CourseMotor.Stroke(side == OarSide.Left, direction == StrokeDirection.Backward)) return RejectStroke(side, "COURSE_BLOCKED");
            if (startedAt < 0) startedAt = Time.time;
            int sign = direction == StrokeDirection.Backward ? -1 : 1;
            if (side == OarSide.Left)
            {
                leftStrokeTime = Time.time; leftStrokeDirection = direction; leftOarFrom = leftOarPose; pendingLeft += sign; LeftStrokes++;
                if (sign < 0) LeftBackstrokes++;
            }
            else
            {
                rightStrokeTime = Time.time; rightStrokeDirection = direction; rightOarFrom = rightOarPose; pendingRight += sign; RightStrokes++;
                if (sign < 0) RightBackstrokes++;
            }
            StrokeAccepted?.Invoke(this, side, direction);
            return true;
        }
        private bool RejectStroke(OarSide side, string reason) { StrokeRejected?.Invoke(this, side, reason); return false; }

        /// <summary>Speed change one physics step of queued strokes adds along the heading; backstrokes are weaker.</summary>
        private float StrokeImpulse(int strokes) => strokes > 0 ? strokes * strokeSpeed : strokes * backstrokeSpeed;

        private void OnCollisionEnter(Collision collision) { TrackContact(collision); NoteTeamBump(collision); NoteRideContact(collision); Bounce(collision); }
        /// <summary>A curved bank keeps touching a sliding hull; once it moves into the wall again it bounces again.</summary>
        private void OnCollisionStay(Collision collision) { TrackContact(collision); NoteTeamBump(collision); NoteRideContact(collision); Bounce(collision); }

        /// <summary>
        /// True while the hull sits on a rock or another raft above the river (S15P31A206-278): out of the water, but strokes
        /// still count and <see cref="FixedUpdate"/> slides it off the contact and pulls it down to the water.
        /// </summary>
        public bool IsRidingObstacle => CourseMotor == null && Time.time < rideContactUntil && !IsCrocodileHeld && !IsEscapeHeld
            && !IsAfloat && IsBesideWater(TropicalRiverCourse.Project(Body.position));

        /// <summary>
        /// A rock, the bank or another raft touched the hull on or right beside the river near the water. Remembers which way is
        /// off the contact (towards the middle of the river when on the bank) and drops any climbing speed, so the round raft is
        /// not lifted onto what it hit (S15P31A206-278).
        /// </summary>
        private void NoteRideContact(Collision collision)
        {
            if (CourseMotor != null || !Application.isPlaying || HasFinished || IsEscapeHeld || collision.contactCount == 0) return;
            body = Body;
            Vector3 position = body.position;
            TropicalRiverCourse.RouteProjection projection = TropicalRiverCourse.Project(position);
            if (!IsBesideWater(projection)) return;
            float relative = position.y - (SurfaceAt(position) + floatingHeight);
            if (relative < -0.2f || relative > 4f) return;
            Vector3 contact = Vector3.zero, normal = Vector3.zero;
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint point = collision.GetContact(i);
                contact += point.point;
                normal += point.normal;
            }
            contact /= collision.contactCount;
            Vector3 away = Vector3.ProjectOnPlane(position - contact, Vector3.up);
            if (away.sqrMagnitude < 0.01f) away = Vector3.ProjectOnPlane(normal, Vector3.up);
            if (away.sqrMagnitude < 0.01f) away = -Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            // Wedged on the bank beside the water: slide towards the middle of the river, back into the water.
            if (!IsOverRiver(position)) away = Vector3.Cross(Vector3.up, projection.Tangent) * -Mathf.Sign(projection.SignedOffset);
            rideAway = away.normalized;
            rideContactUntil = Time.time + 0.15f;
            Vector3 velocity = body.linearVelocity;
            if (relative > 0.05f && velocity.y > 0f) { velocity.y = 0f; body.linearVelocity = velocity; }
        }

        /// <summary>Seconds after a collision between the teams during a flight in which neither hull is pushed off the water.</summary>
        private const float TeamBumpGuardSeconds = 1.5f;
        /// <summary>Distance from the water's edge (hull half width plus slack) where the guard drops outward sideways speed.</summary>
        private const float TeamBumpEdgeMargin = 2.5f;
        private float teamBumpUntil = -100f;

        /// <summary>The two teams' hulls touched while either flies on wings: start the guard that keeps both on the water.</summary>
        private void NoteTeamBump(Collision collision)
        {
            var other = collision.rigidbody != null ? collision.rigidbody.GetComponent<KeyboardRowingBoat>() : null;
            if (other != null && other != this && (IsWingsGranted || other.IsWingsGranted)) teamBumpUntil = Time.time + TeamBumpGuardSeconds;
        }

        /// <summary>
        /// A wings collision may not shove a hull over the open sky river edge (or any bank): near the water's edge the sideways
        /// speed that points outwards is dropped; speed along the route and back towards the middle is kept.
        /// </summary>
        private static Vector3 KeepOnWater(Vector3 velocity, TropicalRiverCourse.RouteProjection projection)
        {
            float edge = TropicalRiverCourse.HalfWidth(projection.Parameter) - TeamBumpEdgeMargin;
            if (Mathf.Abs(projection.SignedOffset) < edge) return velocity;
            Vector3 outwards = Vector3.Cross(Vector3.up, projection.Tangent) * Mathf.Sign(projection.SignedOffset);
            float speed = Vector3.Dot(velocity, outwards);
            return speed > 0f ? velocity - outwards * speed : velocity;
        }
        private void TrackContact(Collision collision)
        {
            if(CourseMotor!=null || HasFinished || !enabled)return;
            for(int i=0;i<collision.contactCount;i++)
                if(Mathf.Abs(collision.GetContact(i).normal.y)<.86f) { GameplayLogRecorder.Touch(this,collision.collider.transform);break; }
        }

        /// <summary>
        /// A course motor (the desert carpet) hit a lane edge or an obstacle and bounced off it: counted for the HUD flash and the
        /// camera shake only. No stun since S15P31A206-255, so the crew rows again at once.
        /// </summary>
        public void ReportCourseCollision()
        {
            if (CourseMotor == null || !enabled || HasFinished || Time.time < wallHitImmunityUntil) return;
            wallHitImmunityUntil = Time.time + .25f;
            LastWallHitTime = Time.time;
            WallHits++;
        }

        /// <summary>
        /// The hull hit a bank, a wall or a rock. The physics solver already stopped the boat at the
        /// surface; this throws part of the approach speed back along the wall normal, scrubs some of
        /// the speed along the wall and kicks the nose away from the contact, so the boat visibly bounces
        /// off instead of sticking to the wall. Strokes stay live (no stun, S15P31A206-255).
        /// </summary>
        private void Bounce(Collision collision)
        {
            if (CourseMotor != null) return;
            if (!Application.isPlaying || HasFinished || IsEscapeHeld || IsCrocodileHeld || Time.time < wallHitImmunityUntil) return;
            body = Body;
            Vector3 normal = Vector3.zero, contact = Vector3.zero;
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint point = collision.GetContact(i);
                normal += point.normal;
                contact += point.point;
            }
            normal = Vector3.ProjectOnPlane(normal, Vector3.up);
            // Landing on the river bed or the plunge pool floor is not a wall.
            if (normal.sqrMagnitude < 0.01f) return;
            normal.Normalize();
            contact /= Mathf.Max(1, collision.contactCount);
            float approach = -Vector3.Dot(lastPlanarVelocity, normal);
            if (approach < wallBounceMinimumSpeed) return;
            Vector3 along = lastPlanarVelocity + normal * approach;
            float rebound = Mathf.Max(approach * wallBounce, Mathf.Min(wallReboundMinimumSpeed, approach));
            Vector3 planar = normal * rebound + along * (1f - wallFriction);
            Vector3 velocity = body.linearVelocity;
            body.linearVelocity = new Vector3(planar.x, velocity.y, planar.z);
            lastPlanarVelocity = planar;
            // A contact ahead of the centre on the wall side pushes the nose away from the wall.
            Vector3 offset = Vector3.ProjectOnPlane(contact - body.worldCenterOfMass, Vector3.up);
            float lever = Mathf.Clamp(Vector3.Cross(offset, normal).y, -1f, 1f);
            Vector3 spin = body.angularVelocity;
            spin.y = lever * wallHitTurnDegrees * Mathf.Deg2Rad * Mathf.Clamp01(approach / maximumSpeed);
            body.angularVelocity = spin;
            wallHitImmunityUntil = Time.time + 0.25f;
            wallReboundUntil = Time.time + wallReboundSeconds;
            LastWallHitTime = Time.time;
            WallHits++;
        }

        /// <summary>Crouch state per rower. Motion recognition reports each rower; the keyboard prototype sets both from S.</summary>
        public void SetDucking(OarSide side, bool ducking)
        {
            if (side == OarSide.Left) leftDucking = ducking; else rightDucking = ducking;
        }
        public bool IsRowerDucking(OarSide side) => side == OarSide.Left ? leftDucking : rightDucking;

        /// <summary>Sideways lean per rower: -1 to its left, +1 to its right, 0 upright (the dodge motion against a thrown snowball).</summary>
        public void SetLeaning(OarSide side, float direction)
        {
            if (side == OarSide.Left) leftLean = Mathf.Clamp(direction, -1f, 1f); else rightLean = Mathf.Clamp(direction, -1f, 1f);
        }
        public float RowerLean(OarSide side) => side == OarSide.Left ? leftLean : rightLean;
        private float leftLean, rightLean;

        /// <summary>
        /// Called by a log trigger touching the rowers' heads. Ducked rowers pass underneath; upright
        /// ones are knocked back the way they came, like hitting a wall, so the boat cannot get past
        /// a log without ducking. The log lies across the river, so its forward axis is the course.
        /// No stun (S15P31A206-283, like walls since S15P31A206-255): in 20 camera races 58% of the rowers still upright at the hit
        /// bowed within 1.5 s after it, and the 0.9 s stun ended their Bow requests, so the crew could not duck until it wore off.
        /// </summary>
        public bool StrikeLowObstacle(LowLogObstacle log)
        {
            // A flight on wings passes over the log like over every other obstacle.
            if (!Application.isPlaying || HasFinished || IsDucking || IsWingsGranted) return false;
            body = Body;
            Vector3 velocity = body.linearVelocity;
            Vector3 axis = Vector3.ProjectOnPlane(log.transform.forward, Vector3.up).normalized;
            Vector3 planar = new Vector3(velocity.x, 0f, velocity.z);
            float through = Vector3.Dot(planar, axis);
            // The rebound leaves back out through the trigger, so it is spared for a moment; a boat rowed or carried into the log
            // again is knocked back again (with no stun, rowing straight back in would otherwise pass upright under the log).
            float side = Mathf.Sign(Vector3.Dot(body.position - log.transform.position, axis));
            if (Time.time < obstacleImmunityUntil && through * side >= 0f) return false;
            obstacleImmunityUntil = Time.time + 1.5f;
            LastLogHitTime = Time.time;
            GameAudio.Play("Stun");
            LogHits++;
            Vector3 across = planar - axis * through;
            float rebound = Mathf.Max(Mathf.Abs(through) * logBounce, Mathf.Min(logReboundMinimumSpeed, Mathf.Abs(through)));
            planar = axis * (-Mathf.Sign(through) * rebound) + across * (1f - wallFriction);
            body.linearVelocity = new Vector3(planar.x, velocity.y, planar.z);
            lastPlanarVelocity = planar;
            wallReboundUntil = Time.time + wallReboundSeconds;
            body.angularVelocity = Vector3.zero;
            pendingLeft = pendingRight = 0;
            return true;
        }

        private float riverBoostSpeed, riverBoostStartHeading, riverBoostUntil = -1f;
        /// <summary>Bow alignment of a course pad: degrees per second towards the route, and the yaw this alignment has applied so far.</summary>
        private float riverBoostFollowRate, riverBoostAutoYaw;
        private bool riverBoostReverse;
        private float wingsUntil = -1f, wingsSpeed;
        /// <summary>The wings item was granted and its time still runs; the finish line ends it, a stun only pauses the propulsion.</summary>
        public bool IsWingsGranted => Time.time < wingsUntil && !HasFinished;
        /// <summary>Wings propel the hull this step: granted and not stunned or held. Course pads and the combo boost take precedence.</summary>
        public bool IsWingsActive => IsWingsGranted && !IsStunned;
        public float WingsSecondsRemaining => Mathf.Max(0f, wingsUntil - Time.time);
        public float WingsCruiseSpeed => wingsSpeed;

        /// <summary>
        /// Starts an automatic cruise along the course route for <paramref name="duration"/>, like a course pad: no rowing needed, the
        /// route steers and strokes add no speed. One flight at a time; refused while finished, stunned, held, airborne or out of the water.
        /// </summary>
        public bool TryStartWings(float cruiseSpeed, float duration)
        {
            if (float.IsNaN(cruiseSpeed) || float.IsInfinity(cruiseSpeed) || float.IsNaN(duration) || float.IsInfinity(duration)) return false;
            if (!Application.isPlaying || !isActiveAndEnabled || HasFinished || IsStunned || !IsAfloat || IsAirborne || IsWingsGranted) return false;
            wingsSpeed = Mathf.Max(.1f, cruiseSpeed);
            wingsUntil = Time.time + Mathf.Max(.01f, duration);
            return true;
        }

        /// <summary>Ends a flight early (stun, hold, respawn, restart); the visual descent follows the state.</summary>
        public void StopWings() => wingsUntil = -1f;
        /// <summary>Wings route following: look-ahead along the course, lane kept this far inside the banks, bow turn rate.</summary>
        private const float WingsLookAhead = 8f, WingsBankMargin = 3f, WingsTurnDegreesPerSecond = 270f;
        /// <summary>Passing another team on wings: look this far ahead (and this far behind, while alongside); lane gap between centres.</summary>
        private const float WingsAvoidAhead = 15f, WingsAvoidBehind = 4f, WingsPassClearance = 4.5f;
        private static readonly System.Collections.Generic.List<KeyboardRowingBoat> AllBoats = new System.Collections.Generic.List<KeyboardRowingBoat>();

        /// <summary>
        /// A team ahead (or alongside) in the aimed lane is passed beside it, on the side nearer the current lane, when the river leaves
        /// room inside the banks; where it does not (the narrow sky river) the lane is kept and the flight meets the team ahead.
        /// </summary>
        private float WingsPassingLane(TropicalRiverCourse.RouteProjection own, float lane, float half)
        {
            foreach (var other in AllBoats)
            {
                if (other == this || other == null || !other.gameObject.activeInHierarchy) continue;
                TropicalRiverCourse.RouteProjection them = TropicalRiverCourse.Project(other.Body.position);
                float gap = them.Distance - own.Distance;
                if (gap < -WingsAvoidBehind || gap > WingsAvoidAhead || Mathf.Abs(them.SignedOffset - lane) >= WingsPassClearance) continue;
                float left = them.SignedOffset - WingsPassClearance, right = them.SignedOffset + WingsPassClearance;
                bool leftFits = left >= -half, rightFits = right <= half;
                if (leftFits && (!rightFits || lane - left <= right - lane)) lane = left;
                else if (rightFits) lane = right;
            }
            return lane;
        }

        /// <summary>
        /// Flight direction: towards the point <see cref="WingsLookAhead"/> metres down the course on the current lane, the lane clamped
        /// clear of the banks, so a flight follows the route whatever the bow's heading.
        /// </summary>
        private Vector3 WingsRouteDirection(TropicalRiverCourse.RouteProjection projection)
        {
            float half = Mathf.Max(0f, TropicalRiverCourse.HalfWidth(projection.Parameter) - WingsBankMargin);
            float lane = WingsPassingLane(projection, Mathf.Clamp(projection.SignedOffset, -half, half), half);
            float ahead = Mathf.Clamp01(projection.Parameter + WingsLookAhead / TropicalRiverCourse.ApproximateLength);
            Vector3 target = TropicalRiverCourse.Center(ahead) + TropicalRiverCourse.Right(ahead) * lane;
            Vector3 flat = Vector3.ProjectOnPlane(target - Body.position, Vector3.up);
            // At the very end of the course the look-ahead point can fall behind the hull: keep to the route tangent there.
            return flat.sqrMagnitude > 1e-4f && Vector3.Dot(flat, projection.Tangent) > 0f ? flat.normalized : projection.Tangent;
        }

        /// <summary>Colliders the flying hull currently passes through; collision with each comes back once the hull is clear of it.</summary>
        private readonly System.Collections.Generic.List<Collider> wingsIgnored = new System.Collections.Generic.List<Collider>();
        private readonly System.Collections.Generic.List<Collider> hullColliders = new System.Collections.Generic.List<Collider>();
        private static readonly Collider[] WingsOverlaps = new Collider[64];
        /// <summary>Pass-through reach around the hull: sideways/up and, scaled by the flight speed, ahead and behind.</summary>
        private const float WingsPassSideReach = .75f, WingsPassAheadSeconds = .3f;

        /// <summary>
        /// On wings the hull flies through rocks, the crocodile, banks and every other solid that is not another team's raft: each one
        /// met ahead is ignored by the physics for this hull. After the flight a collider is solid again only once the hull no longer
        /// overlaps it, so a flight that ends inside a boulder is not thrown out of it. Pairs another system already ignores (the
        /// crocodile after an escape) are left to that system. River only; the desert carpet resolves its own obstacles.
        /// </summary>
        private void UpdateWingsPassThrough()
        {
            bool flying = IsWingsGranted && isActiveAndEnabled;
            if (!flying && wingsIgnored.Count == 0) return;
            if (hullColliders.Count == 0)
                foreach (var own in GetComponentsInChildren<Collider>(true))
                    if (own != null && !own.isTrigger) hullColliders.Add(own);
            if (hullColliders.Count == 0) return;
            Bounds hull = hullColliders[0].bounds;
            for (int i = 1; i < hullColliders.Count; i++) hull.Encapsulate(hullColliders[i].bounds);

            if (flying)
            {
                // Axis-aligned box: the flight heads anywhere in the plane, so the speed reach goes both ways along x and z.
                float ahead = WingsPassSideReach + Mathf.Max(maximumSpeed, wingsSpeed) * WingsPassAheadSeconds;
                Vector3 reach = new Vector3(ahead, WingsPassSideReach, ahead);
                int count = Physics.OverlapBoxNonAlloc(hull.center, hull.extents + reach, WingsOverlaps, Quaternion.identity, ~0,
                    QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    Collider other = WingsOverlaps[i];
                    if (other == null || other.isTrigger || wingsIgnored.Contains(other) || other.transform.IsChildOf(transform)) continue;
                    if (other.attachedRigidbody != null && other.attachedRigidbody.GetComponent<KeyboardRowingBoat>() != null) continue;
                    if (Physics.GetIgnoreCollision(hullColliders[0], other)) continue;
                    foreach (var own in hullColliders) if (own != null) Physics.IgnoreCollision(own, other, true);
                    wingsIgnored.Add(other);
                }
                return;
            }

            for (int i = wingsIgnored.Count - 1; i >= 0; i--)
            {
                Collider other = wingsIgnored[i];
                if (other != null && other.enabled && other.gameObject.activeInHierarchy && HullOverlaps(other)) continue;
                if (other != null) foreach (var own in hullColliders) if (own != null) Physics.IgnoreCollision(own, other, false);
                wingsIgnored.RemoveAt(i);
            }
        }

        private bool HullOverlaps(Collider other)
        {
            foreach (var own in hullColliders)
            {
                if (own == null || !own.enabled) continue;
                if (Physics.ComputePenetration(own, own.transform.position, own.transform.rotation,
                        other, other.transform.position, other.transform.rotation, out _, out float depth) && depth > 0f) return true;
            }
            return false;
        }

        /// <summary>Yaw for this step during a flight: the bow turns towards the flight direction.</summary>
        private float WingsAlignedYaw(Vector3 direction)
        {
            float yaw = body.rotation.eulerAngles.y;
            float routeYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            return Mathf.MoveTowardsAngle(yaw, routeYaw, WingsTurnDegreesPerSecond * Time.fixedDeltaTime);
        }
        private float comboBoostUntil = -1f, comboBoostSpeed;
        public bool IsComboBoostActive => Time.time < comboBoostUntil && !HasFinished && !IsStunned && !IsEscapeHeld;
        public float ComboBoostSecondsRemaining => Mathf.Max(0f, comboBoostUntil - Time.time);
        public bool TryStartComboBoost(float multiplier, float duration)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || HasFinished || IsStunned || !IsAfloat || IsEscapeHeld) return false;
            if (float.IsNaN(multiplier) || float.IsInfinity(multiplier) || float.IsNaN(duration) || float.IsInfinity(duration)) return false;
            comboBoostSpeed = maximumSpeed * Mathf.Max(1f, multiplier);
            comboBoostUntil = Time.time + Mathf.Max(.01f, duration);
            return true;
        }
        private Vector3 ComboBoostVelocity() => Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized * comboBoostSpeed;

        public bool IsRiverBoostActive => Time.time < riverBoostUntil && !HasFinished && !IsStunned;
        public float RiverBoostTargetSpeed => riverBoostSpeed;
        public float RiverBoostSecondsRemaining => Mathf.Max(0f, riverBoostUntil - Time.time);

        /// <summary>
        /// Drive the hull at the fixed <paramref name="targetSpeed"/> (m/s, not a multiplier) whatever the entry speed, standing still
        /// included. Follow the route for the full duration, with paddle steering relative to the entry heading; strokes never add speed.
        /// With <paramref name="headingFollowDegreesPerSecond"/> above zero the bow also turns towards the route at that rate while the
        /// boost runs (course pads pass their settings); the steering strokes add on top is kept apart from that alignment.
        /// </summary>
        public bool TryStartRiverBoost(bool reverse, float targetSpeed, float duration, float headingFollowDegreesPerSecond = 0f)
        {
            if (float.IsNaN(targetSpeed) || float.IsInfinity(targetSpeed) || targetSpeed < .1f || float.IsNaN(duration) || float.IsInfinity(duration)) return false;
            if (float.IsNaN(headingFollowDegreesPerSecond) || float.IsInfinity(headingFollowDegreesPerSecond) || headingFollowDegreesPerSecond < 0f) return false;
            if (!Application.isPlaying || !isActiveAndEnabled || HasFinished || IsStunned || !IsAfloat) return false;
            // A flight on wings passes over every pad: a red one would push it back, a green one would slow it (12 < 13 m/s) and steer it.
            if (IsWingsGranted) return false;
            // Crossing to the adjacent colour changes direction only; the speed and steering reference stay those of the first tile.
            if (!IsRiverBoostActive)
            {
                riverBoostSpeed = targetSpeed;
                riverBoostStartHeading = Body.rotation.eulerAngles.y;
                riverBoostAutoYaw = 0f;
            }
            riverBoostReverse = reverse;
            riverBoostFollowRate = headingFollowDegreesPerSecond;
            riverBoostUntil = Time.time + Mathf.Max(.01f, duration);
            Vector3 planar = RiverBoostVelocity(TropicalRiverCourse.Project(Body.position).Tangent);
            Body.linearVelocity = new Vector3(planar.x, Body.linearVelocity.y, planar.z);
            return true;
        }

        /// <summary>Yaw the player (strokes, bounces) added since the boost began, excluding the yaw the pad alignment applied.</summary>
        private float RiverBoostSteering() => Mathf.DeltaAngle(riverBoostStartHeading + riverBoostAutoYaw, Body.rotation.eulerAngles.y);

        private Vector3 RiverBoostVelocity(Vector3 tangent)
        {
            // The initial bow direction is irrelevant; subsequent paddle-driven yaw still steers.
            return Quaternion.AngleAxis(RiverBoostSteering(), Vector3.up) * tangent * (riverBoostReverse ? -riverBoostSpeed : riverBoostSpeed);
        }

        /// <summary>
        /// Yaw for this physics step. During a course pad boost with a follow rate the bow turns towards the current route tangent (on
        /// both colours: a red pad pushes the hull astern instead of flipping it) while the steering offset of the strokes is kept; the
        /// applied alignment is remembered so it is never mistaken for steering. Otherwise the yaw is whatever the physics left.
        /// </summary>
        private float RiverBoostAlignedYaw(Vector3 tangent)
        {
            float yaw = body.rotation.eulerAngles.y;
            if (!IsRiverBoostActive || riverBoostFollowRate <= 0f) return yaw;
            Vector3 flat = Vector3.ProjectOnPlane(tangent, Vector3.up);
            if (flat.sqrMagnitude < 1e-6f) return yaw;
            float routeYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            float next = Mathf.MoveTowardsAngle(yaw, routeYaw + RiverBoostSteering(), riverBoostFollowRate * Time.fixedDeltaTime);
            riverBoostAutoYaw += Mathf.DeltaAngle(yaw, next);
            return next;
        }

        private void FixedUpdate()
        {
            if (CourseMotor != null)
            {
                pendingLeft = pendingRight = 0;
                CourseMotor.Step(IsWingsActive ? wingsSpeed : IsComboBoostActive ? comboBoostSpeed : 0f, IsStunned || HasFinished, IsWingsActive);
                return;
            }
            if (!IsEscapeHeld) ReleaseEscapeConstraints();
            UpdateWingsPassThrough();
            TropicalRiverCourse.RouteProjection projection = TropicalRiverCourse.Project(body.position);
            float surface = projection.SurfaceHeight;
            bool afloat = IsAfloat;
            if (afloat)
            {
                Vector3 velocity = body.linearVelocity;
                if (Time.time < teamBumpUntil) { velocity = KeepOnWater(velocity, projection); body.linearVelocity = velocity; }
                if (IsAirborne && velocity.y < -3f) LastSplashTime = Time.time;
                IsAirborne = false;
                rideSeconds = 0f;
                GameAudio.SetFalling(this, false);
                // The plunge pool catches a falling canoe: keep a splash, not the full fall speed.
                if (velocity.y < -splashEntrySpeed) { velocity.y = -splashEntrySpeed; body.linearVelocity = velocity; }
                // Counter gravity at the local waterline. Above the water, gravity handles the descent.
                // On the rapids climb and the cave exit the surface itself rises under the hull: damping
                // the vertical speed relative to that rise keeps the deck at the waterline instead of
                // letting the spring sag the raft 0.6 m under while it climbs.
                float surfaceRate = TropicalRiverCourse.Slope(projection.Parameter) * Vector3.Dot(velocity, projection.Tangent);
                float lift = -Physics.gravity.y + (surface + floatingHeight - body.position.y) * buoyancySpring
                    - (velocity.y - surfaceRate) * buoyancyDamping;
                body.AddForce(Vector3.up * Mathf.Clamp(lift, 0f, 60f), ForceMode.Acceleration);
                Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                velocity = body.linearVelocity;
                // Right after a bounce the hull slides off the wall sideways; the usual sideways drag would stop that within a few frames.
                float lateralDrag = Time.time < wallReboundUntil ? forwardDrag : sidewaysDrag;
                float sideways = Vector3.Dot(velocity, right) * Mathf.Exp(-lateralDrag * Time.fixedDeltaTime);
                float ahead = Vector3.Dot(velocity, forward) * Mathf.Exp(-forwardDrag * Time.fixedDeltaTime);
                // Exponential drag alone never reaches zero; a small constant deceleration lets the boat come to rest.
                ahead = Mathf.MoveTowards(ahead, 0f, restingDeceleration * Time.fixedDeltaTime);
                bool wings = IsWingsActive;
                // A flight under a course pad is steered by the pad; otherwise it follows the route.
                bool wingsSteer = wings && !IsRiverBoostActive;
                Vector3 wingsDirection = wingsSteer ? WingsRouteDirection(projection) : Vector3.zero;
                bool onBoost = IsRiverBoostActive || IsComboBoostActive || wings;
                float speedLimit = IsRiverBoostActive ? Mathf.Max(maximumSpeed, riverBoostSpeed) : wings ? Mathf.Max(maximumSpeed, wingsSpeed)
                    : IsComboBoostActive ? comboBoostSpeed : maximumSpeed;
                Vector3 planar = Vector3.ClampMagnitude(right * sideways + forward * ahead, speedLimit);
                body.linearVelocity = new Vector3(planar.x, velocity.y, planar.z);
                body.angularVelocity *= Mathf.Exp(-turnDrag * Time.fixedDeltaTime);
                // The rapids flow downhill against the canoe; the run to the lip races it towards the falls.
                float current = TropicalRiverCourse.CurrentAcceleration(projection.Parameter);
                if (!onBoost && !IsEscapeHeld && Mathf.Abs(current) > 0.001f)
                    body.AddForce(projection.Tangent * current, ForceMode.Acceleration);

                if (!HasFinished && !IsStunned)
                {
                    float impulse = StrokeImpulse(pendingLeft) + StrokeImpulse(pendingRight);
                    // Applying both sides in one physics step cancels the yaw exactly.
                    Vector3 propelled = onBoost ? planar : Vector3.ClampMagnitude(planar + forward * impulse, speedLimit);
                    // Backing water is slower than rowing ahead.
                    float astern = Vector3.Dot(propelled, forward);
                    if (!onBoost && astern < -maximumReverseSpeed) propelled += forward * (-maximumReverseSpeed - astern);
                    body.AddForce(propelled - planar, ForceMode.VelocityChange);
                    body.AddTorque(Vector3.up * ((pendingLeft - pendingRight) * strokeTurnDegrees * Mathf.Deg2Rad),
                        ForceMode.VelocityChange);
                    planar = propelled;
                }
                if (onBoost)
                {
                    // Course pads retain their direction/priority while active; wings follow the route ahead of the combo; combo never multiplies either.
                    planar = IsRiverBoostActive ? RiverBoostVelocity(projection.Tangent) : wings ? wingsDirection * wingsSpeed : ComboBoostVelocity();
                    body.linearVelocity = new Vector3(planar.x, body.linearVelocity.y, planar.z);
                }
                float yaw = wingsSteer ? WingsAlignedYaw(wingsDirection) : RiverBoostAlignedYaw(projection.Tangent);
                if (HasFinished)
                {
                    planar = FinishRunOutVelocity(planar, ref yaw);
                    body.linearVelocity = new Vector3(planar.x, body.linearVelocity.y, planar.z);
                }
                lastPlanarVelocity = planar;
                ApplyPitch(-Mathf.Atan(TropicalRiverCourse.Slope(projection.Parameter)
                    * Vector3.Dot(forward, projection.Tangent)) * Mathf.Rad2Deg, yaw);
            }
            else
            {
                Vector3 velocity = body.linearVelocity;
                if (IsRiverBoostActive)
                {
                    Vector3 guided = RiverBoostVelocity(projection.Tangent);
                    velocity = new Vector3(guided.x, velocity.y, guided.z);
                    body.linearVelocity = velocity;
                }
                lastPlanarVelocity = new Vector3(velocity.x, 0f, velocity.z);
                bool riding = IsRidingObstacle;
                // Sitting on a rock is not a flight, but a fall that brushes a cliff on the way down still is (splash, falling audio).
                IsAirborne = !(riding && velocity.y > -1f) && body.position.y > surface + 0.7f && IsOverRiver(body.position);
                GameAudio.SetFalling(this, IsAirborne && velocity.y < -.5f);
                float planarSpeed = new Vector2(velocity.x, velocity.z).magnitude;
                // Nose down while falling over the plunge.
                ApplyPitch(planarSpeed > 1f ? Mathf.Clamp(-Mathf.Atan2(velocity.y, planarSpeed) * Mathf.Rad2Deg, -10f, 40f) : pitch, body.rotation.eulerAngles.y);
                if (riding)
                {
                    // Sitting on a rock or another raft over the river (S15P31A206-278): strokes (backstrokes too) still move it,
                    // it slides off away from the contact and is pulled down to the water; long enough there, it goes back to
                    // the centreline at its current progress instead of to its last checkpoint (the launch before the first).
                    strandedSeconds = 0f;
                    rideSeconds += Time.fixedDeltaTime;
                    if (rideSeconds >= rideRecoverySeconds && !HasFinished)
                    {
                        rideSeconds = 0f;
                        RecoverWhereStuck();
                        return;
                    }
                    Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    Vector3 planar = lastPlanarVelocity;
                    if (!IsStunned && !HasFinished)
                    {
                        planar += forward * (StrokeImpulse(pendingLeft) + StrokeImpulse(pendingRight));
                        body.AddTorque(Vector3.up * ((pendingLeft - pendingRight) * strokeTurnDegrees * Mathf.Deg2Rad), ForceMode.VelocityChange);
                    }
                    float slide = Vector3.Dot(planar, rideAway);
                    if (slide < rideSlideSpeed) planar += rideAway * (rideSlideSpeed - slide);
                    // A course pad or wings keep their speed; a team bump during a flight still may not push the hull off the water.
                    float limit = Mathf.Max(maximumSpeed, IsRiverBoostActive ? riverBoostSpeed : 0f, IsWingsActive ? wingsSpeed : 0f);
                    planar = Vector3.ClampMagnitude(planar, limit);
                    if (Time.time < teamBumpUntil) planar = KeepOnWater(planar, projection);
                    body.linearVelocity = new Vector3(planar.x, Mathf.Min(velocity.y, 0f), planar.z);
                    body.AddForce(Vector3.down * rideDownPull, ForceMode.Acceleration);
                    lastPlanarVelocity = planar;
                    velocity = body.linearVelocity;
                }
                else rideSeconds = 0f;
                // Landed on rock or bank instead of water: nothing can move it again. Wedged on the bank right beside the water,
                // it goes back on the water at its own progress (S15P31A206-278: before the first gate the checkpoint was the start
                // line); a fall away from the river (off the sky river, say) still returns to the checkpoint.
                // Stuck means it has not moved half a metre sideways for the whole wait and is not falling: a hull wedged on a bank
                // keeps jittering, so its momentary speed alone never settled below the threshold (S15P31A206-278).
                bool still = Vector3.ProjectOnPlane(body.position - strandedAnchor, Vector3.up).sqrMagnitude < 0.25f && Mathf.Abs(velocity.y) < 1f;
                if (riding || !still) strandedAnchor = body.position;
                strandedSeconds = !riding && still ? strandedSeconds + Time.fixedDeltaTime : 0f;
                if (strandedSeconds >= strandedRecoverySeconds && !HasFinished)
                {
                    strandedSeconds = 0f;
                    if (IsBesideWater(projection)) RecoverWhereStuck(); else RecoverToCourse();
                    return;
                }
            }
            strandedSeconds = afloat ? 0f : strandedSeconds;
            if (afloat) strandedAnchor = body.position;
            pendingLeft = pendingRight = 0;
            UpdateRouteProgress(afloat);
            // A fallback outside the sky river recovery volume, relative to the local water level.
            bool behindLaunch = Vector3.Dot(body.position - TropicalRiverCourse.Center(0), TropicalRiverCourse.Tangent(0)) < -25f
                && projection.Distance < 1f;
            if (body.position.y < surface - 14f || behindLaunch) RecoverToCourse();
        }

        /// <summary>Writes the pitch of the water slope and the yaw of this step in one rotation, so neither overwrites the other.</summary>
        private void ApplyPitch(float target, float yaw)
        {
            pitch = Mathf.Lerp(pitch, target, 1f - Mathf.Exp(-5f * Time.fixedDeltaTime));
            body.MoveRotation(Quaternion.Euler(pitch, yaw, 0f));
        }

        /// <summary>
        /// Planar velocity of a finished hull. It keeps gliding along the finish straight until its origin is
        /// <see cref="finishRunOutDistance"/> beyond the finish plane (the whole hull clear of the line), braking smoothly into the
        /// stop and turning the bow downstream. Once parked, or after the time limit if something holds it up, the drag takes over.
        /// </summary>
        private Vector3 FinishRunOutVelocity(Vector3 planar, ref float yaw)
        {
            if (!finishRunOut) return planar;
            float gateT = TropicalRiverCourse.ParameterAtDistance(CheckpointDistance(RouteCheckpointCount - 1));
            Vector3 downstream = TropicalRiverCourse.Tangent(gateT);
            float remaining = finishRunOutDistance - Vector3.Dot(body.position - TropicalRiverCourse.Center(gateT), downstream);
            if (remaining <= .05f || Time.time - finishedAt > FinishRunOutSeconds)
            {
                finishRunOut = false;
                return Vector3.zero;
            }
            float speed = Mathf.Clamp(Vector3.Dot(planar, downstream), finishRunOutSpeed, Mathf.Max(finishRunOutSpeed, maximumSpeed));
            speed = Mathf.Min(speed, Mathf.Sqrt(2f * FinishRunOutBraking * remaining));
            yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(downstream.x, downstream.z) * Mathf.Rad2Deg, 90f * Time.fixedDeltaTime);
            return downstream * speed;
        }

        /// <summary>
        /// A finished boat is out of the race: the boats still racing pass through it instead of being blocked behind it at the line.
        /// Collisions come back on the restart; a pair stays passable while the other boat is itself still finished.
        /// </summary>
        private void SetGhostForOtherBoats(bool ghost)
        {
            if (ghost == ghostForBoats) return;
            ghostForBoats = ghost;
            var mine = GetComponentsInChildren<Collider>();
            foreach (var other in FindObjectsByType<KeyboardRowingBoat>())
            {
                if (other == this || (!ghost && other.ghostForBoats)) continue;
                foreach (var theirs in other.GetComponentsInChildren<Collider>())
                    foreach (var own in mine)
                        if (own.enabled && theirs.enabled) Physics.IgnoreCollision(own, theirs, ghost);
            }
        }

        public void Restart()
        {
            riverBoostUntil = comboBoostUntil = wingsUntil = -1f; teamBumpUntil = -100f;
            externalStuns.ClearAll();
            SetCrocodileHeld(false);
            ReleaseEscapeConstraints();
            body = Body;
            body.position = startPosition;
            body.rotation = startRotation;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.WakeUp();
            pendingLeft = pendingRight = LeftStrokes = RightStrokes = LeftBackstrokes = RightBackstrokes = LogHits = WallHits = 0;
            leftStrokeTime = rightStrokeTime = stunnedUntil = obstacleImmunityUntil = LastLogHitTime = LastSplashTime = -100f;
            GameAudio.SetFalling(this, false);
            LastWallHitTime = wallHitImmunityUntil = wallReboundUntil = -100f;
            leftStrokeDirection = rightStrokeDirection = StrokeDirection.Forward;
            leftOarFrom = rightOarFrom = leftOarPose = rightOarPose = default;
            lastPlanarVelocity = Vector3.zero;
            rideSeconds = 0f;
            rideContactUntil = -100f;
            pitch = 0f;
            IsAirborne = false;
            startedAt = -1f;
            HasFinished = false;
            finishRunOut = false;
            SetGhostForOtherBoats(false);
            FallRecoveries = EmergencyEscapes = 0;
            escapeHoldUntil = escapeReadyAt = LastRespawnTime = -100f;
            Blink();
            if (CourseMotor != null) CourseMotor.Restart();
            else ResetRouteState();
            Restarted?.Invoke();
        }

        private float StartDistance => TropicalRiverCourse.Project(startPosition).Distance;

        public static bool IsOverRiver(Vector3 position) => TropicalRiverCourse.ContainsWater(position);
        public static float SurfaceAt(Vector3 position) => TropicalRiverCourse.Project(position).SurfaceHeight;

        private static float CheckpointDistance(int index)
        {
            float length = TropicalRiverCourse.ApproximateLength;
            return Mathf.Min((Mathf.Clamp(index, 0, RouteCheckpointCount - 1) + 1) * length / RouteCheckpointCount, length - 4f);
        }

        private void ResetRouteState()
        {
            PassedCheckpoints = 0;
            LastCheckpointIndex = -1;
            routeDistance = Mathf.Min(TropicalRiverCourse.Project(body.position).Distance, CheckpointDistance(0));
            previousPhysicsPosition = body.position;
        }

        /// <summary>Earns every visible checkpoint whose gate the route progress has reached, in order.</summary>
        private void EarnCheckpoints()
        {
            var checkpoints = TropicalRiverCourse.Checkpoints;
            while (LastCheckpointIndex + 1 < checkpoints.Length - 1 && routeDistance >= checkpoints[LastCheckpointIndex + 1].Distance)
            {
                LastCheckpointIndex++;
                CheckpointPassed?.Invoke(LastCheckpointIndex, ElapsedSeconds);
            }
        }

        private void RewindProgress(float distance)
        {
            // Recovery cannot award checkpoints. A return before a previously crossed
            // gate makes the boat cross that gate again, while the race clock continues.
            // A recovery anchor may sit exactly on an already earned gate. A small
            // tolerance avoids putting it infinitesimally beyond an unearned plane
            // because of projection rounding. Min still prevents awarding a gate.
            int before = Mathf.Clamp(Mathf.FloorToInt((distance + 0.1f) * RouteCheckpointCount / TropicalRiverCourse.ApproximateLength), 0, RouteCheckpointCount - 1);
            PassedCheckpoints = Mathf.Min(PassedCheckpoints, before);
            routeDistance = Mathf.Min(distance, NextCheckpointDistance);
            // A respawn point lies just beyond its own gate, so the gate stays earned without firing again.
            LastCheckpointIndex = Mathf.Min(LastCheckpointIndex, Mathf.Min(TropicalRiverCourse.CheckpointIndexAt(distance), TropicalRiverCourse.Checkpoints.Length - 2));
        }

        private void UpdateRouteProgress(bool afloat)
        {
            Vector3 previous = previousPhysicsPosition;
            Vector3 current = body.position;
            previousPhysicsPosition = current;
            if (HasFinished) return;
            bool teleported = Vector3.Distance(previous, current) > Mathf.Max(8f, maximumSpeed * Time.fixedDeltaTime * 4f);
            var global = TropicalRiverCourse.Project(current);
            if (teleported && global.Distance < routeDistance - 3f
                && global.SqrDistance < Mathf.Pow(TropicalRiverCourse.HalfWidth(global.Parameter), 2))
            {
                // An outside teleport (a test or an environment trigger) counts as an out-of-bounds reset.
                RewindProgress(global.Distance);
                FallRecoveries++;
                LastRespawnTime = Time.time;
                Respawned?.Invoke("OUT_OF_BOUNDS", LastCheckpointIndex);
            }
            if (HasFinished || startedAt < 0 || teleported) return;
            // Airborne over the plunge still counts as travelling the course; only a fall beside it does not.
            if (!afloat && global.SqrDistance > Mathf.Pow(TropicalRiverCourse.HalfWidth(global.Parameter), 2)) return;

            // The nearest branch in world space is insufficient on a folded course.
            // Stay near the last earned distance and cross every gate in order.
            var local = TropicalRiverCourse.ProjectRange(current, Mathf.Max(0, routeDistance - 14f), NextCheckpointDistance + 5f);
            if (local.SqrDistance > Mathf.Pow(TropicalRiverCourse.HalfWidth(local.Parameter), 2)) return;
            routeDistance = Mathf.Min(local.Distance, NextCheckpointDistance);
            // Visible gates lie between internal ones, so earn them on every progress update, not only on a crossing.
            EarnCheckpoints();
            float gateDistance = NextCheckpointDistance;
            float gateT = TropicalRiverCourse.ParameterAtDistance(gateDistance);
            Vector3 gate = TropicalRiverCourse.Center(gateT), downstream = TropicalRiverCourse.Tangent(gateT);
            gate.y = 0f;
            Vector3 flatPrevious = new Vector3(previous.x, 0f, previous.z), flatCurrent = new Vector3(current.x, 0f, current.z);
            bool crossed = Vector3.Dot(flatPrevious - gate, downstream) <= 0f
                && Vector3.Dot(flatCurrent - gate, downstream) > 0f
                && Vector3.Dot(flatCurrent - flatPrevious, downstream) > 0f;
            if (!crossed || Mathf.Abs(Vector3.Dot(flatCurrent - gate, TropicalRiverCourse.Right(gateT))) > TropicalRiverCourse.HalfWidth(gateT)) return;
            PassedCheckpoints++;
            routeDistance = local.Distance;
            EarnCheckpoints();
            if (PassedCheckpoints < RouteCheckpointCount) return;
            HasFinished = true;
            routeDistance = TropicalRiverCourse.ApproximateLength;
            finishedAt = Time.time;
            // Do not park on the line: glide on past it and stop being an obstacle for the boats still racing.
            body.angularVelocity = Vector3.zero;
            finishRunOut = true;
            SetGhostForOtherBoats(true);
            // The finish line is the last checkpoint of the race log.
            LastCheckpointIndex = TropicalRiverCourse.Checkpoints.Length - 1;
            CheckpointPassed?.Invoke(LastCheckpointIndex, ElapsedSeconds);
        }

        /// <summary>
        /// A fall or an out-of-bounds exit: back to the respawn point of the last earned checkpoint
        /// (the launch position before the first), without erasing elapsed time or stroke counts.
        /// </summary>
        public void RecoverToCourse()
        {
            if (HasFinished) return;
            if (CourseMotor != null)
            {
                CourseMotor.Recover(0f);
                LastRespawnTime = Time.time;
                FallRecoveries++;
                Respawned?.Invoke("OUT_OF_BOUNDS", LastCheckpointIndex);
                return;
            }
            body = Body;
            int checkpoint = Mathf.Min(LastCheckpointIndex, TropicalRiverCourse.Checkpoints.Length - 2);
            if (checkpoint < 0)
            {
                PlaceAt(startPosition, startRotation, StartDistance);
            }
            else PlaceOnCourse(TropicalRiverCourse.Checkpoints[checkpoint].RespawnDistance);
            FallRecoveries++;
            Respawned?.Invoke("OUT_OF_BOUNDS", LastCheckpointIndex);
        }

        /// <summary>
        /// A raft stuck on a rock or another raft goes back on the water at its earned progress, not to its last checkpoint
        /// (before the first gate that was the start line). The centreline is used unless a rock or the other raft is there;
        /// then a spot to either side (S15P31A206-278).
        /// </summary>
        private void RecoverWhereStuck()
        {
            if (HasFinished) return;
            body = Body;
            float distance = Mathf.Clamp(routeDistance, 0f, TropicalRiverCourse.ApproximateLength);
            float t = TropicalRiverCourse.ParameterAtDistance(distance);
            Vector3 centre = TropicalRiverCourse.CenterAtDistance(distance) + Vector3.up * (floatingHeight + 1f);
            Vector3 right = TropicalRiverCourse.Right(t);
            float surface = TropicalRiverCourse.SurfaceHeight(t);
            Vector3 spot = centre;
            foreach (float side in new[] { 0f, 0.5f, -0.5f })
            {
                Vector3 candidate = centre + right * (side * TropicalRiverCourse.HalfWidth(t));
                if (!IsRecoverySpotBlocked(candidate, surface)) { spot = candidate; break; }
            }
            PlaceAt(spot, Quaternion.LookRotation(TropicalRiverCourse.Tangent(t)), distance);
            FallRecoveries++;
            Respawned?.Invoke("OUT_OF_BOUNDS", LastCheckpointIndex);
        }

        /// <summary>The hull is on the bank or a rock at the water's edge: within a raft's length of the river and near its water level.</summary>
        private bool IsBesideWater(TropicalRiverCourse.RouteProjection projection)
        {
            const float reach = 4f, height = 4f;
            return Mathf.Abs(projection.SignedOffset) <= TropicalRiverCourse.HalfWidth(projection.Parameter) + reach
                && Mathf.Abs(Body.position.y - projection.SurfaceHeight) < height;
        }

        /// <summary>Another raft within a raft's length of the spot, or a rock or bank standing out of the water under it.</summary>
        private bool IsRecoverySpotBlocked(Vector3 spot, float surface)
        {
            const float clearance = 3f, height = 6f;
            foreach (var other in AllBoats)
                if (other != this && other.isActiveAndEnabled && Vector3.ProjectOnPlane(other.Body.position - spot, Vector3.up).magnitude < clearance * 2f) return true;
            // Sweep a raft-wide sphere down to just above the water: only solids standing out of the water are hit.
            Vector3 from = new Vector3(spot.x, surface + height, spot.z);
            foreach (var hit in Physics.SphereCastAll(from, clearance, Vector3.down, height - clearance - 0.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.rigidbody != body) return true;
            return false;
        }

        /// <summary>Puts the stopped boat on the centreline at a travelled distance, facing downstream, and rewinds its progress there.</summary>
        private void PlaceOnCourse(float distance)
        {
            PlaceAt(TropicalRiverCourse.CenterAtDistance(distance) + Vector3.up * (floatingHeight + 1f),
                Quaternion.LookRotation(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(distance))), distance);
        }

        private void PlaceAt(Vector3 position, Quaternion rotation, float distance)
        {
            riverBoostUntil = comboBoostUntil = wingsUntil = -1f; teamBumpUntil = -100f;
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.WakeUp();
            pendingLeft = pendingRight = 0;
            lastPlanarVelocity = Vector3.zero;
            strandedSeconds = rideSeconds = 0f;
            strandedAnchor = position;
            rideContactUntil = -100f;
            pitch = 0f;
            IsAirborne = false;
            RewindProgress(distance);
            previousPhysicsPosition = body.position;
            LastRespawnTime = Time.time;
        }

        private float StrokePulse(float strokeTime) => Mathf.Clamp01(1f - (Time.time - strokeTime) / Mathf.Max(0.01f, strokeAnimationSeconds));

        private float StrokeSwing(OarPose pose) => Mathf.Clamp(-pose.Sweep / Mathf.Max(1f, Mathf.Max(oarCatchSweep, oarFinishSweep)), -1f, 1f);
        private float StrokeLift(OarPose pose) => Mathf.Clamp01(-pose.Dip / Mathf.Max(1f, oarLiftDip));

        /// <summary>
        /// One stroke as a rower makes it, in four phases: the blade lifts and reaches ahead to the
        /// catch, drops in and drives back through the water, lifts out at the finish, then swings
        /// back flat through the air to rest. The reach starts from wherever the oar is, so a stroke
        /// begun mid-animation flows on instead of snapping. A backstroke runs the same path mirrored.
        /// </summary>
        private OarPose EvaluateStroke(float strokeTime, StrokeDirection direction, OarPose from)
        {
            float t = (Time.time - strokeTime) / Mathf.Max(0.01f, strokeAnimationSeconds);
            if (t < 0f || t >= 1f) return default;
            float mirror = direction == StrokeDirection.Backward ? -1f : 1f;
            var catchPose = new OarPose(mirror * oarCatchSweep, -oarLiftDip * 0.35f, 0f);
            float finishSweep = -mirror * oarFinishSweep;
            if (t < ReachEnd)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / ReachEnd);
                OarPose pose = OarPose.Lerp(from, catchPose, u);
                // Clear the water on the way forward.
                pose.Dip -= oarLiftDip * 0.6f * Mathf.Sin(u * Mathf.PI);
                return pose;
            }
            if (t < DriveEnd)
            {
                float u = (t - ReachEnd) / (DriveEnd - ReachEnd);
                // The blade drops in over the first third of the drive and the pull builds up through it.
                float entry = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 3f));
                return new OarPose(Mathf.Lerp(catchPose.Sweep, finishSweep, Mathf.SmoothStep(0f, 1f, u)), Mathf.Lerp(catchPose.Dip, oarDriveDip, entry), 0f);
            }
            if (t < ReleaseEnd)
            {
                float u = Mathf.SmoothStep(0f, 1f, (t - DriveEnd) / (ReleaseEnd - DriveEnd));
                return new OarPose(finishSweep, Mathf.Lerp(oarDriveDip, -oarLiftDip, u), oarFeather * u);
            }
            float back = Mathf.SmoothStep(0f, 1f, (t - ReleaseEnd) / (1f - ReleaseEnd));
            return new OarPose(Mathf.Lerp(finishSweep, 0f, back), Mathf.Lerp(-oarLiftDip, 0f, back), oarFeather * (1f - back));
        }

        /// <summary>Applies the pose in the oar pivot's own axes: the blade lies along local -Z, so X dips it and Y sweeps it along the hull.</summary>
        private static void AnimateOar(Transform oar, Quaternion rest, OarPose pose, float side)
        {
            if (oar == null) return;
            oar.localRotation = rest * Quaternion.Euler(-pose.Dip, -side * pose.Sweep, side * pose.Feather);
        }

        private void OnDestroy() => AllBoats.Remove(this);

        private void OnDisable()
        {
            GameAudio.SetFalling(this, false);
            pendingLeft = pendingRight = 0;
            escapeHoldUntil = -100f;
            wingsUntil = -1f;
            externalStuns.ClearAll();
            SetCrocodileHeld(false);
            ReleaseEscapeConstraints();
            RestoreVisibility();
        }
    }
}
