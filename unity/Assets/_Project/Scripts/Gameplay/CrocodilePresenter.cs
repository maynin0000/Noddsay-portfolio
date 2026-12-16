using Noddsay.EnvironmentSandbox;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// Shared crocodile model: floating on the course water, the jaw loop, the emergence ripple/splash and the
    /// rise/submerge transitions. It only presents the state the <see cref="CrocodileEncounter"/> asks for
    /// (surfaced or hidden); it decides nothing about teams or boats.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class CrocodilePresenter : MonoBehaviour
    {
        public enum Phase { Hidden, Rising, Surfaced, Submerging }

        [Header("Water")]
        [SerializeField, Tooltip("Metres the body rests below the course water surface (negative = above). The course water height under the authored position is the reference.")] private float sinkDepth = 0f;
        [SerializeField, Min(0f), Tooltip("Metres below the surface while hidden (out of sight).")] private float hiddenDepth = 5f;
        [Header("Transitions")]
        [SerializeField, Min(.1f)] private float riseSeconds = 1.8f;
        [SerializeField, Min(.1f)] private float submergeSeconds = .8f;
        [SerializeField, Tooltip("Normalized rise time to height / hiddenDepth; -1 is hidden and 0 is the waterline.")]
        private AnimationCurve riseHeight = AnimationCurve.EaseInOut(0f, -1f, 1f, 0f);
        [Header("Floating motion")]
        [SerializeField, Min(0f)] private float bobHeight = .04f;
        [SerializeField, Min(0f)] private float bobSpeed = 1.2f;
        [SerializeField] private float rollAngle = 2f;
        [SerializeField] private float pitchAngle = 1.5f;
        [SerializeField] private Vector2 tiltFrequency = new Vector2(.7f, .9f);
        [SerializeField] private float pitchPhase = 1.3f;
        [Header("Jaw")]
        [SerializeField] private Animator jaw;
        [SerializeField, Min(0f), Tooltip("Extra lift at the peak of each jaw loop.")] private float jawRiseHeight = .55f;
        [SerializeField] private Renderer[] modelRenderers;
        [Header("Emergence effect")]
        [SerializeField, Tooltip("Authored effect children and their shared material are saved in the prefab for player builds.")]
        private LineRenderer ripple;
        [SerializeField] private ParticleSystem splash;
        [SerializeField, Min(0f)] private float rippleRadius = 4.3f;
        [SerializeField, Min(0)] private int splashParticles = 100;
        [SerializeField] private AnimationCurve rippleRadiusScale = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        [SerializeField] private AnimationCurve rippleWidth = AnimationCurve.Linear(0f, .16f, 1f, .04f);
        [SerializeField] private Gradient rippleColor = new Gradient();
        [SerializeField] private float effectSurfaceOffset = .06f;
        [SerializeField, Range(0f, 1f)] private float splashAt = .52f;

        private Rigidbody body;
        private Quaternion baseRotation;
        private float surface, seed, phaseStartedAt, heightOffset, submergeFrom;
        private bool burstPlayed;

        public Phase Current { get; private set; } = Phase.Hidden;
        public bool IsSurfaced => Current == Phase.Surfaced;
        public bool IsHidden => Current == Phase.Hidden;
        public float RiseProgress => Current == Phase.Rising ? Mathf.Clamp01((Time.time - phaseStartedAt) / riseSeconds) : IsSurfaced ? 1f : 0f;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            baseRotation = body.rotation;
            seed = Random.value * Mathf.PI * 2f;
            // The authored position marks the spot; the course water height under it is the rest level.
            surface = TropicalRiverCourse.Project(body.position).SurfaceHeight;
            if (ripple == null || splash == null || modelRenderers == null || modelRenderers.Length == 0)
                Debug.LogError("[Crocodile] Assign model renderers and authored ripple/splash effects in the prefab.", this);
            ApplyHidden();
        }

        private void OnEnable() { if (Application.isPlaying) ApplyHidden(); }
        private void OnDisable()
        {
            if (ripple != null) ripple.enabled = false;
            if (splash != null) splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>Starts rising when hidden or submerging; a surfaced crocodile stays up.</summary>
        public void Surface()
        {
            if (Current == Phase.Surfaced || Current == Phase.Rising) return;
            Current = Phase.Rising; phaseStartedAt = Time.time; burstPlayed = false;
            SetVisible(true);
        }

        /// <summary>Starts sinking when surfaced or rising; nothing happens while hidden.</summary>
        public void Submerge()
        {
            if (Current == Phase.Hidden || Current == Phase.Submerging) return;
            submergeFrom = heightOffset;
            Current = Phase.Submerging; phaseStartedAt = Time.time;
        }

        /// <summary>Immediate reset to the hidden pose (race reset, disable).</summary>
        public void ApplyHidden()
        {
            Current = Phase.Hidden; heightOffset = -hiddenDepth; burstPlayed = false;
            SetVisible(false);
            if (body != null)
            {
                Vector3 position = body.position;
                position.y = surface - sinkDepth - hiddenDepth;
                body.position = position;
                body.rotation = baseRotation;
            }
            if (ripple != null) ripple.enabled = false;
            if (splash != null) splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void Update()
        {
            switch (Current)
            {
                case Phase.Rising:
                {
                    float t = RiseProgress;
                    heightOffset = hiddenDepth * riseHeight.Evaluate(t);
                    UpdateEmergenceEffect(t);
                    if (t >= 1f) { Current = Phase.Surfaced; heightOffset = 0f; if (ripple != null) ripple.enabled = false; }
                    break;
                }
                case Phase.Submerging:
                {
                    float t = Mathf.Clamp01((Time.time - phaseStartedAt) / submergeSeconds);
                    heightOffset = Mathf.Lerp(submergeFrom, -hiddenDepth, Mathf.SmoothStep(0f, 1f, t));
                    if (t >= 1f) ApplyHidden();
                    break;
                }
            }
            if (jaw != null && jaw.enabled != !IsHidden) jaw.enabled = !IsHidden;
        }

        private void FixedUpdate()
        {
            if (IsHidden) return;
            float t = Time.time * bobSpeed + seed;
            float jawPhase = jaw != null && jaw.isInitialized && jaw.enabled ? Mathf.Repeat(jaw.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f) : 0f;
            float jawRise = Mathf.Pow(Mathf.Sin(jawPhase * Mathf.PI), 2f) * jawRiseHeight;
            Vector3 position = body.position;
            position.y = surface - sinkDepth + heightOffset + jawRise + Mathf.Sin(t) * bobHeight;
            body.MovePosition(position);
            float roll = Mathf.Sin(t * tiltFrequency.x) * rollAngle;
            float pitch = Mathf.Sin(t * tiltFrequency.y + pitchPhase) * pitchAngle;
            body.MoveRotation(baseRotation * Quaternion.Euler(pitch, 0f, roll));
        }

        private void SetVisible(bool visible)
        {
            if (modelRenderers == null) return;
            foreach (var renderer in modelRenderers)
                if (renderer != null) renderer.enabled = visible;
        }

        private void UpdateEmergenceEffect(float t)
        {
            if (ripple == null) return;
            ripple.enabled = true;
            float water = surface + effectSurfaceOffset;
            float radius = rippleRadius * rippleRadiusScale.Evaluate(t);
            var foam = rippleColor.Evaluate(t);
            ripple.startColor = ripple.endColor = foam;
            ripple.widthMultiplier = rippleWidth.Evaluate(t);
            Vector3 centre = transform.position;
            for (int i = 0; i < ripple.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2f / ripple.positionCount;
                ripple.SetPosition(i, new Vector3(centre.x + Mathf.Cos(angle) * radius, water, centre.z + Mathf.Sin(angle) * radius));
            }
            if (!burstPlayed && t >= splashAt && splash != null)
            {
                splash.transform.position = new Vector3(centre.x, water, centre.z);
                splash.Play();
                splash.Emit(splashParticles);
                burstPlayed = true;
            }
        }
    }
}
