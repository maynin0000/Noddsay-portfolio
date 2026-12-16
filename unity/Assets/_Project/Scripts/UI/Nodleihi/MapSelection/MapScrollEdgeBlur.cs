using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>
    /// Blurs image detail near a scrolling viewport's top/bottom while RectMask2D softly fades all graphics.
    /// Text keeps its original SDF material; no duplicate canvas or render texture is allocated.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ScrollRect))]
    public sealed class MapScrollEdgeBlur : MonoBehaviour
    {
        public RectTransform viewport;
        public Shader blurShader;
        [Range(0, 64)] public float edgePixels = 24;
        [Range(0, 8)] public float blurRadius = 3;

        private readonly List<Graphic> graphics = new List<Graphic>();
        private readonly Dictionary<Graphic, Material> originals = new Dictionary<Graphic, Material>();
        private readonly Vector3[] corners = new Vector3[4];
        private ScrollRect scroll;
        private RectMask2D mask;
        private Material material;
        private Vector2Int originalSoftness;
        private bool hasMaskState;
        public bool HasOverflow { get; private set; }

        private void OnEnable() => Refresh();
        private void LateUpdate() => Refresh();
        private void OnDisable() => Release();
        private void OnDestroy() => Release();

        /// <summary>Also used by the editor workspace's explicit preview and verification.</summary>
        public void Refresh()
        {
            if (!scroll) scroll = GetComponent<ScrollRect>();
            if (!viewport) viewport = scroll.viewport;
            if (!viewport || !scroll.content) return;
            if (!mask) mask = viewport.GetComponent<RectMask2D>();
            if (mask && !hasMaskState)
            {
                originalSoftness = mask.softness;
                hasMaskState = true;
            }
            HasOverflow = scroll.content.rect.height > viewport.rect.height + .5f;
            if (mask)
                mask.softness = HasOverflow ? new Vector2Int(originalSoftness.x, Mathf.RoundToInt(edgePixels)) : Vector2Int.zero;
            if (!HasOverflow || !blurShader)
            {
                RestoreGraphics();
                return;
            }
            if (!material)
                material = new Material(blurShader) { name = "Map cards · soft scroll edges", hideFlags = HideFlags.HideAndDontSave };

            Canvas canvas = GetComponentInParent<Canvas>();
            Camera camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            float targetHeight = camera && camera.targetTexture ? camera.targetTexture.height : Screen.height;
            targetHeight = Mathf.Max(1, targetHeight);
            viewport.GetWorldCorners(corners);
            float bottom = RectTransformUtility.WorldToScreenPoint(camera, corners[0]).y / targetHeight;
            float top = RectTransformUtility.WorldToScreenPoint(camera, corners[1]).y / targetHeight;
            Vector4 range = new Vector4(Mathf.Min(bottom, top), Mathf.Max(bottom, top), edgePixels / targetHeight, blurRadius);
            material.SetVector("_EdgeRange", range);

            // Reuse the list so newly added destinations are supported without per-frame managed allocations.
            scroll.content.GetComponentsInChildren(true, graphics);
            foreach (Graphic graphic in graphics)
            {
                if (!graphic || graphic is TMP_Text || graphic is TMP_SubMeshUI) continue;
                if (!originals.ContainsKey(graphic))
                {
                    Material original = graphic.material;
                    // Respect any intentionally authored material beyond the default UI treatment.
                    if (original && original.shader && original.shader.name != "UI/Default") continue;
                    originals.Add(graphic, original == graphic.defaultMaterial ? null : original);
                    graphic.material = material;
                }
                // Rounded thumbnail masks use a cached stencil material cloned from our base material.
                // Keep its edge coordinates current when the Game view or viewport is resized.
                Material rendered = graphic.materialForRendering;
                if (rendered && rendered != material && rendered.HasProperty("_EdgeRange"))
                    rendered.SetVector("_EdgeRange", range);
            }
        }

        private void RestoreGraphics()
        {
            foreach (var entry in originals)
                if (entry.Key && entry.Key.material == material) entry.Key.material = entry.Value;
            originals.Clear();
        }

        /// <summary>Restores serialized UI state before an editor preview is saved or closed.</summary>
        public void Release()
        {
            RestoreGraphics();
            if (mask && hasMaskState) mask.softness = originalSoftness;
            hasMaskState = false;
            HasOverflow = false;
            if (!material) return;
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
            material = null;
        }
    }
}
