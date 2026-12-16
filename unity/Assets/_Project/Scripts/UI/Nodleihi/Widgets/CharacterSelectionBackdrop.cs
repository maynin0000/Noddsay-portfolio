using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Scene artwork softened by a UI material, with opposing coloured light and a diagonal bolt.</summary>
    [ExecuteAlways, RequireComponent(typeof(CanvasRenderer))]
    public sealed class CharacterSelectionBackdrop : MaskableGraphic
    {
        public Texture2D backgroundTexture;
        public Shader blurShader;
        [Range(.1f,4)] public float blurRadius = .35f;
        private RenderTexture blurred, scratch;
        private Material blurMaterial;
        private Texture source, liveSource;
        private float appliedRadius;
        private Material transitionMaterial, originalMaterial;
        private float mapReveal;
        public float MapReveal => mapReveal;
        public void SetMapReveal(float value)
        {
            mapReveal = Mathf.Clamp01(value);
            if (!transitionMaterial && mapReveal > 0)
            {
                originalMaterial = material;
                transitionMaterial = new Material(originalMaterial) { name = "Character selection · map reveal", hideFlags = HideFlags.HideAndDontSave };
                material = transitionMaterial;
            }
            if (transitionMaterial)
            {
                transitionMaterial.SetFloat("_MapReveal", mapReveal);
                transitionMaterial.SetTexture("_SharpTex", liveSource ? liveSource : backgroundTexture);
            }
        }
        public override Texture mainTexture => blurred ? blurred : backgroundTexture ? backgroundTexture : Texture2D.whiteTexture;
        public void SetLiveSource(Texture value) { liveSource=value;source=null;if(isActiveAndEnabled) RefreshBlur(); }
        protected override void OnEnable() { base.OnEnable(); RefreshBlur(); }
        private void LateUpdate() { if(liveSource||source!=backgroundTexture||!blurred||!Mathf.Approximately(appliedRadius,blurRadius)) RefreshBlur(); }
        public void RefreshBlur()
        {
            Texture input=liveSource?liveSource:backgroundTexture;
            if(!input||!blurShader) return;
            var previous=RenderTexture.active;
            const int width=384;
            int height=Mathf.Max(1,Mathf.RoundToInt((float)width*input.height/input.width));
            if(!blurred||blurred.width!=width||blurred.height!=height)
            {
                ReleaseBlur();
                blurred=Target("Character selection · blur",width,height);
                scratch=Target("Character selection · blur scratch",width,height);
                SetMaterialDirty();
            }
            if(!blurMaterial) blurMaterial=new Material(blurShader){hideFlags=HideFlags.HideAndDontSave};
            try
            {
                Graphics.Blit(input,blurred);
                for(int i=0;i<3;i++)
                {
                    float radius = blurRadius * (1 - mapReveal);
                    blurMaterial.SetVector("_Direction",new Vector4(radius/width,0,0,0));Graphics.Blit(blurred,scratch,blurMaterial);
                    blurMaterial.SetVector("_Direction",new Vector4(0,radius/height,0,0));Graphics.Blit(scratch,blurred,blurMaterial);
                }
                source=input;appliedRadius=blurRadius;
                if (transitionMaterial) transitionMaterial.SetTexture("_SharpTex", input);
            }
            finally {RenderTexture.active=previous;}
        }
        private static RenderTexture Target(string name,int width,int height)
        {
            var value=new RenderTexture(width,height,0,RenderTextureFormat.ARGB32){name=name,hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            value.Create();return value;
        }
        protected override void OnDisable() { ReleaseTransition();ReleaseBlur();base.OnDisable(); }
        protected override void OnDestroy() { ReleaseTransition();ReleaseBlur();base.OnDestroy(); }
        private void ReleaseTransition()
        {
            mapReveal = 0;
            if (!transitionMaterial) return;
            material = originalMaterial;
            Dispose(transitionMaterial); transitionMaterial = null; originalMaterial = null;
        }
        private void ReleaseBlur()
        {
            if(blurred){blurred.Release();Dispose(blurred);blurred=null;}
            if(scratch){scratch.Release();Dispose(scratch);scratch=null;}
            if(blurMaterial){Dispose(blurMaterial);blurMaterial=null;}
            source=null;
        }
        private static void Dispose(Object value) { if(Application.isPlaying) Destroy(value);else DestroyImmediate(value); }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = GetPixelAdjustedRect();
            Vector2[] points = { new Vector2(0,0), new Vector2(0,1), new Vector2(1,1), new Vector2(1,0) };
            foreach (var p in points)
            {
                var vertex = UIVertex.simpleVert;
                vertex.position = new Vector3(r.xMin + p.x*r.width, r.yMin + p.y*r.height);
                vertex.uv0 = p; vertex.color = color; vh.AddVert(vertex);
            }
            vh.AddTriangle(0,1,2); vh.AddTriangle(0,2,3);
        }
    }
}
