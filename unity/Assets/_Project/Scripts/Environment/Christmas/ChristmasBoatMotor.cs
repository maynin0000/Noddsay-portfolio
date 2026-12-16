using Noddsay.Gameplay;
using UnityEngine;

namespace Noddsay.Christmas
{
    [DefaultExecutionOrder(-200), RequireComponent(typeof(Rigidbody)), DisallowMultipleComponent]
    public sealed class ChristmasBoatMotor : MonoBehaviour, IRowingCourseMotor
    {
        [SerializeField] private float startLane;
        private Rigidbody body;
        private KeyboardRowingBoat boat;
        private float distance, yaw, turnSpeed, parkLane, spinLeft, leftAt = -100f, rightAt = -100f;
        /// <summary>A snowball hit: the sled spins two full turns while the crew is dazed, then faces where it was heading.</summary>
        private const float KnockSpinDegrees = 720f, KnockSpinRate = 540f, KnockDazeSeconds = 2.6f;
        private readonly RaycastHit[] hits = new RaycastHit[16];
        public float Progress => Mathf.InverseLerp(ChristmasCourse.Start, ChristmasCourse.Finish, distance);
        public float Distance => distance - ChristmasCourse.Start;
        public float Speed { get; private set; }
        public bool Finished { get; private set; }
        public bool CanRow => isActiveAndEnabled && !Finished;
        public Vector3 CourseForward => ChristmasCourse.Forward(distance);
        public Vector3 Velocity => transform.forward * Speed;
        public float SurfaceHeight => ChristmasCourse.Surface;
        /// <summary>Course distance of the sled, on the same scale as <see cref="ChristmasCourse.At"/>.</summary>
        public float CourseDistance => distance;
        /// <summary>Lane offset of the sled now, metres right of the centre line.</summary>
        public float Lane => Vector3.Dot(body.position - ChristmasCourse.At(distance), ChristmasCourse.Right(distance));
        /// <summary>Furthest lane offset the sled may take either side of the centre line.</summary>
        public const float LaneLimit = ChristmasCourse.HalfWidth - 2.8f;
        /// <summary>Snowman throws that hit this crew in the face.</summary>
        public int Splashes { get; private set; }

        /// <summary>
        /// A snowman's snowball hit the crew in the face: a light penalty, no daze or spin. The sled slows right down
        /// and the HUD flashes; the team camera shows the snow splat (<see cref="ChristmasSnowmanThrows"/>).
        /// </summary>
        public void Splash()
        {
            if (!CanRow) return;
            Speed = Mathf.Min(Speed, 1.5f);
            Splashes++;
            if (boat) boat.ReportCourseCollision();
        }

        /// <summary>Keeps the sled gliding at least this fast while its rowers are asked for a motion and cannot row.</summary>
        public void KeepSpeed(float minimum)
        {
            // Not right after a tree hit: let the bounce throw the sled back instead of gliding it into the tree again.
            if (CanRow && Speed < minimum && Time.time - obstacleHitAt > 1.5f) Speed = minimum;
        }
        private float obstacleHitAt = -100f;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            boat = GetComponent<KeyboardRowingBoat>();
            Restart();
        }

        /// <summary>
        /// Held still by an event (a snowman throwing at the crew): strokes are ignored and the sled brakes to a stop,
        /// so the throw plays out in front of a sled that is not moving. Cleared by whoever set it.
        /// </summary>
        public bool Held { get; set; }

        public bool Stroke(bool left, bool backward)
        {
            if (!CanRow || Held || Time.time - (left ? leftAt : rightAt) < .22f) return false;
            if (left) leftAt = Time.time; else rightAt = Time.time;
            float direction = backward ? -1f : 1f;
            Speed = Mathf.Clamp(Speed + direction * (backward ? .7f : 1.9f), -3f, 8f);
            turnSpeed += (left ? 1f : -1f) * direction * 24f;
            return true;
        }

        public void Step(float boostSpeed, bool stopped, bool followRoute)
        {
            float dt = Time.fixedDeltaTime;
            if (Finished)
            {
                float remaining = ChristmasCourse.Length - 3f - distance;
                Speed = remaining > .05f ? Mathf.Min(3.5f, Mathf.Sqrt(6f * remaining)) : 0f;
                distance = Mathf.Min(ChristmasCourse.Length - 3f, distance + Speed * dt);
                Vector3 parked = ChristmasCourse.At(distance) + ChristmasCourse.Right(distance) * parkLane;
                body.MovePosition(parked + Vector3.up * .05f);
                body.MoveRotation(Quaternion.LookRotation(CourseForward));
                return;
            }
            if (spinLeft > 0f)
            {
                float turn = Mathf.Min(spinLeft, KnockSpinRate * dt);
                spinLeft -= turn; yaw += turn;
                body.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
            }
            if (stopped) { Speed = turnSpeed = 0f; return; }
            if (Held) { Speed = Mathf.MoveTowards(Speed, 0f, 12f * dt); turnSpeed = 0f; }
            else if (boostSpeed > 0f) Speed = boostSpeed;
            if (followRoute)
            {
                float lane = Vector3.Dot(body.position - ChristmasCourse.At(distance), ChristmasCourse.Right(distance));
                Vector3 target = ChristmasCourse.At(distance + 8f) + ChristmasCourse.Right(distance + 8f) * Mathf.Clamp(lane, -6f, 6f);
                Vector3 direction = target - body.position;
                yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 270f * dt);
                turnSpeed = 0f;
            }
            yaw += turnSpeed * dt;
            turnSpeed *= Mathf.Exp(-2.5f * dt);
            Speed = Mathf.MoveTowards(Speed * Mathf.Exp(-.35f * dt), 0f, .3f * dt);
            Vector3 motion = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (Speed * dt);
            // Keep the two kinematic hulls separate; scenery sits outside the constrained route.
            int count = Physics.SphereCastNonAlloc(body.position + Vector3.up, 1.8f, motion.normalized, hits,
                motion.magnitude + .05f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.GetComponentInParent<ChristmasObstacle>() != null)
                {
                    // The wings item flies over obstacles, like the carpet's wings in the desert.
                    if (followRoute) continue;
                    motion = BounceOffObstacle(hits[i], dt);
                    break;
                }
                var other = hits[i].rigidbody;
                if (other == null || other == body || other.GetComponent<ChristmasBoatMotor>() == null) continue;
                if (hits[i].distance <= 0f)
                {
                    // Already overlapping: drop only the part heading into the other hull and ease apart, so neither raft locks.
                    Vector3 away = Vector3.ProjectOnPlane(body.position - other.position, Vector3.up);
                    away = away.sqrMagnitude > .0001f ? away.normalized : transform.right;
                    motion -= away * Mathf.Min(0f, Vector3.Dot(motion, away));
                    motion += away * (1.5f * dt);
                    break;
                }
                motion = Vector3.zero; Speed *= .5f; break;
            }
            Vector3 next = body.position + motion;
            float projected = ChristmasCourse.Project(next);
            Vector3 center = ChristmasCourse.At(projected);
            Vector3 right = ChristmasCourse.Right(projected);
            float laneOffset = Vector3.Dot(next - center, right);
            const float limit = LaneLimit;
            if (Mathf.Abs(laneOffset) > limit)
            {
                next -= right * (laneOffset - Mathf.Clamp(laneOffset, -limit, limit));
                Speed *= .75f;
                float routeYaw = Mathf.Atan2(CourseForward.x, CourseForward.z) * Mathf.Rad2Deg;
                yaw = Mathf.MoveTowardsAngle(yaw, routeYaw, 60f * dt);
            }
            if (projected < ChristmasCourse.Start) next = ChristmasCourse.At(ChristmasCourse.Start) + right * Mathf.Clamp(laneOffset, -limit, limit);
            next.y = SurfaceHeight + .05f;
            // Reject discontinuous jumps to the return lane or finish.
            if (Mathf.Abs(projected - distance) < Mathf.Max(2f, motion.magnitude * 2f))
                distance = Mathf.Max(ChristmasCourse.Start, projected);
            else next = body.position;
            body.MovePosition(next);
            body.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
            if (distance >= ChristmasCourse.Finish)
            {
                Finished = true;
                parkLane = Mathf.Clamp(Vector3.Dot(next - center, right), -6f, 6f);
            }
        }

        /// <summary>Decorated trees hit on the ice.</summary>
        public int ObstacleHits { get; private set; }
        /// <summary>Rolling snowballs that reached this sled.</summary>
        public int Knocks { get; private set; }

        /// <summary>
        /// A tree on the ice stops the sled and throws it back a little with the nose turned away, like the carpet against a rock:
        /// no stun, the crew can row again at once. An overlap (after a recovery) only eases the sled out.
        /// </summary>
        private Vector3 BounceOffObstacle(RaycastHit hit, float dt)
        {
            Vector3 away = Vector3.ProjectOnPlane(body.position - hit.collider.bounds.center, Vector3.up);
            away = away.sqrMagnitude > .0001f ? away.normalized : -transform.forward;
            if (hit.distance <= 0f) return away * (2f * dt);
            if (Speed > .5f)
            {
                Vector3 heading = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                Speed = -Mathf.Clamp(Speed * .45f, 1f, 3.5f);
                turnSpeed += Mathf.Sign(Vector3.Cross(heading, away).y) * 50f;
                ObstacleHits++;
                obstacleHitAt = Time.time;
                if (boat) boat.ReportCourseCollision();
            }
            return Vector3.zero;
        }

        /// <summary>Stands the sled still at a course distance and lane offset, heading along the course (tests and tooling).</summary>
        public void PlaceAt(float courseDistance, float lane)
        {
            distance = Mathf.Clamp(courseDistance, ChristmasCourse.Start, ChristmasCourse.Finish - 1f);
            Speed = turnSpeed = 0f;
            yaw = Mathf.Atan2(CourseForward.x, CourseForward.z) * Mathf.Rad2Deg;
            body.position = ChristmasCourse.At(distance) + ChristmasCourse.Right(distance) * lane + Vector3.up * .05f;
            body.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        /// <summary>A rolling snowball reached the sled: it stops, spins round twice and the crew is dazed for a moment.</summary>
        public void Knock(Vector3 push)
        {
            if (!CanRow || spinLeft > 0f) return; // one knock at a time: a second hit mid-spin is ignored
            // Same daze as the siren and lightning items (StunDazeView stars over the crew), plus the sled spinning round.
            Speed = turnSpeed = 0f;
            spinLeft = KnockSpinDegrees;
            Knocks++;
            if (boat) { boat.ApplyStun(KeyboardRowingBoat.StunSource.Snowball, KnockDazeSeconds); boat.ReportCourseCollision(); }
        }

        public void Restart()
        {
            if (body == null) body = GetComponent<Rigidbody>();
            distance = ChristmasCourse.Start;
            Speed = yaw = turnSpeed = 0f;
            parkLane = startLane;
            Finished = false;
            leftAt = rightAt = -100f;
            spinLeft = 0f;
            Held = false;
            body.position = ChristmasCourse.At(distance) + Vector3.right * startLane + Vector3.up * .05f;
            body.rotation = Quaternion.identity;
        }

        public void Recover(float setback)
        {
            distance = Mathf.Max(ChristmasCourse.Start, distance - Mathf.Max(0f, setback));
            Speed = turnSpeed = 0f;
            yaw = Mathf.Atan2(CourseForward.x, CourseForward.z) * Mathf.Rad2Deg;
            // Come back in the own lane unless a tree on the ice stands there; then take the mirrored lane.
            float lane = startLane;
            Vector3 spot = ChristmasCourse.At(distance) + ChristmasCourse.Right(distance) * lane;
            // Measured against the visible obstacle meshes (their colliders), not the group origins, which can sit far from them.
            if (NearObstacle(spot, 4f)) lane = -startLane;
            body.position = ChristmasCourse.At(distance) + ChristmasCourse.Right(distance) * lane + Vector3.up * .05f;
            body.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private static bool NearObstacle(Vector3 spot, float clearance)
        {
            foreach (var obstacle in FindObjectsByType<ChristmasObstacle>(FindObjectsInactive.Exclude))
                foreach (var hull in obstacle.GetComponentsInChildren<Collider>())
                    if (hull.enabled && Vector3.ProjectOnPlane(hull.bounds.ClosestPoint(spot) - spot, Vector3.up).magnitude < clearance) return true;
            return false;
        }

        public Vector3 CameraPosition(float behind, float height)
        {
            Vector3 forward = transform.forward;
            return transform.position - forward * behind + Vector3.up * height;
        }
    }
}
