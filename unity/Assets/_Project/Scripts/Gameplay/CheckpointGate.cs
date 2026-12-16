using System.Collections.Generic;
using Noddsay.EnvironmentSandbox;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// The visible side of a course checkpoint: a translucent band across the river between two
    /// bank columns. White until earned, pulsing gold while it is the next gate, green once passed,
    /// and lit gold again for a moment when the boat respawns behind it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CheckpointGate : MonoBehaviour
    {
        /// <summary>Enabled gates sorted by checkpoint index, for the HUD and tests.</summary>
        public static readonly List<CheckpointGate> Instances = new List<CheckpointGate>();

        [SerializeField, Min(0), Tooltip("Index into TropicalRiverCourse.Checkpoints.")]
        private int checkpointIndex;
        [SerializeField, Tooltip("The translucent band; its colour follows the gate state.")]
        private Renderer band;
        [SerializeField] private Color pendingColor = new Color(1f, 1f, 1f, 0.28f);
        [SerializeField] private Color nextColor = new Color(1f, 0.8f, 0.3f, 0.55f);
        [SerializeField] private Color passedColor = new Color(0.35f, 0.95f, 0.5f, 0.4f);

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        [SerializeField, Tooltip("Shared course preview focus. Split races assign team 1 explicitly; per-team progress belongs in each team's HUD.")]
        private KeyboardRowingBoat boat;
        private bool subscribed;
        public KeyboardRowingBoat FocusBoat => boat;
        public void SetFocusBoat(KeyboardRowingBoat value)
        {
            Unsubscribe();
            boat = value;
            if (Application.isPlaying && isActiveAndEnabled) Subscribe();
        }
        private MaterialPropertyBlock block;
        private float highlightUntil = -100f;

        public int CheckpointIndex => checkpointIndex;
        public TropicalRiverCourse.Checkpoint Checkpoint => TropicalRiverCourse.Checkpoints[checkpointIndex];

        public void Configure(int index, Renderer bandRenderer)
        {
            checkpointIndex = index;
            band = bandRenderer;
        }

        private void OnEnable()
        {
            if (!Instances.Contains(this)) Instances.Add(this);
            Instances.Sort((a, b) => a.checkpointIndex.CompareTo(b.checkpointIndex));
            if (Application.isPlaying) Subscribe();
        }

        private void OnDisable()
        {
            Instances.Remove(this);
            Unsubscribe();
        }

        private void Subscribe()
        {
            if (subscribed) return;
            if (boat == null)
            {
                var boats = FindObjectsByType<KeyboardRowingBoat>(FindObjectsSortMode.None);
                if (boats.Length == 1) boat = boats[0];
            }
            if (boat != null) { boat.Respawned += OnRespawned; subscribed = true; }
        }

        private void Unsubscribe()
        {
            if (subscribed && boat != null) boat.Respawned -= OnRespawned;
            subscribed = false;
        }

        private void OnRespawned(string reason, int checkpoint)
        {
            if (checkpoint == checkpointIndex) highlightUntil = Time.time + 1.2f;
        }

        private void Update()
        {
            if (band == null) return;
            if (boat == null && Application.isPlaying) Subscribe();
            Color color = pendingColor;
            if (boat != null)
            {
                int passed = boat.LastCheckpointIndex;
                if (checkpointIndex <= passed) color = passedColor;
                else if (checkpointIndex == passed + 1)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f);
                    color = Color.Lerp(pendingColor, nextColor, 0.45f + 0.55f * pulse);
                }
                if (Time.time < highlightUntil)
                    color = Color.Lerp(color, nextColor, Mathf.Clamp01((highlightUntil - Time.time) / 0.4f));
            }
            if (block == null) block = new MaterialPropertyBlock();
            band.GetPropertyBlock(block);
            block.SetColor(BaseColorId, color);
            band.SetPropertyBlock(block);
        }
    }
}
