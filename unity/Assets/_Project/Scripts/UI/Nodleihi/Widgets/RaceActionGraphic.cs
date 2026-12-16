using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Resolution independent ring or SOS badge; no generated textures/material instances.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RaceActionGraphic : MaskableGraphic
    {
        public enum Shape { ComboRing, SosBadge }
        public RaceActionStyle style;
        public Shape shape;
        private int value, capacity = 10;
        private bool maximum;
        private float glowVisibility;
        public float GlowVisibility => glowVisibility;
        /// <summary>Stable body and shadow bounds; the animated MAX halo is decorative.</summary>
        public Rect LayoutBounds
        {
            get
            {
                var rect = rectTransform.rect;
                if (shape != Shape.ComboRing) return rect;
                float outer = Mathf.Min(rect.width, rect.height) * .46f;
                return Rect.MinMaxRect(rect.center.x - outer - 3, rect.center.y - outer - 6,
                    rect.center.x + outer + 3, rect.center.y + outer + 2);
            }
        }
        public void Present(int count, int total, bool max)
        {
            total = Mathf.Max(1, total);
            count = Mathf.Clamp(count, 0, total);
            if (value == count && capacity == total && maximum == max) return;
            value = count; capacity = total; maximum = max; SetVerticesDirty();
        }
        private void Update()
        {
            if (!style || shape != Shape.ComboRing) return;
            float target = maximum && style.maxGlowEnabled ? 1f : 0f;
            float previous = glowVisibility;
            glowVisibility = Mathf.MoveTowards(previous, target, Time.unscaledDeltaTime / Mathf.Max(.01f, style.maxGlowFadeSeconds));
            if (glowVisibility != previous || glowVisibility > 0 || (maximum && style.maxShimmerSpeed > 0)) SetVerticesDirty();
        }
        protected override void OnDisable()
        {
            // Returning to the race must not retain the previous match's glow.
            glowVisibility = 0;
            maximum = false;
            base.OnDisable();
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (!style) return;
            Rect r = rectTransform.rect; Vector2 center = r.center;
            if (shape == Shape.SosBadge)
            {
                Vector2 radius = new Vector2(r.width*.48f, r.height*.40f);
                Ellipse(vh, center + Vector2.down*3, radius, style.ink);
                Ellipse(vh, center, radius, color);
                Triangle(vh, center + new Vector2(radius.x*.25f,-radius.y*.75f), center + new Vector2(radius.x*.4f,-r.height*.5f), center + new Vector2(radius.x*.6f,-radius.y*.65f), color);
                Ellipse(vh, center, radius - Vector2.one*3, style.cream);
                return;
            }
            float outer = Mathf.Min(r.width,r.height)*.46f;
            if (glowVisibility > 0 && style.maxGlowSpread > 0)
                Aura(vh, center, outer + 2);
            Ellipse(vh, center + Vector2.down*3, Vector2.one*(outer+3), style.ink);
            Ellipse(vh, center, Vector2.one*(outer+2), style.gold);
            Ellipse(vh, center, Vector2.one*(outer-1), style.ink);
            float radiusOut = outer - 4, radiusIn = radiusOut*(1-style.ringWidth);
            for(int i=0;i<capacity;i++)
            {
                Color c = maximum ? style.maxSpectrum.Evaluate(Mathf.Repeat(i/(float)capacity + Time.unscaledTime*style.maxShimmerSpeed,1)) : i<value ? style.charged : style.empty;
                float gap = Mathf.Min(style.segmentGapDegrees, 180f/capacity);
                Arc(vh,center,radiusIn,radiusOut,90-i*360f/capacity-gap*.5f,90-(i+1)*360f/capacity+gap*.5f,c);
            }
            Ellipse(vh,center,Vector2.one*(radiusIn-2),maximum ? style.cream : style.ink);
        }
        private void Aura(VertexHelper vh, Vector2 center, float radius)
        {
            // Smooth vertex colour falloff keeps the aura soft without extra textures,
            // material instances or a scene-wide post-processing dependency.
            const int segments = 72, bands = 12;
            float phase = Time.unscaledTime * style.maxGlowCyclesPerSecond;
            float pulse = .88f + .12f * Mathf.Sin(phase * Mathf.PI * 2);
            float spread = style.maxGlowSpread * pulse;
            int first = vh.currentVertCount;
            for (int band = 0; band <= bands; band++)
            {
                float distance = band / (float)bands;
                float falloff = 1f - Mathf.SmoothStep(0, 1, distance);
                float wave = Mathf.Exp(-Mathf.Pow((distance - Mathf.Repeat(phase, 1)) * 4f, 2)) * .14f;
                for (int segment = 0; segment <= segments; segment++)
                {
                    float turn = segment / (float)segments;
                    float angle = turn * Mathf.PI * 2;
                    float colourPhase = Mathf.Repeat(turn + Time.unscaledTime * style.maxShimmerSpeed, 1);
                    Color tint = style.maxSpectrum.Evaluate(colourPhase);
                    // Join the two ends of the gradient without a visible seam.
                    if (colourPhase > .9f) tint = Color.Lerp(tint, style.maxSpectrum.Evaluate(0), (colourPhase - .9f) * 10f);
                    tint = Color.Lerp(tint, Color.white, .2f);
                    tint.a = style.maxGlowOpacity * glowVisibility * falloff * (pulse + wave);
                    float wisp = 1f + .09f * Mathf.Sin(angle * 5f - phase * Mathf.PI * 2);
                    float extent = radius - 1 + distance * spread * wisp;
                    vh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * extent, tint, Vector2.zero);
                }
            }
            for (int band = 0; band < bands; band++)
                for (int segment = 0; segment < segments; segment++)
                {
                    int a = first + band * (segments + 1) + segment, b = a + segments + 1;
                    vh.AddTriangle(a, b, b + 1); vh.AddTriangle(a, b + 1, a + 1);
                }
        }
        private static void Arc(VertexHelper vh,Vector2 c,float inner,float outer,float from,float to,Color color)
        {
            int steps=Mathf.Max(2,Mathf.CeilToInt(Mathf.Abs(to-from)/4));
            for(int i=0;i<steps;i++)
            {
                float a=Mathf.Lerp(from,to,i/(float)steps)*Mathf.Deg2Rad,b=Mathf.Lerp(from,to,(i+1f)/steps)*Mathf.Deg2Rad;
                Vector2 u=new Vector2(Mathf.Cos(a),Mathf.Sin(a)),v=new Vector2(Mathf.Cos(b),Mathf.Sin(b));
                int n=vh.currentVertCount;
                vh.AddVert(c+u*inner,color,Vector2.zero); vh.AddVert(c+u*outer,color,Vector2.zero);
                vh.AddVert(c+v*outer,color,Vector2.zero); vh.AddVert(c+v*inner,color,Vector2.zero);
                vh.AddTriangle(n,n+1,n+2); vh.AddTriangle(n,n+2,n+3);
            }
        }
        private static void Ellipse(VertexHelper vh,Vector2 c,Vector2 radius,Color color)
        {
            for(int i=0;i<64;i++)
            {
                float a=i*Mathf.PI*2/64,b=(i+1)*Mathf.PI*2/64;
                Triangle(vh,c,c+Vector2.Scale(new Vector2(Mathf.Cos(a),Mathf.Sin(a)),radius),c+Vector2.Scale(new Vector2(Mathf.Cos(b),Mathf.Sin(b)),radius),color);
            }
        }
        private static void Triangle(VertexHelper vh,Vector2 a,Vector2 b,Vector2 c,Color col)
        { int n=vh.currentVertCount; vh.AddVert(a,col,Vector2.zero);vh.AddVert(b,col,Vector2.zero);vh.AddVert(c,col,Vector2.zero);vh.AddTriangle(n,n+1,n+2); }
    }
}
