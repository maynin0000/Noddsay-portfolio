using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>Camera-local feedback; the renderer reads only the component on the camera being drawn.</summary>
    [DefaultExecutionOrder(-50), DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class BoostCameraEffect : MonoBehaviour
    {
        [SerializeField] private KeyboardRowingBoat boat;
        [SerializeField] private RiverBoostSettings settings;
        [SerializeField] private BoatFollowCamera follow;
        public float Intensity { get; private set; }
        public KeyboardRowingBoat Boat => boat;

        private void Awake()
        {
            if (follow == null) follow = GetComponent<BoatFollowCamera>();
        }

        public void Configure(KeyboardRowingBoat target, RiverBoostSettings profile)
        {
            boat = target;
            settings = profile;
            follow = GetComponent<BoatFollowCamera>();
        }

        private void LateUpdate()
        {
            if (settings == null) return;
            if (boat == null && follow != null && follow.Target != null) boat = follow.Target.GetComponent<KeyboardRowingBoat>();
            float target = boat != null && boat.isActiveAndEnabled && boat.IsRiverBoostActive ? 1f : 0f;
            float seconds = target > Intensity ? settings.effectFadeIn : settings.effectFadeOut;
            Intensity = Mathf.MoveTowards(Intensity, target, Time.deltaTime / Mathf.Max(.01f, seconds));
            if (follow != null) follow.BoostFieldOfView = Intensity * settings.fieldOfViewExpansion;
        }

        private void OnDisable()
        {
            Intensity = 0f;
            if (follow != null) follow.BoostFieldOfView = 0f;
        }
    }
}
