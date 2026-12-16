using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Reuses a small blurred alpha texture for a smooth, model-shaped UI cast shadow.</summary>
    [RequireComponent(typeof(RawImage))]
    public sealed class CharacterPreviewEffects : MonoBehaviour
    {
        public Shader blurShader;
        private RawImage viewport;
        private Material original, composite, blur;
        private RenderTexture shadow, scratch;

        private void OnEnable() => viewport = GetComponent<RawImage>();
        private void LateUpdate()
        {
            if (!viewport || !viewport.texture || !blurShader) return;
            if (!composite)
            {
                original = viewport.material;
                composite = new Material(original) { hideFlags = HideFlags.HideAndDontSave };
                blur = new Material(blurShader) { hideFlags = HideFlags.HideAndDontSave };
                int height = Mathf.RoundToInt(128f*viewport.texture.height/viewport.texture.width);
                shadow = Target("Character silhouette shadow", height);
                scratch = Target("Character silhouette shadow scratch", height);
                viewport.material = composite;
                composite.SetTexture("_ShadowTex", shadow);
            }
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(viewport.texture, shadow);
                for (int pass = 0; pass < 2; pass++)
                {
                    blur.SetVector("_Direction", new Vector4(.9f/shadow.width, 0, 0, 0));
                    Graphics.Blit(shadow, scratch, blur);
                    blur.SetVector("_Direction", new Vector4(0, .9f/shadow.height, 0, 0));
                    Graphics.Blit(scratch, shadow, blur);
                }
                composite.SetFloat("_ShadowReady", 1);
            }
            finally { RenderTexture.active = previous; }
        }
        private static RenderTexture Target(string name, int height)
        {
            var target = new RenderTexture(128,height,0,RenderTextureFormat.ARGB32)
            {
                name = name, hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            target.Create();
            return target;
        }
        private void OnDisable() => Release();
        private void OnDestroy() => Release();
        private void Release()
        {
            if (viewport && composite && viewport.material == composite) viewport.material = original;
            if (composite) Destroy(composite);
            if (blur) Destroy(blur);
            if (shadow) { shadow.Release(); Destroy(shadow); }
            if (scratch) { scratch.Release(); Destroy(scratch); }
            composite = blur = original = null;
            shadow = scratch = null;
        }
    }
}
