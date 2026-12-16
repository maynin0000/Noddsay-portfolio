using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>
    /// Softens the camera image behind the left navigation without covering it with an opaque panel.
    /// All intermediate images belong to this component; the source remains owned by the presentation.
    /// </summary>
    [DefaultExecutionOrder(400)]
    public sealed class MapBackdropBlur : MonoBehaviour
    {
        public RawImage viewport;
        public Shader blurShader;
        public Shader compositeShader;
        [Range(0, 1)] public float fullBlurUntil = .17f;
        [Range(0, 1)] public float blurEndsAt = .40f;
        [Range(0, 1)] public float strength = .7f;
        [Range(1, 4)] public int downsample = 2;
        [Range(1, 5)] public int iterations = 2;
        [Range(.25f, 4)] public float radius = 1.05f;
        [Tooltip("Optional pale wash applied only where the image is blurred. Alpha zero preserves original colours.")]
        public Color navigationWash = new Color(.98f, .99f, 1, .02f);

        private RenderTexture source, first, second;
        private Material blurMaterial, compositeMaterial, originalMaterial;
        private bool capturedMaterial;
        // Page entry brings back the local navigation blur along with its controls.
        [System.NonSerialized] public float reveal = 1;
        public RenderTexture BlurredTexture => first;

        public void Configure(RawImage image, Shader blur, Shader composite)
        {
            if (viewport != image || blurShader != blur || compositeShader != composite) Release();
            viewport = image;
            blurShader = blur;
            compositeShader = composite;
        }

        public void SetSource(RenderTexture texture)
        {
            if (source == texture) return;
            source = texture;
            if (viewport) viewport.texture = source;
            if (!source) ReleaseTargets();
        }

        private void LateUpdate()
        {
            // Also accepts the presenter's existing viewport assignment, so a resize cannot retain an old target.
            if (viewport && viewport.texture is RenderTexture current && current != source) SetSource(current);
            Refresh();
        }

        /// <summary>Call after an explicit camera render when capturing a frame outside the normal PlayerLoop.</summary>
        public void Refresh()
        {
            if (!source || !source.IsCreated() || !viewport || !blurShader || !compositeShader) return;
            EnsureMaterials();
            EnsureTargets();
            var previous = RenderTexture.active;
            try
            {
                // Reduced-resolution separable Gaussian filtering keeps navigation blur inexpensive.
                Graphics.Blit(source, first);
                int count = Mathf.Clamp(iterations, 1, 5);
                for (int i = 0; i < count; i++)
                {
                    float spread = radius * (1 + i * .35f);
                    blurMaterial.SetVector("_Direction", new Vector4(spread / first.width, 0, 0, 0));
                    Graphics.Blit(first, second, blurMaterial);
                    blurMaterial.SetVector("_Direction", new Vector4(0, spread / first.height, 0, 0));
                    Graphics.Blit(second, first, blurMaterial);
                }
                compositeMaterial.SetTexture("_BlurredTex", first);
                compositeMaterial.SetFloat("_FullBlurUntil", fullBlurUntil);
                compositeMaterial.SetFloat("_BlurEndsAt", Mathf.Max(fullBlurUntil + .01f, blurEndsAt));
                compositeMaterial.SetFloat("_BlurStrength", strength * reveal);
                var wash = navigationWash; wash.a *= reveal;
                compositeMaterial.SetColor("_NavigationWash", wash);
            }
            finally { RenderTexture.active = previous; }
        }

        private void EnsureMaterials()
        {
            if (!capturedMaterial)
            {
                originalMaterial = viewport.material;
                capturedMaterial = true;
            }
            if (!blurMaterial)
                blurMaterial = new Material(blurShader) { name = "Map navigation · Gaussian blur", hideFlags = HideFlags.HideAndDontSave };
            if (!compositeMaterial)
                compositeMaterial = new Material(compositeShader) { name = "Map navigation · fading blur", hideFlags = HideFlags.HideAndDontSave };
            if (viewport.material != compositeMaterial) viewport.material = compositeMaterial;
        }

        private void EnsureTargets()
        {
            int factor = Mathf.Clamp(downsample, 1, 4);
            int width = Mathf.Max(32, source.width / factor), height = Mathf.Max(32, source.height / factor);
            if (first && second && first.IsCreated() && second.IsCreated() && first.width == width && first.height == height
                && first.graphicsFormat == source.graphicsFormat) return;
            ReleaseTargets();
            var descriptor = source.descriptor;
            descriptor.width = width; descriptor.height = height;
            descriptor.depthBufferBits = 0; descriptor.msaaSamples = 1;
            descriptor.useMipMap = false; descriptor.autoGenerateMips = false;
            descriptor.enableRandomWrite = false;
            first = new RenderTexture(descriptor) { name = "Map navigation · blur A", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            second = new RenderTexture(descriptor) { name = "Map navigation · blur B", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            first.Create(); second.Create();
        }

        private void ReleaseTargets()
        {
            if (compositeMaterial) compositeMaterial.SetTexture("_BlurredTex", null);
            if (first) { first.Release(); Dispose(first); first = null; }
            if (second) { second.Release(); Dispose(second); second = null; }
        }

        public void Release()
        {
            if (viewport && capturedMaterial && viewport.material == compositeMaterial) viewport.material = originalMaterial;
            capturedMaterial = false; originalMaterial = null; source = null;
            ReleaseTargets();
            if (blurMaterial) { Dispose(blurMaterial); blurMaterial = null; }
            if (compositeMaterial) { Dispose(compositeMaterial); compositeMaterial = null; }
        }

        private void OnDisable() => Release();
        private void OnDestroy() => Release();
        private static void Dispose(Object value) { if (Application.isPlaying) Destroy(value); else DestroyImmediate(value); }
    }
}
