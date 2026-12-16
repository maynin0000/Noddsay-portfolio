using Noddsay.Gameplay;
using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.Christmas
{
    /// <summary>
    /// A snowman pops out of the snow dead ahead of a sled (the middle of that team's screen), the sled brakes to a stop, and
    /// the snowman winds up and hurls a big snowball at the crew's heads. Both rowers are asked to lean aside
    /// (<see cref="MotionCode.DodgeLeft"/> / <see cref="MotionCode.DodgeRight"/>); each one seen leaning tips their upper body
    /// over. Shortly before the snowball arrives the outcome is fixed: if both leaned, it sails past beside their heads;
    /// otherwise it smashes into their faces in a burst of snow, they flinch, and snow splats over that team's camera
    /// (<see cref="ChristmasBoatMotor.Splash"/>, no daze). Then the sled is free to row on.
    /// Each team meets <see cref="throwsPerTeam"/> throws at its own random distances. Like the bow at the river's logs,
    /// this only runs with a motion source (camera, or the development fake source).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChristmasSnowmanThrows : MonoBehaviour
    {
        private const int PlayersPerTeam = VisionPlayerState.PlayerCount / VisionPlayerState.TeamCount;
        [SerializeField] private VisionTeamBoatDriver driver;
        [Header("Templates (built by noddsay/Christmas/8)")]
        [SerializeField, Tooltip("Inactive snowman, its pivot at its feet; copied for every throw.")] private GameObject snowmanTemplate;
        [SerializeField, Tooltip("Inactive snowball, its pivot at its centre.")] private GameObject ballTemplate;
        [SerializeField, Tooltip("Transparent unlit material with the snow splat texture, tinted by _BaseColor.")] private Material splatMaterial;
        [SerializeField, Tooltip("Particle material for the burst of snow where the snowball hits.")] private Material burstMaterial;
        [Header("Where")]
        [SerializeField, Min(1)] private int throwsPerTeam = 2;
        [SerializeField, Tooltip("Course distance range of the first throw, metres.")] private Vector2 firstThrow = new Vector2(60f, 150f);
        [SerializeField, Min(0f), Tooltip("Least course distance between a team's throws, metres.")] private float throwGap = 70f;
        [SerializeField, Min(0f), Tooltip("No throw closer than this to the finish line, metres.")] private float finishMargin = 40f;
        [SerializeField, Tooltip("How far ahead of the sled the snowman appears, on the ice right in front of the crew, metres.")] private float snowmanAhead = 10f;
        [Header("Close-up camera")]
        [SerializeField, Tooltip("Camera offset from the midpoint of the rowers' heads during a throw: up, and back behind them, metres.")] private Vector2 closeUpOffset = new Vector2(1.8f, 6f);
        [SerializeField, Min(.05f), Tooltip("Seconds to swing into and back out of the close-up.")] private float closeUpBlend = .45f;
        [SerializeField, Min(.1f), Tooltip("Snowman size relative to its template.")] private float snowmanScale = 1.6f;
        [SerializeField, Min(.1f), Tooltip("Snowball size relative to its template (0.8 m): bigger than a head, so it reads from the team camera.")] private float ballScale = 1.8f;
        [SerializeField, Min(0f), Tooltip("Height of the snowball's arc above the straight line to the faces, metres.")] private float arcHeight = 1.2f;
        [Header("Timing")]
        [SerializeField, Min(.1f)] private float riseSeconds = .45f;
        [SerializeField, Min(.1f), Tooltip("The snowman leans back with the snowball raised before throwing.")] private float windUpSeconds = .5f;
        [SerializeField, Min(.5f), Tooltip("Seconds the snowball flies from the snowman's hand to the crew.")] private float flightSeconds = 2f;
        [SerializeField, Min(0f), Tooltip("A dodge seen up to this long before the snowball arrives still counts (0 = right up to arrival). " +
            "A late dodge swerves the snowball aside fast, so it still never sweeps through a head.")] private float commitLead = 0f;
        [SerializeField, Min(0f)] private float retryDelay = .5f;
        [SerializeField, Min(0f), Tooltip("A rower lost from tracking for less than this does not cancel the throw.")] private float trackingGrace = .5f;
        [SerializeField, Min(0f), Tooltip("A throw whose spot the sled passed by more than this (it could not be thrown there) is skipped, metres.")] private float missedSlack = 30f;
        [SerializeField, Min(.1f)] private float splatSeconds = 2.5f;

        private enum Phase { Waiting, Rising, WindUp, Flying, After }
        private sealed class Throw
        {
            public float[] At;
            public int Next;
            public Phase Phase;
            public readonly int[] Requests = new int[PlayersPerTeam];
            public readonly bool[] Leaned = new bool[PlayersPerTeam];
            public KeyboardRowingBoat Boat;
            public ChristmasBoatMotor Motor;
            public MotionCode Code;
            public IMotionSource Source;
            public Camera View;
            public float Since, RetryAt, LostSince = -1f, Side, Miss;
            public bool Committed, Dodged;
            public Vector3 From, Velocity, Face;
            public GameObject Snowman;
            public Quaternion SnowmanTurn;
            public float SnowmanY, SinkAt = -1f, ThrownAt = -100f;
            public Transform Ball;
            public ParticleSystem Burst;
            public Renderer[] SnowmanRenderers, BallRenderers;
            public Renderer Splat;
            public float SplatSince = -100f;
            public int Hits, Dodges;
            // Close-up camera behind the crew's heads during the throw (the team's follow camera is paused meanwhile).
            public BoatFollowCamera Follow;
            public float CloseUp, ShakeSince = -100f;
            public Vector3 CameraFrom;
            public Quaternion CameraFromTurn;
        }
        private readonly Throw[] throws = { new Throw(), new Throw() };
        private VisionInputRouter Router => driver ? driver.Router : null;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private MaterialPropertyBlock splatBlock;
        private float BallRadius => .4f * ballScale;
        private float WindowSeconds => riseSeconds + windUpSeconds + flightSeconds + 1f;

        /// <summary>Snowballs that hit / were dodged, per team (tests and tooling).</summary>
        public int Hits(int team) => team >= 0 && team < throws.Length ? throws[team].Hits : 0;
        public int Dodges(int team) => team >= 0 && team < throws.Length ? throws[team].Dodges : 0;
        /// <summary>Course distances where a team still meets throws (tests and tooling).</summary>
        public float[] ThrowDistances(int team) => team >= 0 && team < throws.Length ? throws[team].At : null;
        /// <summary>Motion asked of a team right now, if any (tests and tooling).</summary>
        public MotionCode? Asked(int team) => team >= 0 && team < throws.Length && InThrow(throws[team]) ? throws[team].Code : (MotionCode?)null;
        private static bool InThrow(Throw t) => t.Phase is Phase.Rising or Phase.WindUp or Phase.Flying;

        private void OnEnable()
        {
            if (!driver) driver = GetComponent<VisionTeamBoatDriver>();
            if (Router) { Router.GestureReceived += OnGesture; Router.RequestExpired += OnRequestExpired; }
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        private void OnDisable()
        {
            if (Router) { Router.GestureReceived -= OnGesture; Router.RequestExpired -= OnRequestExpired; }
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            if (keyboardSource) keyboardSource.DodgeKeyPressed -= OnDodgeKey;
            keyboardSource = null;
            for (int team = 0; team < throws.Length; team++)
            {
                var t = throws[team];
                if (InThrow(t)) Abort(t);
                EndRequests(t); Release(t);
                // Nothing this component set may outlive it: the hold, the hit flinch, any key lean.
                if (t.Motor) t.Motor.Held = false;
                var boat = driver ? driver.BoatOf(team) : null;
                if (boat)
                    for (int s = 0; s < PlayersPerTeam; s++)
                    {
                        boat.SetDucking((KeyboardRowingBoat.OarSide)s, false);
                        boat.SetLeaning((KeyboardRowingBoat.OarSide)s, 0f);
                        freeLeanUntil[team, s] = 0f;
                    }
                if (t.Snowman) Destroy(t.Snowman);
                if (t.Ball) Destroy(t.Ball.gameObject);
                if (t.Splat) t.Splat.enabled = false;
                if (t.Follow) t.Follow.enabled = true;
                t.CloseUp = 0f;
                t.Snowman = null; t.Ball = null; t.Phase = Phase.Waiting;
            }
        }

        /// <summary>Each team's snowman, snowball, snow burst and splat belong to that team's camera only (split screen).</summary>
        private void OnBeginCamera(UnityEngine.Rendering.ScriptableRenderContext context, Camera view)
        {
            foreach (var t in throws)
            {
                bool own = view == t.View;
                if (t.Splat) t.Splat.forceRenderingOff = !own;
                if (t.Burst) t.Burst.GetComponent<Renderer>().forceRenderingOff = !own;
                if (t.SnowmanRenderers != null) foreach (var r in t.SnowmanRenderers) if (r) r.forceRenderingOff = !own;
                if (t.BallRenderers != null) foreach (var r in t.BallRenderers) if (r) r.forceRenderingOff = !own;
            }
        }

        private static Camera TeamCamera(KeyboardRowingBoat boat)
        {
            foreach (var follow in FindObjectsByType<BoatFollowCamera>(FindObjectsInactive.Exclude))
                if (follow.Target == boat.transform) return follow.GetComponent<Camera>();
            return null;
        }

        private void Start()
        {
            float last = ChristmasCourse.Finish - finishMargin;
            foreach (var t in throws)
            {
                t.At = new float[throwsPerTeam];
                float from = firstThrow.x, to = firstThrow.y;
                for (int i = 0; i < throwsPerTeam; i++)
                {
                    // Leave room for the throws still to come before the finish margin.
                    float latest = Mathf.Min(to, last - throwGap * (throwsPerTeam - 1 - i));
                    t.At[i] = Mathf.Min(Random.Range(from, Mathf.Max(from, latest)), last); // too many throws bunch up, never past the margin
                    from = t.At[i] + throwGap; to = last;
                }
            }
        }

        private bool Ready(int team)
        {
            if (!Router || !Router.HasSource || Router.Round != RoundState.Start) return false;
            for (int side = 0; side < PlayersPerTeam; side++)
                if (!Router.IsRecognized(Router.Player(team * PlayersPerTeam + side))) return false;
            return true;
        }

        // Dev keyboard lean keys work at any time: the rower tips aside for a moment even with no snowman around.
        private FakeMotionSource keyboardSource;
        private readonly float[,] freeLeanUntil = new float[2, PlayersPerTeam];
        private const float FreeLeanSeconds = .6f;

        private void HookKeyboard()
        {
            var fake = Router ? Router.Source as FakeMotionSource : null;
            if (fake == keyboardSource) return;
            if (keyboardSource) keyboardSource.DodgeKeyPressed -= OnDodgeKey;
            keyboardSource = fake;
            if (keyboardSource) keyboardSource.DodgeKeyPressed += OnDodgeKey;
        }

        private void OnDodgeKey(int playerSlot, MotionCode direction)
        {
            int team = (playerSlot - 1) / PlayersPerTeam, side = (playerSlot - 1) % PlayersPerTeam;
            var boat = driver ? driver.BoatOf(team) : null;
            if (!boat || boat.IsStunned || boat.HasFinished) return;
            var t = throws[team];
            // Once the outcome of a throw is fixed, keys no longer move the crew (the snowball is already on its way past or in),
            // and a rower who already dodged cannot lean back into the snowball's path.
            if (InThrow(t) && (t.Committed || t.Leaned[side])) return;
            boat.SetLeaning((KeyboardRowingBoat.OarSide)side, direction == MotionCode.DodgeLeft ? -1f : 1f);
            freeLeanUntil[team, side] = Time.time + FreeLeanSeconds;
        }

        private void ReleaseFreeLeans()
        {
            for (int team = 0; team < throws.Length; team++)
                for (int side = 0; side < PlayersPerTeam; side++)
                {
                    if (freeLeanUntil[team, side] <= 0f || Time.time < freeLeanUntil[team, side]) continue;
                    freeLeanUntil[team, side] = 0f;
                    var t = throws[team];
                    // A lean that answered the incoming snowball is held until the throw is over.
                    if (t.Leaned[side] && (InThrow(t) || t.Phase == Phase.After)) continue;
                    var boat = driver ? driver.BoatOf(team) : null;
                    if (boat) boat.SetLeaning((KeyboardRowingBoat.OarSide)side, 0f);
                }
        }

        private void Update()
        {
            HookKeyboard();
            ReleaseFreeLeans();
            if (!driver || !snowmanTemplate || !ballTemplate) return;
            for (int team = 0; team < throws.Length; team++)
            {
                var t = throws[team];
                Animate(t);
                var boat = driver.BoatOf(team);
                var motor = boat ? boat.GetComponent<ChristmasBoatMotor>() : null;
                bool usable = motor && Ready(team) && !boat.IsStunned && !boat.HasFinished && motor.CanRow;
                switch (t.Phase)
                {
                    case Phase.Waiting:
                        if (t.At == null || !motor) break;
                        // A spot passed while the throw could not happen is skipped, so throws never bunch up later.
                        while (t.Next < t.At.Length && motor.CourseDistance > t.At[t.Next] + missedSlack) t.Next++;
                        if (t.Next >= t.At.Length || !usable || Time.time < t.RetryAt) break;
                        if (motor.CourseDistance >= t.At[t.Next]) Begin(team, t, boat, motor);
                        break;
                    case Phase.Rising:
                    case Phase.WindUp:
                    case Phase.Flying:
                        // Stun, finish or a new motion source end the throw at once; a short tracking blip does not.
                        if (!motor || motor != t.Motor || boat.IsStunned || boat.HasFinished || !motor.CanRow || !Router || Router.Source != t.Source)
                        { Abort(t); break; }
                        if (!Ready(team))
                        {
                            if (t.LostSince < 0f) t.LostSince = Time.time;
                            // Once the snowball is in the air a tracking blip (a head leaning into the next seat while dodging) no longer
                            // cancels the throw: whoever was already seen dodging stays dodged, the rest take the hit.
                            if (t.Phase != Phase.Flying && Time.time - t.LostSince > trackingGrace) { Abort(t); break; }
                        }
                        else t.LostSince = -1f;
                        if (t.Phase == Phase.Rising && Time.time - t.Since >= riseSeconds) WindUp(t);
                        else if (t.Phase == Phase.WindUp) { HoldBall(t); if (Time.time - t.Since >= windUpSeconds) Launch(t); }
                        else if (t.Phase == Phase.Flying) Fly(team, t);
                        break;
                    case Phase.After:
                        // The snowball sailing on past a crew that dodged; the sled is let go a moment after the throw.
                        if (t.Ball) { t.Ball.position += t.Velocity * Time.deltaTime; t.Ball.Rotate(Vector3.right, 400f * Time.deltaTime, Space.Self); }
                        float since = Time.time - t.Since;
                        if (since > .6f && t.Motor) t.Motor.Held = false;
                        if (since > .7f) { Release(t); if (t.Boat) { t.Boat.SetDucking(KeyboardRowingBoat.OarSide.Left, false); t.Boat.SetDucking(KeyboardRowingBoat.OarSide.Right, false); } }
                        if (since > 1f) { if (t.Ball) Destroy(t.Ball.gameObject); t.Ball = null; t.BallRenderers = null; t.Phase = Phase.Waiting; }
                        break;
                }
            }
        }

        /// <summary>
        /// During a throw the team camera swings in close behind the rowers' heads, looking past them at the snowman, and
        /// swings back out to the chase view a moment after the snowball lands. The follow camera is paused meanwhile.
        /// </summary>
        private void LateUpdate()
        {
            foreach (var t in throws)
            {
                if (!t.View || !t.Follow) continue;
                bool want = InThrow(t) || (t.Phase == Phase.After && Time.time - t.Since < .6f);
                if (!want && t.CloseUp <= 0f) continue;
                if (!t.Motor) { t.CloseUp = 0f; t.Follow.enabled = true; continue; }
                t.CloseUp = Mathf.MoveTowards(t.CloseUp, want ? 1f : 0f, Time.deltaTime / closeUpBlend);
                var sled = t.Motor.transform;
                Vector3 face = FaceOf(t);
                Vector3 closePosition = face + Vector3.up * closeUpOffset.x - sled.forward * closeUpOffset.y;
                // Heads in the lower third, the snowman in the middle of the frame.
                Quaternion closeTurn = Quaternion.LookRotation(face + sled.forward * snowmanAhead - Vector3.up * .3f - closePosition, Vector3.up);
                float s = Mathf.SmoothStep(0f, 1f, t.CloseUp);
                Vector3 position = Vector3.Lerp(sled.TransformPoint(t.CameraFrom), closePosition, s);
                Quaternion turn = Quaternion.Slerp(sled.rotation * t.CameraFromTurn, closeTurn, s);
                float shake = Mathf.Clamp01(1f - (Time.time - t.ShakeSince) / .4f) * .25f;
                if (shake > 0f) position += turn * new Vector3(Mathf.PerlinNoise(Time.time * 31f, .2f) - .5f, Mathf.PerlinNoise(.6f, Time.time * 37f) - .5f, 0f) * (2f * shake);
                t.Follow.enabled = t.CloseUp <= 0f;
                if (t.CloseUp > 0f) t.View.transform.SetPositionAndRotation(position, turn);
            }
        }

        private void Begin(int team, Throw t, KeyboardRowingBoat boat, ChristmasBoatMotor motor)
        {
            float side = Random.value < .5f ? -1f : 1f;
            t.Code = side > 0f ? MotionCode.DodgeLeft : MotionCode.DodgeRight;
            int windowMs = Mathf.RoundToInt(WindowSeconds * 1000f);
            for (int s = 0; s < PlayersPerTeam; s++)
            {
                t.Requests[s] = Router.AllocateRequestId();
                t.Leaned[s] = false;
                bool accepted = Router.Request(new MotionRequest
                {
                    requestId = t.Requests[s], playerSlot = team * PlayersPerTeam + s + 1, team = (Team)team,
                    motionCodes = new[] { t.Code }, windowMs = windowMs
                });
                if (!accepted) { EndRequests(t); t.RetryAt = Time.time + retryDelay; return; }
            }
            t.Boat = boat; t.Motor = motor; t.Source = Router.Source; t.LostSince = -1f;
            t.Side = side; t.Miss = 0f; t.Committed = t.Dodged = false;
            t.View = TeamCamera(boat);
            t.Follow = t.View ? t.View.GetComponent<BoatFollowCamera>() : null;
            if (t.View && t.CloseUp <= 0f)
            {
                // Remember the chase view relative to the sled, to swing back to it afterwards.
                t.CameraFrom = boat.transform.InverseTransformPoint(t.View.transform.position);
                t.CameraFromTurn = Quaternion.Inverse(boat.transform.rotation) * t.View.transform.rotation;
            }
            // The sled brakes to a stop so the throw plays out in front of it.
            motor.Held = true;
            // Aim right between the rowers' heads: leaning aside clears them, staying upright takes the hit.
            t.Face = FaceInSled(boat);
            // Measured from where the braking sled will stop (it brakes at 12 m/s²), so a fast sled does not slide up to it.
            float stopping = Mathf.Max(0f, motor.Speed) * Mathf.Max(0f, motor.Speed) / 24f;
            float d = Mathf.Min(motor.CourseDistance + stopping + snowmanAhead, ChristmasCourse.Length - 1f);
            // Dead ahead in the sled's own lane: the middle of the team screen.
            float lane = Mathf.Clamp(motor.Lane, -ChristmasBoatMotor.LaneLimit, ChristmasBoatMotor.LaneLimit);
            Vector3 spot = ChristmasCourse.At(d) + ChristmasCourse.Right(d) * lane;
            spot.y = ChristmasCourse.Surface; // on the ice itself, never on a tree or the other sled in the way
            if (t.Snowman) Destroy(t.Snowman);
            t.SnowmanTurn = Quaternion.LookRotation(Flat(motor.transform.TransformPoint(t.Face) - spot));
            t.Snowman = Instantiate(snowmanTemplate, spot, t.SnowmanTurn);
            t.Snowman.transform.localScale = snowmanTemplate.transform.localScale * snowmanScale;
            t.Snowman.SetActive(true);
            t.SnowmanRenderers = t.Snowman.GetComponentsInChildren<Renderer>();
            t.SnowmanY = spot.y; t.SinkAt = -1f; t.ThrownAt = -100f;
            t.Since = Time.time;
            t.Phase = Phase.Rising;
        }

        /// <summary>The snowman leans back with the snowball held up over its head.</summary>
        private void WindUp(Throw t)
        {
            if (t.Ball) Destroy(t.Ball.gameObject);
            t.Ball = Instantiate(ballTemplate, HandPosition(t), Quaternion.identity).transform;
            t.Ball.localScale = ballTemplate.transform.localScale * ballScale;
            t.Ball.gameObject.SetActive(true);
            t.BallRenderers = t.Ball.GetComponentsInChildren<Renderer>();
            t.Since = Time.time;
            t.Phase = Phase.WindUp;
        }

        private Vector3 HandPosition(Throw t)
        {
            var s = t.Snowman.transform;
            // Held up over its head (the template is 3.4 m tall), a little behind it while it leans back.
            return s.position + Vector3.up * (3.4f * snowmanScale + BallRadius * .6f) - s.forward * (.3f * snowmanScale);
        }

        private void HoldBall(Throw t) { if (t.Ball && t.Snowman) t.Ball.position = HandPosition(t); }

        private void Launch(Throw t)
        {
            t.From = t.Ball.position;
            t.ThrownAt = Time.time;
            t.Since = Time.time;
            t.Phase = Phase.Flying;
        }

        private void Fly(int team, Throw t)
        {
            float elapsed = Time.time - t.Since;
            float u = Mathf.Clamp01(elapsed / flightSeconds);
            // The outcome is fixed shortly before arrival; from then on the snowball's path no longer changes sides.
            if (!t.Committed && elapsed >= flightSeconds - commitLead)
            {
                t.Committed = true;
                t.Dodged = System.Array.IndexOf(t.Leaned, false) < 0;
                EndRequests(t);
            }
            int leaned = 0; foreach (bool l in t.Leaned) if (l) leaned++;
            float aim = t.Committed ? (t.Dodged ? 1f : 0f) : leaned / (float)PlayersPerTeam;
            // Swerve in 0.25 s, or faster for a dodge seen just before arrival, so the snowball is clear of the heads when it gets there.
            float swerve = Mathf.Max(4f, Mathf.Abs(aim - t.Miss) / Mathf.Max(flightSeconds - elapsed, .08f));
            t.Miss = Mathf.MoveTowards(t.Miss, aim, swerve * Time.deltaTime);
            Vector3 face = FaceOf(t);
            // A hit stops in front of the faces (no ball inside a head); a dodge passes well clear of the leaning heads.
            Vector3 hitPoint = face + Flat(t.From - face) * (BallRadius + .25f);
            Vector3 passPoint = face + t.Motor.transform.right * (t.Side * (.9f + BallRadius + .3f));
            Vector3 target = Vector3.Lerp(hitPoint, passPoint, t.Miss);
            Vector3 before = t.Ball.position;
            t.Ball.position = Vector3.Lerp(t.From, target, u) + Vector3.up * (arcHeight * 4f * u * (1f - u));
            t.Ball.Rotate(Vector3.right, 400f * Time.deltaTime, Space.Self);
            if (u < 1f) return;
            if (!t.Committed) { t.Committed = true; t.Dodged = System.Array.IndexOf(t.Leaned, false) < 0; EndRequests(t); }
            t.Next++;
            t.SinkAt = Time.time + 1.2f;
            t.Since = Time.time;
            t.Phase = Phase.After;
            if (t.Dodged)
            {
                t.Dodges++;
                t.Velocity = (t.Ball.position - before) / Mathf.Max(Time.deltaTime, .001f);
                return;
            }
            t.Hits++;
            SnowBurst(t, t.Ball.position);
            Destroy(t.Ball.gameObject); t.Ball = null; t.BallRenderers = null;
            // The crew flinches from the hit (a quick duck) and snow splats over the team camera.
            t.Boat.SetDucking(KeyboardRowingBoat.OarSide.Left, true);
            t.Boat.SetDucking(KeyboardRowingBoat.OarSide.Right, true);
            t.ShakeSince = Time.time;
            t.Motor.Splash();
            ShowSplat(team, t);
        }

        private void Abort(Throw t)
        {
            // The sled was stunned, finished or lost its tracking mid-throw: this throw is spent.
            t.Next++;
            EndRequests(t);
            Release(t);
            if (t.Motor) t.Motor.Held = false;
            // Sink from wherever it is now (a snowman still rising must not pop up to full height first).
            if (t.Snowman) t.SnowmanY = t.Snowman.transform.position.y;
            t.SinkAt = Time.time;
            if (t.Ball) Destroy(t.Ball.gameObject);
            t.Ball = null; t.BallRenderers = null;
            t.Phase = Phase.Waiting;
        }

        /// <summary>Snowman rising out of / sinking back into the snow, its wind-up and throw, and the camera splat fading out.</summary>
        private void Animate(Throw t)
        {
            if (t.Snowman)
            {
                var s = t.Snowman.transform;
                float y = t.SnowmanY, tilt = 0f;
                if (t.Phase == Phase.Rising) y -= 3.5f * snowmanScale * (1f - Mathf.SmoothStep(0f, 1f, (Time.time - t.Since) / riseSeconds));
                if (t.Phase == Phase.WindUp) tilt = -18f * Mathf.SmoothStep(0f, 1f, (Time.time - t.Since) / windUpSeconds);
                float sinceThrow = Time.time - t.ThrownAt;
                if (sinceThrow < .45f) tilt = Mathf.Lerp(-18f, 14f, Mathf.SmoothStep(0f, 1f, sinceThrow / .15f)) * (1f - Mathf.SmoothStep(.15f, .45f, sinceThrow));
                if (t.SinkAt >= 0f && Time.time > t.SinkAt)
                {
                    float k = (Time.time - t.SinkAt) / .5f;
                    y -= 3.5f * snowmanScale * Mathf.SmoothStep(0f, 1f, k);
                    if (k >= 1f) { Destroy(t.Snowman); t.Snowman = null; t.SnowmanRenderers = null; }
                }
                if (t.Snowman)
                {
                    s.position = new Vector3(s.position.x, y, s.position.z);
                    s.rotation = t.SnowmanTurn * Quaternion.Euler(tilt, 0f, 0f);
                }
            }
            if (t.Splat && t.Splat.enabled)
            {
                float k = (Time.time - t.SplatSince) / splatSeconds;
                splatBlock ??= new MaterialPropertyBlock();
                splatBlock.SetColor(BaseColor, new Color(1f, 1f, 1f, Mathf.Clamp01(1.4f * (1f - k))));
                t.Splat.SetPropertyBlock(splatBlock);
                t.Splat.enabled = k < 1f;
            }
        }

        /// <summary>A burst of snow chunks and powder where the snowball smashed.</summary>
        private void SnowBurst(Throw t, Vector3 at)
        {
            if (!burstMaterial) return;
            if (!t.Burst)
            {
                var go = new GameObject("Snowball burst");
                t.Burst = go.AddComponent<ParticleSystem>();
                t.Burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = t.Burst.main;
                main.playOnAwake = false; main.loop = false; main.duration = 1f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.1f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 7f);
                main.startSize = new ParticleSystem.MinMaxCurve(.12f, .45f);
                main.startColor = new Color(1f, 1f, 1f, .95f);
                main.gravityModifier = 1.2f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 120;
                var emission = t.Burst.emission; emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 70) });
                var shape = t.Burst.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = BallRadius * .8f;
                var size = t.Burst.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, .2f));
                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = burstMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false;
            }
            t.Burst.transform.position = at;
            t.Burst.Play(true);
        }

        private void ShowSplat(int team, Throw t)
        {
            if (!splatMaterial || !t.View) return;
            if (!t.Splat)
            {
                var view = t.View;
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Snow splat | team " + (team + 1);
                Destroy(quad.GetComponent<Collider>());
                quad.transform.SetParent(view.transform, false);
                t.Splat = quad.GetComponent<Renderer>();
                t.Splat.sharedMaterial = splatMaterial;
                t.Splat.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                t.Splat.receiveShadows = false;
            }
            // Sized to the lens at every hit: the view mode (split / full) or field of view may have changed since.
            float depth = t.View.nearClipPlane + .05f;
            float height = 2f * depth * Mathf.Tan(t.View.fieldOfView * .5f * Mathf.Deg2Rad);
            t.Splat.transform.localPosition = new Vector3(0f, 0f, depth);
            t.Splat.transform.localScale = new Vector3(height * t.View.aspect, height, 1f);
            t.SplatSince = Time.time;
            t.Splat.enabled = true;
        }

        private void OnGesture(GestureEvent e)
        {
            if (e.motionCode != MotionCode.DodgeLeft && e.motionCode != MotionCode.DodgeRight) return;
            foreach (var t in throws)
            {
                if (!InThrow(t) || t.Committed || e.motionCode != t.Code) continue;
                int side = System.Array.IndexOf(t.Requests, e.requestId);
                if (side < 0) continue;
                t.Leaned[side] = true;
                if (t.Boat) t.Boat.SetLeaning((KeyboardRowingBoat.OarSide)side, t.Code == MotionCode.DodgeLeft ? -1f : 1f);
            }
        }

        private void OnRequestExpired(int requestId)
        {
            foreach (var t in throws)
            {
                int side = System.Array.IndexOf(t.Requests, requestId);
                if (side >= 0) t.Requests[side] = 0;
            }
        }

        private void EndRequests(Throw t)
        {
            int team = System.Array.IndexOf(throws, t);
            for (int s = 0; s < PlayersPerTeam; s++)
            {
                if (Router && t.Requests[s] > 0) Router.Cancel(t.Requests[s]);
                if (Router && t.Boat) Router.ReleasePlayerInput(team * PlayersPerTeam + s);
                t.Requests[s] = 0;
            }
        }

        private void Release(Throw t)
        {
            if (!t.Boat) return;
            int team = System.Array.IndexOf(throws, t);
            for (int s = 0; s < PlayersPerTeam; s++)
            {
                t.Leaned[s] = false;
                freeLeanUntil[team, s] = 0f;
                t.Boat.SetLeaning((KeyboardRowingBoat.OarSide)s, 0f);
            }
        }

        /// <summary>
        /// Midpoint between the rowers' heads in the sled's own space, measured while they sit upright, so the snowball keeps
        /// aiming where the faces were even after the crew leans out of the way (falls back to a seated head height).
        /// </summary>
        private static Vector3 FaceInSled(KeyboardRowingBoat boat)
        {
            Vector3 sum = Vector3.zero; int count = 0;
            foreach (var animator in boat.GetComponentsInChildren<Animator>())
                if (animator.isHuman && animator.GetBoneTransform(HumanBodyBones.Head) is Transform head)
                { sum += boat.transform.InverseTransformPoint(head.position); count++; }
            if (count == 0) return new Vector3(0f, 3.3f, -1.1f);
            Vector3 face = sum / count;
            face.x = 0f; // between the two heads, so a big snowball takes both unless they lean out of the way
            return face;
        }

        /// <summary>Where the snowball flies: right between the rowers' heads, seen head-on from the middle of the team screen.</summary>
        private static Vector3 FaceOf(Throw t) => t.Motor.transform.TransformPoint(t.Face);

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > .0001f ? v.normalized : Vector3.forward;
        }
    }
}
