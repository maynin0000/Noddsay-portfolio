using UnityEngine;

namespace Noddsay.Nodleihi.MapSelection
{
    public sealed class MapDioramaRig : MonoBehaviour
    {
        public Camera lens;
        public Transform overview;
        public Transform[] closeups;
        public Transform boat;
        [Tooltip("Rightmost region to reveal while browsing, including an unreleased region hidden by fog. New destinations automatically extend the horizontal range.")]
        public Transform browseEnd;
        [Range(.35f, .8f), Tooltip("Horizontal screen position at which the first and last regions stop, leaving room for the destination list.")]
        public float browseFocusViewportX = .63f;
        [SerializeField] private Light keyLight;
        [SerializeField] private Renderer sea;
        [Min(0), Tooltip("Seconds over which the sky, the key light and the sea fade between daylight and a destination's own sky.")]
        [SerializeField] private float lightingFadeSeconds = 1.05f;

        // Daylight is the authored state. A destination's sky is faded in on the skybox shader's second layer,
        // so the camera flight and the change of sky arrive together instead of the sky switching in one frame.
        private Skybox sky;
        private Material daylight, destinationSky, fade;
        private Color daylightColor, destinationColor;
        private float daylightStrength, destinationStrength;
        private MaterialPropertyBlock seaProperties, daylightSea;
        private float weight, targetWeight;
        private MapDestination pending;
        private static readonly int SeaTint = Shader.PropertyToID("_LightTint"), SeaCube = Shader.PropertyToID("_SkyCube"),
            SeaRotation = Shader.PropertyToID("_SkyRotation"), SeaHorizon = Shader.PropertyToID("_SkyHorizonLift");
        private static readonly int Tex = Shader.PropertyToID("_Tex"), Tint = Shader.PropertyToID("_Tint"), Exposure = Shader.PropertyToID("_Exposure"),
            Stars = Shader.PropertyToID("_Stars"), Rotation = Shader.PropertyToID("_Rotation"), HorizonLift = Shader.PropertyToID("_HorizonLift");
        private static readonly int Fade = Shader.PropertyToID("_Blend"), FadeTex = Shader.PropertyToID("_BlendTex"), FadeTint = Shader.PropertyToID("_BlendTint"),
            FadeExposure = Shader.PropertyToID("_BlendExposure"), FadeStars = Shader.PropertyToID("_BlendStars"),
            FadeRotation = Shader.PropertyToID("_BlendRotation"), FadeHorizon = Shader.PropertyToID("_BlendHorizonLift");

        /// <summary>The sky the lighting is heading for: a destination's own sky, or the daylight sky when none applies.</summary>
        public Material TargetSky => pending ? pending.selectionSky : targetWeight > 0 ? destinationSky : daylight;
        public bool IsLightingSettled => !pending && weight == targetWeight;

        /// <summary>
        /// Fade towards a destination's sky and moonlight, or back to daylight for null. <see cref="TickLighting"/> advances the fade;
        /// <paramref name="immediate"/> applies the end state at once, for releasing the world.
        /// </summary>
        public void SetDestinationLighting(MapDestination destination, bool immediate = false)
        {
            var requested = destination && destination.selectionSky ? destination : null;
            bool daylightNow = !pending && weight <= 0 && targetWeight <= 0;
            if (!requested && daylightNow) return;
            if (daylightNow && !CaptureDaylight()) return;
            pending = null;
            if (requested && requested.selectionSky != destinationSky && weight > 0 && !immediate)
            {
                // Another destination's sky: let the current one fade out through daylight, then fade the new one in.
                pending = requested;
                targetWeight = 0;
            }
            else
            {
                if (requested) Layer(requested);
                targetWeight = requested ? 1 : 0;
            }
            if (immediate) weight = targetWeight;
            Apply();
        }

        public void TickLighting(float deltaTime)
        {
            if (!sky || IsLightingSettled) return;
            weight = Mathf.MoveTowards(weight, targetWeight, deltaTime / Mathf.Max(.05f, lightingFadeSeconds));
            if (pending && weight <= 0) { Layer(pending); pending = null; targetWeight = 1; }
            Apply();
        }

        private bool CaptureDaylight()
        {
            sky = lens ? lens.GetComponent<Skybox>() : null;
            if (!sky || !sky.material) return false;
            daylight = sky.material;
            if (keyLight) { daylightColor = keyLight.color; daylightStrength = keyLight.intensity; }
            if (sea)
            {
                daylightSea ??= new MaterialPropertyBlock();
                sea.GetPropertyBlock(daylightSea);
                seaProperties ??= new MaterialPropertyBlock();
            }
            return true;
        }

        /// <summary>Puts a destination's sky on the fade material's second layer, over the daylight sky.</summary>
        private void Layer(MapDestination destination)
        {
            destinationSky = destination.selectionSky;
            destinationColor = destination.lightTint;
            destinationStrength = destination.lightStrength;
            bool crossfade = destinationSky.shader == daylight.shader && daylight.HasProperty(Fade);
            if (!crossfade) { Release(ref fade); return; }
            if (!fade) fade = new Material(daylight) { name = "Map selection · sky fade", hideFlags = HideFlags.HideAndDontSave };
            else { fade.shader = daylight.shader; fade.CopyPropertiesFromMaterial(daylight); }
            fade.SetTexture(FadeTex, destinationSky.GetTexture(Tex));
            fade.SetColor(FadeTint, destinationSky.GetColor(Tint));
            fade.SetFloat(FadeExposure, destinationSky.GetFloat(Exposure));
            fade.SetFloat(FadeStars, destinationSky.GetFloat(Stars));
            fade.SetFloat(FadeRotation, destinationSky.GetFloat(Rotation));
            fade.SetFloat(FadeHorizon, destinationSky.GetFloat(HorizonLift));
        }

        private void Apply()
        {
            float w = Mathf.SmoothStep(0, 1, weight);
            if (w <= 0) sky.material = daylight;
            else if (w >= 1) sky.material = destinationSky;
            else if (fade) { fade.SetFloat(Fade, w); sky.material = fade; }
            else sky.material = w < .5f ? daylight : destinationSky; // skies on different shaders cannot blend
            if (keyLight)
            {
                keyLight.color = Color.Lerp(daylightColor, destinationColor, w);
                keyLight.intensity = Mathf.Lerp(daylightStrength, daylightStrength * destinationStrength, w);
            }
            if (!sea) return;
            sea.SetPropertyBlock(daylightSea);
            if (w <= 0) return;
            sea.GetPropertyBlock(seaProperties);
            var moonlit = Color.Lerp(Color.white, destinationColor.linear, .8f) * destinationStrength;
            seaProperties.SetColor(SeaTint, Color.Lerp(Color.white, moonlit, w));
            // The sea reflects the sky only faintly, so its reflection cubemap switches at mid-fade rather than blending.
            if (w >= .5f && destinationSky.GetTexture(Tex) is Cubemap cube)
            {
                seaProperties.SetTexture(SeaCube, cube);
                seaProperties.SetFloat(SeaRotation, destinationSky.GetFloat(Rotation));
                seaProperties.SetFloat(SeaHorizon, destinationSky.GetFloat(HorizonLift));
            }
            sea.SetPropertyBlock(seaProperties);
        }

        private static void Release(ref Material material)
        {
            if (!material) return;
            if (Application.isPlaying) Destroy(material); else DestroyImmediate(material);
            material = null;
        }

        private Vector3 boatOrigin;
        private Quaternion boatRotation;
        private void Awake() { if (boat) { boatOrigin = boat.localPosition; boatRotation = boat.localRotation; } }
        private void OnDestroy() { Release(ref fade); }
        private void Update()
        {
            if (!boat) return;
            float t = Time.unscaledTime;
            boat.localPosition = boatOrigin + Vector3.up * (Mathf.Sin(t * 1.7f) * .045f);
            boat.localRotation = boatRotation * Quaternion.Euler(Mathf.Sin(t) * 2, 0, Mathf.Sin(t * 1.3f) * 2);
        }
    }
}
