using UnityEngine;
using UnityEngine.UI;
namespace Noddsay.Nodleihi.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ResultCrownGraphic:MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();var r=rectTransform.rect;
            Vector3 P(Vector2 p)=>new Vector3(r.xMin+r.width*p.x,r.yMin+r.height*p.y);
            var points=new[]{new Vector2(.1f,.16f),new Vector2(.9f,.16f),new Vector2(.97f,.82f),new Vector2(.72f,.57f),new Vector2(.5f,.98f),new Vector2(.28f,.57f),new Vector2(.03f,.82f)};
            vh.AddVert(P(new Vector2(.5f,.4f)),new Color(1,.72f,.12f),Vector2.zero);
            for(int i=0;i<points.Length;i++)vh.AddVert(P(points[i]),Color.Lerp(new Color(1,.47f,.04f),new Color(1,.92f,.35f),points[i].y),Vector2.zero);
            for(int i=0;i<points.Length;i++)vh.AddTriangle(0,i+1,(i+1)%points.Length+1);
        }
    }
}
