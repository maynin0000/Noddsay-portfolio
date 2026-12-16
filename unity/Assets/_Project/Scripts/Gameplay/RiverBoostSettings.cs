using UnityEngine;

namespace Noddsay.Gameplay
{
    [CreateAssetMenu(menuName = "noddsay/River Boost Settings")]
    public sealed class RiverBoostSettings : ScriptableObject
    {
        [Header("Movement")]
        [Tooltip("Fixed boost speed in metres per second along the route. Every entry speed, standing still included, is driven to exactly this speed; it is not a multiplier.")]
        [Min(.1f)] public float targetSpeed = 12f;
        [Min(.01f)] public float duration = 1.5f;
        [Tooltip("While a pad boost runs the bow turns towards the current route tangent at this rate (degrees per second); 0 keeps the old sideways slide. Paddle steering stays separate.")]
        [Min(0f)] public float headingFollowDegreesPerSecond = 120f;
        [Header("Tiles and water fit (metres)")]
        [Min(.1f)] public float tileSize = 3.2f;
        [Min(0f)] public float gap = .35f;
        [Min(0f)] public float surfaceClearance = .06f;
        [Min(0f)] public float bankMargin = .2f;
        [Min(.1f)] public float triggerHeight = 2.4f;
        [Range(2, 40)] public int surfaceGrid = 20;
        [Min(.001f)] public float surfaceTolerance = .01f;
        [Header("Placement markers")]
        [Min(0f)] public float mergeDistance = 2f;
        [Min(0f)] public float mergeGapTolerance = 1.6f;
        [Min(0f)] public float maximumRouteAdjustment = 3.2f;
        [Header("Camera feedback")]
        [Min(.01f)] public float effectFadeIn = .06f;
        [Min(.01f)] public float effectFadeOut = .18f;
        [Range(0f, 25f)] public float fieldOfViewExpansion = 9f;

        private void OnValidate()
        {
            targetSpeed = Mathf.Max(.1f, targetSpeed);
            duration = Mathf.Max(.01f, duration);
            headingFollowDegreesPerSecond = Mathf.Max(0f, headingFollowDegreesPerSecond);
            tileSize = Mathf.Max(.1f, tileSize);
            gap = Mathf.Max(0f, gap);
            surfaceClearance = Mathf.Max(0f, surfaceClearance);
            bankMargin = Mathf.Max(0f, bankMargin);
            triggerHeight = Mathf.Max(.1f, triggerHeight);
            surfaceGrid = Mathf.Clamp(surfaceGrid, 2, 40);
            surfaceTolerance = Mathf.Max(.001f, surfaceTolerance);
            mergeDistance = Mathf.Max(0f, mergeDistance);
            mergeGapTolerance = Mathf.Max(0f, mergeGapTolerance);
            maximumRouteAdjustment = Mathf.Max(0f, maximumRouteAdjustment);
            effectFadeIn = Mathf.Max(.01f, effectFadeIn);
            effectFadeOut = Mathf.Max(.01f, effectFadeOut);
            fieldOfViewExpansion = Mathf.Clamp(fieldOfViewExpansion, 0f, 25f);
        }

        public void Validate()
        {
            float[] values = { targetSpeed, duration, headingFollowDegreesPerSecond, tileSize, gap, surfaceClearance, bankMargin,
                triggerHeight, surfaceTolerance, mergeDistance, mergeGapTolerance, maximumRouteAdjustment,
                effectFadeIn, effectFadeOut, fieldOfViewExpansion };
            foreach (float value in values)
                if (float.IsNaN(value) || float.IsInfinity(value)) throw new System.InvalidOperationException(name + ": boost settings must be finite.");
            if (targetSpeed < .1f || duration <= 0f || headingFollowDegreesPerSecond < 0f || tileSize <= 0f || gap < 0f || surfaceClearance < 0f
                || bankMargin < 0f || triggerHeight <= 0f || surfaceTolerance <= 0f || surfaceGrid < 2 || surfaceGrid > 40
                || mergeDistance < 0f || mergeGapTolerance < 0f || maximumRouteAdjustment < 0f
                || effectFadeIn <= 0f || effectFadeOut <= 0f || fieldOfViewExpansion < 0f)
                throw new System.InvalidOperationException(name + ": invalid boost settings.");
        }
    }
}
