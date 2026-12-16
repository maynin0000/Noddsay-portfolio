using Noddsay.EnvironmentSandbox;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// Third-person chase camera. It never sinks below the local water level, raises its view when
    /// a drop is coming, and during a fall rides just above the canoe with a wider lens, then
    /// shakes on the splash. Rising follows the canoe promptly; descending onto calm water is gentle.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class BoatFollowCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private float distance = 8.5f;
        [SerializeField] private float height = 3.8f;
        [SerializeField] private float lookAhead = 3f;
        [SerializeField] private float smoothing = 6f;
        [SerializeField, Min(0.1f), Tooltip("Slower blend for descending onto calm water, so the camera lingers above a drop.")]
        private float descentSmoothing = 3f;
        [SerializeField, Min(0f), Tooltip("Metres kept above the water level at the camera's own position.")]
        private float minimumHeightAboveWater = 2.4f;
        [SerializeField, Min(0f), Tooltip("Distance ahead of the canoe checked for a fall in the water level.")]
        private float dropLookAhead = 30f;
        [SerializeField, Range(0f, 1f), Tooltip("Extra camera height per metre of upcoming drop.")]
        private float dropRise = 0.3f;
        [Header("Falling")]
        [SerializeField, Tooltip("Offset while the canoe is airborne: close above it, looking down the fall.")]
        private Vector3 airborneOffset = new Vector3(0f, 5.5f, -4f);
        [SerializeField, Min(0f)] private float airborneSmoothing = 9f;
        [SerializeField, Range(0f, 40f), Tooltip("Field of view added while falling fast.")]
        private float fallFieldOfViewBoost = 18f;
        [Header("Finish reaction")]
        [SerializeField,Tooltip("Orbit toward the smiling rowers after this boat finishes, while its opponents may still be racing.")]
        private bool showFinishReaction=true;
        [SerializeField, Tooltip("Optional landmark to frame on approach and briefly after crossing the river finish.")]
        private Transform finishLandmark;
        [SerializeField, Min(0f)] private float splashShakeAmplitude = 0.45f;
        [SerializeField, Min(0.05f)] private float splashShakeSeconds = 0.55f;
        private Quaternion heading;
        private Vector3 lastTargetPosition;
        private KeyboardRowingBoat boat;
        private Camera lens;
        private float baseFieldOfView, fieldOfViewBoost;
        private float firstFinishedFrame = -1f;
        private readonly RaycastHit[] hits = new RaycastHit[24];

        public Transform Target { get => target; set { target = value; boat = value != null ? value.GetComponent<KeyboardRowingBoat>() : null; } }
        public float BoostFieldOfView { get; set; }

        private void Awake()
        {
            lens = GetComponent<Camera>();
            baseFieldOfView = lens.fieldOfView;
        }

        private void Start() => Snap();

        public void Snap()
        {
            if (target == null) return;
            boat = target.GetComponent<KeyboardRowingBoat>();
            bool reaction = FinishReactionActive();
            heading = Quaternion.Euler(0f, target.eulerAngles.y + (reaction ? 180f : 0f), 0f);
            lastTargetPosition = target.position;
            transform.position = DesiredPosition(false);
            Aim(false, reaction);
        }

        private void LateUpdate()
        {
            if (target == null) return;
            if (Vector3.Distance(lastTargetPosition, target.position) > 12f) { Snap(); return; }
            bool airborne = boat != null && boat.IsAirborne;
            float blend = 1f - Mathf.Exp(-(airborne ? airborneSmoothing : smoothing) * Time.deltaTime);
            bool reaction = FinishReactionActive();
            float yaw = target.eulerAngles.y + (reaction ? 180f : 0f);
            heading = Quaternion.Slerp(heading, Quaternion.Euler(0f,yaw,0f), blend);
            Vector3 desired = DesiredPosition(airborne);
            Vector3 position = Vector3.Lerp(transform.position, desired, blend);
            // Rising follows the canoe promptly (rapids, cave exit) and so does a dive; settling
            // down onto calm water is gentler so the camera lingers above the view.
            float descent = 1f - Mathf.Exp(-descentSmoothing * Time.deltaTime);
            position.y = Mathf.Lerp(transform.position.y, desired.y, desired.y >= transform.position.y || airborne ? blend : descent);
            transform.position = position + Shake();
            lastTargetPosition = target.position;
            Aim(airborne, reaction);
            if (lens != null)
            {
                bool fallingFast = airborne && boat.Body.linearVelocity.y < -4f;
                float boost = fallingFast ? fallFieldOfViewBoost : 0f;
                fieldOfViewBoost = Mathf.Lerp(fieldOfViewBoost, boost, 1f - Mathf.Exp(-(fallingFast ? 5f : 3f) * Time.deltaTime));
                lens.fieldOfView = baseFieldOfView + fieldOfViewBoost + BoostFieldOfView;
            }
        }

        private Vector3 Shake()
        {
            if (boat == null) return Vector3.zero;
            float since = Time.time - boat.LastSplashTime;
            float strength = since < 0f || since > splashShakeSeconds ? 0f : splashShakeAmplitude * (1f - since / splashShakeSeconds);
            // A bank bounce jolts the camera for a third of a splash.
            float sinceBump = Time.time - boat.LastWallHitTime;
            if (sinceBump >= 0f && sinceBump < splashShakeSeconds * 0.6f)
                strength = Mathf.Max(strength, splashShakeAmplitude * 0.35f * (1f - sinceBump / (splashShakeSeconds * 0.6f)));
            if (strength <= 0f) return Vector3.zero;
            return new Vector3(Mathf.PerlinNoise(Time.time * 23f, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, Time.time * 29f) - 0.5f, 0f) * (2f * strength);
        }

        private Vector3 DesiredPosition(bool airborne)
        {
            if (boat != null && boat.CourseMotor != null)
                return AvoidObstacles(boat.CourseMotor.CameraPosition(distance, height));
            TropicalRiverCourse.RouteProjection along = TropicalRiverCourse.Project(target.position);
            float drop = Mathf.Clamp(along.SurfaceHeight - TropicalRiverCourse.SurfaceHeightAtDistance(along.Distance + dropLookAhead), 0f, 20f);
            Vector3 offset = airborne ? airborneOffset : new Vector3(0f, height + drop * dropRise, -distance);
            Vector3 desired = target.position + heading * offset;
            float waterAtCamera = TropicalRiverCourse.Project(desired).SurfaceHeight;
            desired.y = Mathf.Max(desired.y, waterAtCamera + minimumHeightAboveWater);
            // Mid-fall the lip between camera and canoe is the view we want, not an obstruction.
            if (airborne || target.position.y < waterAtCamera - 1f) return desired;
            return AvoidObstacles(desired);
        }

        private Vector3 AvoidObstacles(Vector3 desired)
        {
            Vector3 origin = target.position + Vector3.up * 2.5f;
            Vector3 ray = desired - origin;
            float length = ray.magnitude;
            var view = GetComponent<Camera>();
            int mask = view != null ? view.cullingMask : ~0;
            int count = Physics.SphereCastNonAlloc(origin, 0.3f, ray.normalized, hits, length, mask,
                QueryTriggerInteraction.Ignore);
            float nearest = length;
            for (int i = 0; i < count; i++)
                if (!hits[i].transform.IsChildOf(target)) nearest = Mathf.Min(nearest, Mathf.Max(0.3f, hits[i].distance - 0.15f));
            return origin + ray.normalized * nearest;
        }

        private bool FinishReactionActive()
        {
            if (boat == null || !boat.HasFinished)
            {
                firstFinishedFrame = -1f;
                return false;
            }
            if (!showFinishReaction || !finishLandmark) return showFinishReaction;
            if (firstFinishedFrame < 0f) firstFinishedFrame = Time.unscaledTime;
            return Time.unscaledTime - firstFinishedFrame >= 1.25f;
        }

        private void Aim(bool airborne, bool reaction)
        {
            if (reaction)
            {
                transform.rotation=Quaternion.LookRotation(target.position+Vector3.up*1.5f-transform.position,Vector3.up);
                return;
            }
            Vector3 lead = heading * Vector3.forward * lookAhead;
            if (airborne && boat != null)
            {
                // Lead the fall so the pool rushing up stays in frame.
                Vector3 velocity = boat.Body.linearVelocity;
                if (velocity.sqrMagnitude > 1f) lead = velocity.normalized * 2.5f;
            }
            Vector3 aim = target.position + Vector3.up * 0.8f + lead;
            Quaternion rotation = Quaternion.LookRotation(aim - transform.position, Vector3.up);
            if (finishLandmark && boat != null && !airborne)
            {
                float remaining = TropicalRiverCourse.Checkpoints[^1].Distance - boat.RouteDistance;
                float blend = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(remaining / 18f));
                Quaternion landmarkView = Quaternion.LookRotation(finishLandmark.position - transform.position, Vector3.up);
                rotation = Quaternion.Slerp(rotation, landmarkView, blend);
            }
            transform.rotation = rotation;
        }
    }
}
