using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// Presentation of the wings item on one raft: while the boat reports a granted flight
    /// (<see cref="KeyboardRowingBoat.IsWingsGranted"/>) the raft model, rowers and oars hover above the physical hull and a
    /// wing model rocks on the deck. The Rigidbody, its colliders, the rower-head trigger and the camera target (the hull root)
    /// never move: only visual child transforms get a local offset that is written as an absolute value from their rest pose,
    /// so repeated flights cannot accumulate. Rise → hold → descent follows the boat state; the descent after an interrupted
    /// flight is purely visual. Restores the exact rest poses when the descent ends, on disable and on destroy.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WingsLiftView : MonoBehaviour
    {
        [SerializeField] private ItemEffectStyle style;
        [SerializeField, Tooltip("Visual roots lifted with the flight. Empty: every direct child that has renderers and no enabled collider (the hull box, the head trigger and the physics stay put).")]
        private Transform[] liftTargets;

        private KeyboardRowingBoat boat;
        private readonly List<Transform> lifted = new List<Transform>();
        private readonly List<Vector3> rest = new List<Vector3>();
        private Transform wings;
        private float lift01, phase;
        private bool shown;

        /// <summary>Current hover height of the visual model above the hull (metres); 0 when resting.</summary>
        public float CurrentLift { get; private set; }
        public bool IsLifted => shown;
        public ItemEffectStyle Style { get => style; set => style = value; }

        private void Awake() => boat = GetComponent<KeyboardRowingBoat>();

        private void Update()
        {
            if (boat == null || style == null) return;
            bool granted = boat.IsWingsGranted && boat.isActiveAndEnabled;
            if (granted && !shown) BeginLift();
            if (!shown) return;
            float seconds = granted ? style.riseSeconds : style.fallSeconds;
            lift01 = Mathf.MoveTowards(lift01, granted ? 1f : 0f, Time.deltaTime / Mathf.Max(.05f, seconds));
            phase += Time.deltaTime;
            ApplyOffset();
            if (!granted && lift01 <= 0f) EndLift();
        }

        private void BeginLift()
        {
            // A new flight that begins during the descent of the previous one keeps the recorded rest poses.
            if (lifted.Count == 0) CollectTargets();
            if (wings == null) wings = CreateWings();
            if (wings != null) wings.gameObject.SetActive(true);
            phase = 0f;
            shown = true;
        }

        private void CollectTargets()
        {
            lifted.Clear(); rest.Clear();
            if (liftTargets != null && liftTargets.Length > 0)
            {
                foreach (var target in liftTargets) if (target != null && target != transform) Add(target);
                return;
            }
            foreach (Transform child in transform)
            {
                if (child == wings || child.GetComponentInChildren<Renderer>(true) == null) continue;
                bool physical = false;
                foreach (var collider in child.GetComponentsInChildren<Collider>(true)) if (collider.enabled) { physical = true; break; }
                if (!physical) Add(child);
            }
        }

        private void Add(Transform target) { lifted.Add(target); rest.Add(target.localPosition); }

        private void ApplyOffset()
        {
            float eased = Mathf.SmoothStep(0f, 1f, lift01);
            float bob = lift01 > 0f ? Mathf.Sin(phase * style.bobHertz * Mathf.PI * 2f) * style.bobAmplitude * eased : 0f;
            float height = eased * style.liftHeight + bob;
            CurrentLift = height;
            for (int i = 0; i < lifted.Count; i++)
                if (lifted[i] != null) lifted[i].localPosition = rest[i] + Vector3.up * height;
            if (wings == null) return;
            wings.localPosition = style.wingOffset + Vector3.up * height;
            wings.localRotation = Quaternion.Euler(Mathf.Sin(phase * style.flapHertz * Mathf.PI * 2f) * style.flapDegrees * eased, 0f, 0f);
            wings.localScale = Vector3.one * (style.wingScale * Mathf.Lerp(.6f, 1f, eased));
        }

        private void EndLift()
        {
            RestoreRest();
            if (wings != null) wings.gameObject.SetActive(false);
            lift01 = 0f; CurrentLift = 0f; shown = false;
        }

        private void RestoreRest()
        {
            for (int i = 0; i < lifted.Count; i++)
                if (lifted[i] != null) lifted[i].localPosition = rest[i];
            lifted.Clear(); rest.Clear();
        }

        private Transform CreateWings()
        {
            if (style.wingMesh == null || style.wingMaterial == null) return null;
            var holder = new GameObject("Wings | item flight");
            holder.transform.SetParent(transform, false);
            holder.AddComponent<MeshFilter>().sharedMesh = style.wingMesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = style.wingMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            holder.SetActive(false);
            return holder.transform;
        }

        private void OnDisable()
        {
            if (shown) EndLift();
        }

        private void OnDestroy()
        {
            if (shown) RestoreRest();
            if (wings != null) Destroy(wings.gameObject);
        }
    }
}
