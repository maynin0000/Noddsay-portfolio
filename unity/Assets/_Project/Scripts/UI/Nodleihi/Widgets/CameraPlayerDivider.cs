using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Sibling of the video feed: remains visible for both video and fallback poses.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CameraPlayerDivider : MaskableGraphic
    {
        public RaceActionStyle style;
        [Range(0,1)] public float split=.5f;
        public void SetSplit(float position)
        { position=Mathf.Clamp01(position); if(Mathf.Approximately(split,position))return; split=position;SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if(!style)return;
            var r=rectTransform.rect; float x=Mathf.Lerp(r.xMin,r.xMax,split);
            float dash=Mathf.Max(1,style.dashLength),gap=Mathf.Max(1,style.dashGap);
            for(float y=r.yMax;y>r.yMin;y-=dash+gap)
            {
                float bottom=Mathf.Max(r.yMin,y-dash);
                Quad(vh,x-style.dividerWidth*.5f-1,bottom-1,x+style.dividerWidth*.5f+1,y+1,style.dividerShadow);
                Quad(vh,x-style.dividerWidth*.5f,bottom,x+style.dividerWidth*.5f,y,style.dividerColor);
            }
        }
        private static void Quad(VertexHelper v,float x0,float y0,float x1,float y1,Color c)
        { int n=v.currentVertCount;v.AddVert(new Vector2(x0,y0),c,Vector2.zero);v.AddVert(new Vector2(x0,y1),c,Vector2.zero);v.AddVert(new Vector2(x1,y1),c,Vector2.zero);v.AddVert(new Vector2(x1,y0),c,Vector2.zero);v.AddTriangle(n,n+1,n+2);v.AddTriangle(n,n+2,n+3); }
    }
}
