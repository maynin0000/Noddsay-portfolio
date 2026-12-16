using UnityEngine;
using Noddsay.Gameplay;
using UnityEngine.InputSystem;

namespace Noddsay.Desert
{
    [DefaultExecutionOrder(-200), RequireComponent(typeof(Rigidbody)), DisallowMultipleComponent]
    public sealed class DesertCarpetController : MonoBehaviour, IRowingCourseMotor
    {
        private KeyboardRowingBoat raceBoat;
        public bool CanRow => !IsQuizHeld;
        public float Distance => loopTravel;
        public Vector3 CourseForward => DesertOasisSurface.Tangent(CourseDistance);
        public Vector3 Velocity => transform.forward * Speed + knock;
        public float SurfaceHeight => DesertOasisSurface.Height(CourseDistance);
        public Camera followCamera;
        [Range(1, 2)] public int playerNumber = 1;
        public Key leftKey = Key.A, rightKey = Key.D;
        public Key backLeftKey = Key.Z, backRightKey = Key.C, restartKey = Key.R;
        public Rect HudRect
        {
            get
            {
                Rect view = followCamera ? followCamera.rect : new Rect(0, 0, 1, 1);
                return new Rect(view.x * Screen.width, (1 - view.yMax) * Screen.height,
                    view.width * Screen.width, view.height * Screen.height);
            }
        }
        public Transform leftPaddle, rightPaddle;
        public bool figureEight;
        [Tooltip("Figure-eight only: course distance (m from the north tip) where the lap starts and finishes. The track and its zones stay put.")]
        public float startDistance;
        [Tooltip("Figure-eight only: sideways start slot in metres (+ = right), so a second carpet can start beside this one.")]
        public float startLane;
        [Header("Rowing controls (same defaults as KeyboardRowingBoat)")]
        [SerializeField, Min(0f)] private float strokeSpeed = 1.9f; // 0.95 → 1.9 on 2026-11-06 (S15P31A206-224), same as the river raft
        [SerializeField, Min(0f)] private float backstrokeSpeed = 0.7f;
        [SerializeField, Min(0.1f)] private float maximumSpeed = 8f; // 7.5 → 8 on 2026-11-08 (S15P31A206-226), same as the river raft
        [SerializeField, Min(0.1f)] private float maximumReverseSpeed = 3f;
        [SerializeField, Min(0.05f)] private float strokeCooldown = 0.22f;
        [SerializeField, Min(0f)] private float strokeTurnDegrees = 24f;
        [SerializeField, Min(0f)] private float forwardDrag = 0.35f; // 0.55 → 0.35 on 2026-11-08 (S15P31A206-226): steady rowing reaches top speed, same as the river raft
        [SerializeField, Min(0f)] private float restingDeceleration = 0.3f;
        [SerializeField, Min(0f)] private float turnDrag = 2.5f;
        [Header("Finish run-out")]
        [SerializeField, Min(0f), Tooltip("After the finish the carpet glides on this far, so it never parks on the line in front of the other team. Keep it longer than the hull (4.2 m).")]
        private float finishRunOutDistance = 6f;
        [SerializeField, Min(.1f), Tooltip("Slowest glide speed of the run-out; a faster arrival keeps its speed.")]
        private float finishRunOutSpeed = 3.5f;
        /// <summary>Metres of the finish run-out still to glide; 0 once the finished carpet has parked beyond the line.</summary>
        private float finishRunOutLeft;
        [Header("Bouncing off lane edges and obstacles (S15P31A206-255, like the river raft; no stun)")]
        [SerializeField, Range(0f, 1f), Tooltip("Fraction of the approach speed thrown back along the wall normal.")]
        private float wallBounce = 0.55f;
        [SerializeField, Range(0f, 1f), Tooltip("Fraction of the speed along the wall lost in the scrape.")]
        private float wallFriction = 0.5f;
        [SerializeField, Min(0f), Tooltip("Slower approaches slide along the wall instead of bouncing.")]
        private float wallBounceMinimumSpeed = 0.5f;
        [SerializeField, Min(0f), Tooltip("A bounce pushes the carpet off the wall at least this fast (never faster than it arrived).")]
        private float wallReboundMinimumSpeed = 3f;
        [SerializeField, Min(0f), Tooltip("Decay per second of the knock-back that carries the rebound away from the wall (3 m/s travels about 2 m).")]
        private float knockDrag = 1.5f;
        [SerializeField, Min(0f), Tooltip("The nose turns away from the wall until it runs along it (plus 10 degrees), at most this far, so rowing on does not ram the wall again.")]
        private float wallHitTurnDegrees = 60f;
        [Header("Paddle stroke: reach to the catch, drive back, lift out, recover")]
        [SerializeField, Min(.1f)] private float strokeSeconds = .7f;
        // Kept within the riders' reach: the hands stay on the shaft through the whole stroke.
        [SerializeField] private float catchSweep = 28f, finishSweep = 30f, driveDip = 15f, liftDip = 13f;
        public float Speed { get; private set; }
        public bool IsQuizHeld { get; private set; }
        /// <summary>True while the shared race holds this carpet: during preparation and after the race has ended.</summary>
        public bool IsRaceStopped => raceBoat != null && !raceBoat.enabled;
        public event System.Action Restarted;
        public bool Finished { get; private set; }
        public int BoundaryHits { get; private set; }
        public int ObstacleHits { get; private set; }
        public float Progress => figureEight ? Mathf.Clamp01(loopTravel / DesertLoopCourse.Length)
            : Mathf.InverseLerp(8, DesertCourse.Length, transform.position.z);
        public float CourseDistance => Mathf.Repeat(StartDistance + loopTravel, DesertLoopCourse.Length);
        public float Elapsed => startedAt < 0 ? 0 : (Finished ? finishedAt : Time.time) - startedAt;
        public float LeftPulse => Pulse(leftAt);
        public float RightPulse => Pulse(rightAt);
        /// <summary>-1 with the blade reached forward at the catch, +1 at the end of the drive, 0 at rest.</summary>
        public float LeftSwing => Swing(leftPose);
        public float RightSwing => Swing(rightPose);
        private float StartDistance => figureEight ? Mathf.Repeat(startDistance, DesertLoopCourse.Length) : 0;

        private struct PaddlePose
        {
            public float Sweep, Dip;
            public PaddlePose(float sweep, float dip) { Sweep = sweep; Dip = dip; }
        }
        private PaddlePose leftFrom, rightFrom, leftPose, rightPose;

        private Rigidbody body;
        private Vector3 startPosition;
        private Quaternion leftRest, rightRest;
        private float yaw, turnVelocity;
        // Planar knock-back after a bounce, on top of the rowing speed along the heading; it decays with knockDrag.
        private Vector3 knock;
        // Sum of the away-from-obstacle normals met in one MoveSafely call.
        private Vector3 contactNormal;
        private float leftAt = -100, rightAt = -100, startedAt = -1, finishedAt;
        private float leftDirection = 1, rightDirection = 1;
        private readonly RaycastHit[] hits = new RaycastHit[128];
        private readonly Collider[] overlaps = new Collider[128];
        private BoxCollider hull;
        private const float CollisionSkin = 0.04f;
        // Pond measure of the sand rim's outer line. Inside the 1.1 rim where Obstacle lets the shoulders and dunes pass,
        // with room for the hull's half width; the ground there stays under 0.45 m above the water.
        private const float ShoreRim = 1.08f;
        // Pond measure where the sand starts dipping toward the water (DesertGroundedOasisBuilder.BasinHeight).
        private const float PondBasin = 1.4f;
        private Font font;
        private GUIStyle label, title;
        private ParticleSystem[] sandTrails;
        private int loopSample;
        private float loopTravel, loopPrevious;

        private void Awake()
        {
            AllCarpets.Add(this);
            raceBoat = GetComponent<KeyboardRowingBoat>();
            body = GetComponent<Rigidbody>();
            hull = GetComponent<BoxCollider>();
            if (hull == null) hull = gameObject.AddComponent<BoxCollider>();
            // Protect the curled carpet and seated riders, not just the thin original deck.
            hull.center = new Vector3(0, 1.2f, 0);
            hull.size = new Vector3(4.6f, 2.8f, 4.2f);
            if (followCamera == null) followCamera = Camera.main;
            startPosition = transform.position;
            if (leftPaddle != null) leftRest = leftPaddle.localRotation;
            if (rightPaddle != null) rightRest = rightPaddle.localRotation;
            Restart();
            sandTrails = GetComponentsInChildren<ParticleSystem>();
        }

        public bool Stroke(bool left, bool backward = false)
        {
            if (!isActiveAndEnabled || Finished || IsQuizHeld || Time.time - (left ? leftAt : rightAt) < strokeCooldown) return false;
            if (startedAt < 0) startedAt = Time.time;
            float direction = backward ? -1 : 1;
            // A new stroke reaches on from wherever the paddle is, so quick strokes flow instead of snapping.
            if (left) { leftAt = Time.time; leftDirection = direction; leftFrom = leftPose; }
            else { rightAt = Time.time; rightDirection = direction; rightFrom = rightPose; }
            Speed = Mathf.Clamp(Speed + direction * (backward ? backstrokeSpeed : strokeSpeed),
                -maximumReverseSpeed, maximumSpeed);
            turnVelocity += (left ? 1 : -1) * direction * strokeTurnDegrees;
            return true;
        }

        public void SetQuizHeld(bool held)
        {
            IsQuizHeld = held;
            if (!held) return;
            Speed = turnVelocity = 0;
            knock = Vector3.zero;
            leftAt = rightAt = -100;
            leftFrom = rightFrom = leftPose = rightPose = default;
        }

        private void Update()
        {
            foreach (var trail in sandTrails)
            {
                var emission = trail.emission;
                bool overWater = figureEight && DesertOasisSurface.PondMeasure(transform.position) < 1f;
                emission.rateOverTime = overWater ? 0f : Mathf.Abs(Speed) * 10f;
            }
            if (raceBoat != null) return;
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard[restartKey].wasPressedThisFrame) Restart();
            if (keyboard[leftKey].wasPressedThisFrame) Stroke(true);
            if (keyboard[rightKey].wasPressedThisFrame) Stroke(false);
            if (keyboard[backLeftKey].wasPressedThisFrame) Stroke(true, true);
            if (keyboard[backRightKey].wasPressedThisFrame) Stroke(false, true);
        }

        private void FixedUpdate()
        {
            if (raceBoat != null) return;
            Move();
        }

        /// <summary>This step flies on wings: obstacles other than the sphinx gate and the other carpet are passed through.</summary>
        private bool flying;

        public void Step(float boostSpeed, bool stopped, bool followRoute)
        {
            // The race reports a finished carpet as stopped, but it still glides clear of the line first.
            if (Finished) { Move(); return; }

            flying = followRoute && !stopped;
            if (stopped) { Speed = turnVelocity = 0; knock = Vector3.zero; return; }
            if (boostSpeed > 0) Speed = boostSpeed;
            if (followRoute && figureEight) SteerAlongLoop();
            Move();
        }

        /// <summary>Wings route following: look-ahead along the loop, lane kept this far inside the road edge, heading turn rate.</summary>
        private const float WingsLookAhead = 8f, WingsEdgeMargin = 3.5f, WingsTurnDegreesPerSecond = 270f;
        /// <summary>Passing another carpet on wings: look this far ahead (and this far behind, while alongside); lane gap between centres.</summary>
        private const float WingsAvoidAhead = 15f, WingsAvoidBehind = 5f, WingsPassClearance = 5.6f;
        private static readonly System.Collections.Generic.List<DesertCarpetController> AllCarpets = new System.Collections.Generic.List<DesertCarpetController>();

        /// <summary>
        /// A carpet ahead (or alongside) in the aimed lane is passed beside it, on the side nearer the current lane, when the road leaves
        /// room; otherwise the lane is kept and the flight meets it. Distances are along the loop, so the other branch at the figure-eight
        /// crossing is never mistaken for a carpet ahead.
        /// </summary>
        private float WingsPassingLane(float distance, float lane, float half)
        {
            float length = DesertLoopCourse.Length;
            foreach (var other in AllCarpets)
            {
                if (other == this || other == null || !other.figureEight || !other.gameObject.activeInHierarchy) continue;
                DesertLoopCourse.Project(other.body.position, other.loopSample, out float theirs, out Vector3 theirCenter);
                float gap = Mathf.Repeat(theirs - distance + length * .5f, length) - length * .5f;
                if (gap < -WingsAvoidBehind || gap > WingsAvoidAhead) continue;
                float offset = Vector3.Dot(other.body.position - theirCenter, DesertLoopCourse.Right(theirs));
                if (Mathf.Abs(offset - lane) >= WingsPassClearance) continue;
                float left = offset - WingsPassClearance, right = offset + WingsPassClearance;
                bool leftFits = left >= -half, rightFits = right <= half;
                if (leftFits && (!rightFits || lane - left <= right - lane)) lane = left;
                else if (rightFits) lane = right;
            }
            return lane;
        }

        /// <summary>
        /// Wings: turns the heading towards the point <see cref="WingsLookAhead"/> metres down the loop on the current lane (clamped clear
        /// of the road edge), so a flight follows the route whatever the heading was. Strokes do not steer meanwhile.
        /// </summary>
        private void SteerAlongLoop()
        {
            DesertLoopCourse.Project(body.position, loopSample, out float distance, out Vector3 center);
            float half = Mathf.Max(0f, DesertLoopCourse.Width(distance) - WingsEdgeMargin);
            float lane = Mathf.Clamp(Vector3.Dot(body.position - center, DesertLoopCourse.Right(distance)), -half, half);
            lane = WingsPassingLane(distance, lane, half);
            float ahead = distance + WingsLookAhead;
            Vector3 target = DesertLoopCourse.At(ahead) + DesertLoopCourse.Right(ahead) * lane;
            Vector3 flat = Vector3.ProjectOnPlane(target - body.position, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) return;
            float routeYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            yaw = Mathf.MoveTowardsAngle(yaw, routeYaw, WingsTurnDegreesPerSecond * Time.fixedDeltaTime);
            turnVelocity = 0;
        }

        private void Move()
        {
            if (IsQuizHeld) return;
            float dt = Time.fixedDeltaTime;
            if (Finished)
            {
                if (finishRunOutLeft <= .05f) { Speed = turnVelocity = 0; return; }
                // Brake smoothly into the stop and straighten along the course; rowing no longer steers.
                Speed = Mathf.Min(Mathf.Clamp(Speed, finishRunOutSpeed, Mathf.Max(finishRunOutSpeed, maximumSpeed)), Mathf.Sqrt(8f * finishRunOutLeft));
                finishRunOutLeft -= Speed * dt;
                turnVelocity = 0;
                knock = Vector3.zero;
                if (figureEight)
                {
                    Vector3 along = DesertOasisSurface.Tangent(CourseDistance);
                    yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg, 90f * dt);
                }
            }
            yaw += turnVelocity * dt;
            turnVelocity *= Mathf.Exp(-turnDrag * dt);
            // Match the river boat's drag and full stop; slope only changes the carpet's height/pitch.
            Speed *= Mathf.Exp(-forwardDrag * dt);
            Speed = Mathf.MoveTowards(Speed, 0, restingDeceleration * dt);
            knock *= Mathf.Exp(-knockDrag * dt);
            if (knock.sqrMagnitude < 0.0025f) knock = Vector3.zero;
            Vector3 move = (Quaternion.Euler(0, yaw, 0) * Vector3.forward * Speed + knock) * dt;
            Vector3 next = body.position + move;
            if (figureEight)
            {
                MoveLoop(next);
                return;
            }
            next.z = Mathf.Max(5f, next.z);
            float center = DesertCourse.CenterX(next.z);
            float offset = next.x - center;
            if (Mathf.Abs(offset) > DesertCourse.HalfWidth - 2.5f)
            {
                next.x = center + Mathf.Sign(offset) * (DesertCourse.HalfWidth - 2.5f);
                BounceOff(-Vector3.right * Mathf.Sign(offset));
                BoundaryHits++;
                GameplayLogRecorder.Touch(raceBoat,null,"TERRAIN","desert-course-boundary");
            }
            next.y = DesertCourse.Ground(next.x, next.z) + 0.8f + Mathf.Sin(Time.time * 2.3f) * 0.06f;
            next = MoveSafely(next, Quaternion.Euler(Mathf.Sin(Time.time * 1.5f) * 0.7f, yaw,
                Mathf.Clamp(-turnVelocity * 0.12f, -5f, 5f)));
            if (!Finished && next.z >= DesertCourse.Length)
            {
                Finished = true;
                finishedAt = Time.time;
                finishRunOutLeft = finishRunOutDistance;
            }
        }

        private void MoveLoop(Vector3 next)
        {
            loopSample = DesertLoopCourse.Project(next, loopSample, out float distance, out Vector3 center);
            Vector3 right = DesertLoopCourse.Right(distance);
            float offset = Vector3.Dot(next - center, right);
            float limit = DesertLoopCourse.Width(distance) - 2.5f;
            bool nearWater = Mathf.Abs(body.position.y - DesertOasisSurface.WaterLevel) < 4f;
            float pondMeasure = DesertOasisSurface.PondMeasure(next);
            bool onWater = nearWater && pondMeasure <= 1f;
            // The low sand rim around the water is open too, so cutting the bend into the pond is not pinned on the lane
            // edge just short of the water. Off the lane the carpet is held on the rim's outer line instead.
            bool onShore = nearWater && pondMeasure <= ShoreRim;
            if (!onShore && Mathf.Abs(offset) > limit)
            {
                // Take back only the part of the move past the edge. Snapping to centre + right * limit also dropped the
                // along-course part wherever the sampled centre line bends, which slid a carpet on the inside of a bend backwards.
                Vector3 roadEdge = next - right * (offset - Mathf.Sign(offset) * limit);
                if (nearWater && DesertOasisSurface.PondMeasure(body.position) <= 1.1f)
                {
                    Vector3 shoreEdge = DesertOasisSurface.PondCenter
                        + (next - DesertOasisSurface.PondCenter) * (ShoreRim / pondMeasure);
                    if (Vector3.ProjectOnPlane(shoreEdge - next, Vector3.up).sqrMagnitude
                        < Vector3.ProjectOnPlane(roadEdge - next, Vector3.up).sqrMagnitude)
                        roadEdge = shoreEdge;
                }
                Vector3 away = Vector3.ProjectOnPlane(roadEdge - next, Vector3.up);
                next = roadEdge;
                // Where the sand dips into the pond the edge only guides the carpet, so cutting the bend slides on into the water.
                // Elsewhere the carpet bounces back off the lane edge instead of losing speed against it (S15P31A206-255).
                if (!(nearWater && DesertOasisSurface.PondMeasure(body.position) <= PondBasin))
                    BounceOff(away.sqrMagnitude > 1e-6f ? away : -right * Mathf.Sign(offset));
                BoundaryHits++;
                GameplayLogRecorder.Touch(raceBoat,null,"TERRAIN",onShore?"desert-shore-boundary":"desert-course-boundary");
            }
            next.y = (onWater ? DesertOasisSurface.WaterLevel : DesertOasisSurface.Height(distance))
                + 0.8f + Mathf.Sin(Time.time * 2.3f) * 0.06f;
            Vector3 tangent = onWater ? Vector3.ProjectOnPlane(DesertOasisSurface.Tangent(distance), Vector3.up)
                : DesertOasisSurface.Tangent(distance);
            float pitch = -Mathf.Atan2(tangent.y, new Vector2(tangent.x, tangent.z).magnitude) * Mathf.Rad2Deg;
            next = MoveSafely(next, Quaternion.Euler(pitch + Mathf.Sin(Time.time * 1.5f) * 0.7f, yaw,
                Mathf.Clamp(-turnVelocity * 0.12f, -5f, 5f)));
            // Count only movement that survived collision resolution.
            loopSample = DesertLoopCourse.Project(next, loopSample, out distance, out _);
            float delta = distance - loopPrevious;
            if (delta > DesertLoopCourse.Length * 0.5f) delta -= DesertLoopCourse.Length;
            if (delta < -DesertLoopCourse.Length * 0.5f) delta += DesertLoopCourse.Length;
            loopTravel += delta;
            loopPrevious = distance;
            if (!Finished && loopTravel >= DesertLoopCourse.Length - 0.5f)
            {
                Finished = true;
                finishedAt = Time.time;
                finishRunOutLeft = finishRunOutDistance;
            }
        }

        private Vector3 HullCenter(Vector3 position, Quaternion rotation) =>
            position + rotation * Vector3.Scale(hull.center, transform.lossyScale);

        private Vector3 HullExtents => Vector3.Scale(hull.size * 0.5f, transform.lossyScale);

        // A finished carpet is out of the race: it does not block the carpets still racing, nor do they block its run-out.
        private bool PassableCarpet(Collider other) =>
            other.GetComponentInParent<DesertCarpetController>() is DesertCarpetController carpet && (Finished || carpet.Finished);

        private bool Obstacle(Collider other) => other != null && !other.transform.IsChildOf(transform) && !CourseSurface(other)
            && !PassableCarpet(other)
            && (!(other.GetComponentInParent<SphinxPassageGate>() is SphinxPassageGate gate) || gate.Blocks(this))
            // On wings the carpet flies through rocks, chests and walls; the sphinx gate (above) and the other team's carpet still block.
            && (!flying || other.GetComponentInParent<SphinxPassageGate>() != null || other.GetComponentInParent<DesertCarpetController>() != null)
            && !(Mathf.Abs(body.position.y - DesertOasisSurface.WaterLevel) < 4f
                && DesertOasisSurface.PondMeasure(body.position) < 1.1f
                && (other.name == "Sand shoulder 1" || other.name == "Sand shoulder -1"
                    || other.name == "Sand road and sculpted dunes"));

        // The road itself never blocks: the carpet's height follows the course, and its flat hull dips into the deck where
        // the road twists on the steep cave bend. The low sand banks along the edges are part of the road too.
        private static bool CourseSurface(Collider other) =>
            other.name == "Eight road deck" || other.name == "Eight left parapet" || other.name == "Eight right parapet";

        private bool Separate(ref Vector3 position, Quaternion rotation, bool apply)
        {
            bool blocked = false;
            int count = Physics.OverlapBoxNonAlloc(HullCenter(position, rotation), HullExtents, overlaps,
                rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = overlaps[i];
                if (!Obstacle(other) || !Physics.ComputePenetration(hull, position, rotation,
                    other, other.transform.position, other.transform.rotation, out Vector3 normal, out float depth)) continue;
                // Course height is prescribed separately; do not turn sloped road contacts into walls.
                Vector3 flat = Vector3.ProjectOnPlane(normal, Vector3.up);
                if (depth < 0.001f) continue;
                if (flat.sqrMagnitude < 0.25f)
                {
                    // Deep inside a chest the shortest escape can point up. The carpet stays on
                    // its course height, so separate horizontally instead; floor/ceiling contacts stay ignored.
                    var bounds = other.bounds;
                    if (!(other is BoxCollider) || bounds.size.y < 0.6f
                        || bounds.max.y <= position.y + 0.3f || bounds.min.y >= HullCenter(position, rotation).y) continue;
                    Vector3 escape = HorizontalBoxEscape(position, rotation, bounds);
                    blocked = true;
                    contactNormal += escape.normalized;
                    GameplayLogRecorder.Touch(raceBoat,other.transform);
                    if (apply) position += escape;
                    continue;
                }
                blocked = true;
                contactNormal += flat.normalized;
                GameplayLogRecorder.Touch(raceBoat,other.transform);
                if (apply) position += flat.normalized * (depth / flat.magnitude + CollisionSkin);
            }
            return blocked;
        }

        private Vector3 HorizontalBoxEscape(Vector3 position, Quaternion rotation, Bounds obstacle)
        {
            Vector3 extents = HullExtents;
            Vector3 x = rotation * Vector3.right * extents.x;
            Vector3 y = rotation * Vector3.up * extents.y;
            Vector3 z = rotation * Vector3.forward * extents.z;
            Vector3 delta = HullCenter(position, rotation) - obstacle.center;
            // Separating the projected world bounds is conservative even for a rotated chest.
            float dx = Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x) + obstacle.extents.x - Mathf.Abs(delta.x);
            float dz = Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z) + obstacle.extents.z - Mathf.Abs(delta.z);
            return dx < dz
                ? Vector3.right * (delta.x < 0 ? -1 : 1) * (dx + CollisionSkin)
                : Vector3.forward * (delta.z < 0 ? -1 : 1) * (dz + CollisionSkin);
        }

        private Vector3 MoveSafely(Vector3 target, Quaternion rotation)
        {
            Vector3 position = body.position, move = target - position;
            bool blocked = false;
            contactNormal = Vector3.zero;
            // Recover a loaded/rotated overlap before casting; a cast cannot reliably escape an initial overlap.
            for (int i = 0; i < 6; i++)
            {
                if (!Separate(ref position, body.rotation, true)) break;
                blocked = true;
            }
            Vector3 probe = position;
            if (Separate(ref probe, rotation, false))
            {
                // Hold this frame's turn but keep the turn going: after a bounce off a lane edge the nose must still swing away
                // once the knock-back has moved the hull clear (zeroing it pinned the carpet nose-first on the edge, S15P31A206-255).
                rotation = body.rotation;
                yaw = rotation.eulerAngles.y;
                blocked = true;
            }
            for (int pass = 0; pass < 2 && move.sqrMagnitude > 0.000001f; pass++)
            {
                float length = move.magnitude, nearest = length + CollisionSkin;
                Vector3 wall = Vector3.zero;
                Collider contact = null;
                int count = Physics.BoxCastNonAlloc(HullCenter(position, rotation), HullExtents,
                    move / length, hits, rotation, nearest, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var hit = hits[i];
                    if (!Obstacle(hit.collider) || Mathf.Abs(hit.normal.y) > 0.86f
                        || Vector3.Dot(move, hit.normal) >= -0.00001f || hit.distance >= nearest) continue;
                    nearest = hit.distance;
                    wall = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
                    contact = hit.collider;
                }
                if (wall == Vector3.zero) { position += move; break; }
                GameplayLogRecorder.Touch(raceBoat,contact.transform);
                contactNormal += wall;
                float travel = Mathf.Clamp(nearest - CollisionSkin, 0, length);
                position += move / length * travel;
                move = Vector3.ProjectOnPlane(move * (1 - travel / length), wall);
                blocked = true;
            }
            if (blocked)
            {
                bool moving = Mathf.Abs(Speed) > .1f || knock.sqrMagnitude > .01f;
                // Bounce back off a rock or chest like the river raft instead of stopping dead (S15P31A206-255).
                BounceOff(contactNormal);
                if (moving && raceBoat) raceBoat.ReportCourseCollision();
                ObstacleHits++;
            }
            body.MovePosition(position);
            body.MoveRotation(rotation);
            return position;
        }

        /// <summary>
        /// The carpet hit a lane edge or an obstacle (S15P31A206-255): like the river raft it bounces off instead of stopping or losing
        /// speed against the wall. Part of the approach speed is thrown back along <paramref name="away"/> (the wall normal, pointing back
        /// onto the course), part of the speed along the wall is kept and the nose turns away from the wall. A slow approach only slides
        /// along. No stun: the crew can row again at once.
        /// </summary>
        private void BounceOff(Vector3 away)
        {
            away = Vector3.ProjectOnPlane(away, Vector3.up);
            if (away.sqrMagnitude < 1e-6f) { Speed = 0; knock = Vector3.zero; return; }
            away.Normalize();
            Vector3 heading = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            Vector3 velocity = heading * Speed + knock;
            float approach = -Vector3.Dot(velocity, away);
            if (approach <= 0f) return; // already moving off the wall
            Vector3 along = velocity + away * approach;
            bool bounce = approach >= wallBounceMinimumSpeed;
            float rebound = bounce ? Mathf.Max(approach * wallBounce, Mathf.Min(wallReboundMinimumSpeed, approach)) : 0f;
            Vector3 next = away * rebound + along * (bounce ? 1f - wallFriction : 1f);
            // The part along the heading stays rowing speed (never backwards); the rest is knock-back that decays.
            Speed = Mathf.Max(0f, Vector3.Dot(next, heading));
            knock = next - heading * Speed;
            if (!bounce) return;
            // Turn the nose until it runs along the wall: the turn the drag lets turnVelocity integrate to is the angle into the wall + 10.
            float into = Mathf.Asin(Mathf.Clamp(-Vector3.Dot(heading, away), -1f, 1f)) * Mathf.Rad2Deg;
            float side = Vector3.Cross(heading, away).y;
            if (into > 0f && Mathf.Abs(side) > .05f)
                turnVelocity = Mathf.Sign(side) * Mathf.Min(into + 10f, wallHitTurnDegrees) * Mathf.Max(turnDrag, .1f);
        }

        private static float Pulse(float at)
        {
            float t = (Time.time - at) / 0.65f;
            return t >= 0 && t <= 1 ? Mathf.Sin(t * Mathf.PI) : 0;
        }

        private float Swing(PaddlePose pose) => Mathf.Clamp(-pose.Sweep / Mathf.Max(1f, Mathf.Max(catchSweep, finishSweep)), -1f, 1f);

        // Same four phases as the river canoe's oars (KeyboardRowingBoat.EvaluateStroke); a backstroke mirrors the path.
        private PaddlePose EvaluateStroke(float at, float direction, PaddlePose from)
        {
            float t = (Time.time - at) / strokeSeconds;
            if (t < 0f || t >= 1f) return default;
            var catchPose = new PaddlePose(direction * catchSweep, -liftDip * .35f);
            float finish = -direction * finishSweep;
            if (t < .15f)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / .15f);
                return new PaddlePose(Mathf.Lerp(from.Sweep, catchPose.Sweep, u),
                    Mathf.Lerp(from.Dip, catchPose.Dip, u) - liftDip * .6f * Mathf.Sin(u * Mathf.PI));
            }
            if (t < .6f)
            {
                float u = (t - .15f) / .45f, entry = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 3f));
                return new PaddlePose(Mathf.Lerp(catchPose.Sweep, finish, Mathf.SmoothStep(0f, 1f, u)), Mathf.Lerp(catchPose.Dip, driveDip, entry));
            }
            if (t < .72f) return new PaddlePose(finish, Mathf.Lerp(driveDip, -liftDip, Mathf.SmoothStep(0f, 1f, (t - .6f) / .12f)));
            float back = Mathf.SmoothStep(0f, 1f, (t - .72f) / .28f);
            return new PaddlePose(Mathf.Lerp(finish, 0f, back), Mathf.Lerp(-liftDip, 0f, back));
        }

        private void LateUpdate()
        {
            if (raceBoat != null) return;
            leftPose = EvaluateStroke(leftAt, leftDirection, leftFrom);
            rightPose = EvaluateStroke(rightAt, rightDirection, rightFrom);
            // The blade lies along the pivot's local -Z: X dips it, Y sweeps it along the carpet (left side -1, right +1).
            if (leftPaddle != null) leftPaddle.localRotation = leftRest * Quaternion.Euler(-leftPose.Dip, leftPose.Sweep, 0);
            if (rightPaddle != null) rightPaddle.localRotation = rightRest * Quaternion.Euler(-rightPose.Dip, -rightPose.Sweep, 0);
            if (followCamera == null) return;
            Vector3 forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            Vector3 target = transform.position - forward * 9.5f + Vector3.up * 4.6f;
            Vector3 look = transform.position + forward * 8f + Vector3.up * 0.6f;
            if (figureEight)
            {
                DesertLoopCourse.Project(target, loopSample, out float cameraDistance, out _);
                DesertLoopCourse.Project(look, loopSample, out float lookDistance, out _);
                target.y = DesertOasisSurface.Height(cameraDistance) + 5.4f;
                look.y = DesertOasisSurface.Height(lookDistance) + 1.4f;
            }
            followCamera.transform.position = Vector3.Lerp(followCamera.transform.position, target, 1f - Mathf.Exp(-5f * Time.deltaTime));
            followCamera.transform.rotation = Quaternion.Slerp(followCamera.transform.rotation,
                Quaternion.LookRotation(look - followCamera.transform.position),
                1f - Mathf.Exp(-6f * Time.deltaTime));
        }

        public void Restart()
        {
            IsQuizHeld = false;
            body = GetComponent<Rigidbody>();
            body.position = startPosition;
            yaw = Mathf.Atan2(DesertCourse.CenterX(startPosition.z + 1) - DesertCourse.CenterX(startPosition.z), 1) * Mathf.Rad2Deg;
            float pitch = 0f;
            if (figureEight)
            {
                float start = StartDistance;
                loopSample = 0;
                while (loopSample + 1 < DesertLoopCourse.Samples && DesertLoopCourse.Distances[loopSample + 1] <= start) loopSample++;
                loopTravel = 0;
                loopPrevious = start;
                float lane = Mathf.Clamp(startLane, -(DesertLoopCourse.Width(start) - 2.5f), DesertLoopCourse.Width(start) - 2.5f);
                body.position = DesertOasisSurface.Position(start) + DesertLoopCourse.Right(start) * lane + Vector3.up * 0.8f;
                Vector3 direction = DesertOasisSurface.Tangent(start);
                yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                pitch = -Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg;
            }
            body.rotation = Quaternion.Euler(pitch, yaw, 0);
            Speed = turnVelocity = 0;
            knock = Vector3.zero;
            leftAt = rightAt = -100;
            leftFrom = rightFrom = leftPose = rightPose = default;
            startedAt = -1;
            Finished = false;
            finishRunOutLeft = 0;
            BoundaryHits = ObstacleHits = 0;
            if (followCamera != null)
            {
                Vector3 forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                Vector3 target = body.position - forward * 9.5f + Vector3.up * 4.6f;
                Vector3 look = body.position + forward * 8f + Vector3.up * 0.6f;
                if (figureEight)
                {
                    DesertLoopCourse.Project(target, loopSample, out float cameraDistance, out _);
                    DesertLoopCourse.Project(look, loopSample, out float lookDistance, out _);
                    target.y = DesertOasisSurface.Height(cameraDistance) + 5.4f;
                    look.y = DesertOasisSurface.Height(lookDistance) + 1.4f;
                }
                followCamera.transform.position = target;
                followCamera.transform.LookAt(look);
            }
            Restarted?.Invoke();
        }

        public Vector3 CameraPosition(float distance, float height)
        {
            Vector3 target = transform.position - transform.forward * distance + Vector3.up * height;
            DesertLoopCourse.Project(target, loopSample, out float along, out _);
            target.y = Mathf.Max(target.y, DesertOasisSurface.Height(along) + 2.4f);
            return target;
        }

        public void Recover(float setback)
        {
            loopTravel = Mathf.Max(0, loopTravel - setback);
            loopPrevious = CourseDistance;
            loopSample = 0;
            while (loopSample + 1 < DesertLoopCourse.Samples && DesertLoopCourse.Distances[loopSample + 1] <= loopPrevious) loopSample++;
            Vector3 forward = DesertOasisSurface.Tangent(loopPrevious);
            yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            float lane = Mathf.Clamp(startLane, -(DesertLoopCourse.Width(loopPrevious) - 2.5f), DesertLoopCourse.Width(loopPrevious) - 2.5f);
            body.position = DesertOasisSurface.Position(loopPrevious) + DesertLoopCourse.Right(loopPrevious) * lane + Vector3.up * .8f;
            body.rotation = Quaternion.LookRotation(forward, Vector3.up);
            Speed = turnVelocity = 0;
            knock = Vector3.zero;
        }

        private void OnGUI()
        {
            if (raceBoat != null) return;
            if (label == null)
            {
                font = KoreanGuiFont.Create(20);
                label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 18, alignment = TextAnchor.MiddleCenter };
                title = new GUIStyle(label) { fontSize = 26, fontStyle = FontStyle.Bold };
            }
            Rect area = HudRect;
            GUI.BeginGroup(area);
            label.fontSize = area.width < 700 ? 14 : 18;
            title.fontSize = area.width < 700 ? 20 : 26;
            GUI.Label(new Rect(12, 10, area.width - 24, 34), $"{playerNumber}P  ·  태양의 길", title);
            GUI.Label(new Rect(12, 46, area.width - 24, 30), $"{Elapsed:00.0}초   ·   {Progress:P0}", label);
            GUI.Label(new Rect(8, area.height - 68, area.width - 16, 30),
                $"{leftKey} / {rightKey} 젓기    {backLeftKey} / {backRightKey} 뒤로 젓기", label);
            GUI.Label(new Rect(8, area.height - 38, area.width - 16, 30), $"{restartKey} 다시 시작", label);
            if (Finished) GUI.Label(new Rect(0, area.height * .35f, area.width, 100),
                $"코스 완주!  {Elapsed:0.0}초\n{restartKey} 다시 출발", title);
            GUI.EndGroup();
        }

        private void OnDestroy()
        {
            AllCarpets.Remove(this);
            KoreanGuiFont.Release(font);
        }
    }
}
