using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>A quiet two-head-tall placeholder for an unchosen player.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CharacterEmptySilhouette : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = GetPixelAdjustedRect();
            // Sample the union once, so transparent limbs never darken where they meet.
            const int columns=80, rows=120;
            for(int y=0;y<=rows;y++) for(int x=0;x<=columns;x++)
            {
                Vector2 uv=new Vector2((float)x/columns,(float)y/rows);
                Vector2 p=new Vector2((uv.x-.5f)*r.width/r.height,uv.y);
                float d=(p-new Vector2(0,.74f)).magnitude-.22f;
                d=SmoothUnion(d,Capsule(p,new Vector2(0,.49f),new Vector2(0,.29f),.105f),.035f);
                d=SmoothUnion(d,Capsule(p,new Vector2(-.09f,.46f),new Vector2(-.18f,.29f),.05f),.035f);
                d=SmoothUnion(d,Capsule(p,new Vector2(.09f,.46f),new Vector2(.18f,.29f),.05f),.035f);
                d=SmoothUnion(d,Capsule(p,new Vector2(-.06f,.27f),new Vector2(-.085f,.08f),.06f),.028f);
                d=SmoothUnion(d,Capsule(p,new Vector2(.06f,.27f),new Vector2(.085f,.08f),.06f),.028f);
                var vertex=UIVertex.simpleVert;
                vertex.position=new Vector3(r.xMin+uv.x*r.width,r.yMin+uv.y*r.height);
                Color tint=color;tint.a*=Mathf.Clamp01(.5f-d*rows);vertex.color=tint;vh.AddVert(vertex);
            }
            for(int y=0;y<rows;y++)for(int x=0;x<columns;x++)
            {int a=y*(columns+1)+x;vh.AddTriangle(a,a+columns+1,a+1);vh.AddTriangle(a+1,a+columns+1,a+columns+2);}
        }
        private static float SmoothUnion(float a,float b,float radius)
        {
            float h=Mathf.Clamp01(.5f+.5f*(b-a)/radius);
            return Mathf.Lerp(b,a,h)-radius*h*(1-h);
        }
        private static float Capsule(Vector2 p,Vector2 a,Vector2 b,float radius)
        {
            Vector2 ab=b-a;
            return (p-a-ab*Mathf.Clamp01(Vector2.Dot(p-a,ab)/ab.sqrMagnitude)).magnitude-radius;
        }
    }
}
