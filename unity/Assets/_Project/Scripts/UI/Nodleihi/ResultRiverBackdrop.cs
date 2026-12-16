using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Quiet riverbank composition, kept separate from the busy title key art.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ResultRiverBackdrop : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();var r=rectTransform.rect;
            Vector2 Point(float x,float y)=>new Vector2(r.xMin+x*r.width,r.yMin+y*r.height);
            void Quad(float x,float y,float w,float h,Color c,Color top)
            {
                int n=vh.currentVertCount;vh.AddVert(Point(x,y),c,Vector2.zero);vh.AddVert(Point(x+w,y),c,Vector2.zero);
                vh.AddVert(Point(x+w,y+h),top,Vector2.zero);vh.AddVert(Point(x,y+h),top,Vector2.zero);
                vh.AddTriangle(n,n+1,n+2);vh.AddTriangle(n,n+2,n+3);
            }
            void Triangle(Vector2 a,Vector2 b,Vector2 c,Color tint)
            {int n=vh.currentVertCount;vh.AddVert(Point(a.x,a.y),tint,Vector2.zero);vh.AddVert(Point(b.x,b.y),tint,Vector2.zero);vh.AddVert(Point(c.x,c.y),tint,Vector2.zero);vh.AddTriangle(n,n+1,n+2);}
            void Oval(float x,float y,float w,float h,Color tint)
            {
                int n=vh.currentVertCount;vh.AddVert(Point(x,y),tint,Vector2.zero);
                for(int i=0;i<=20;i++){float a=i*Mathf.PI*2/20;vh.AddVert(Point(x+Mathf.Cos(a)*w*.5f,y+Mathf.Sin(a)*h*.5f),tint,Vector2.zero);if(i>0)vh.AddTriangle(n,n+i,n+i+1);}
            }
            var sky=new Color(.60f,.86f,.94f);Quad(0,0,1,1,sky,new Color(.25f,.65f,.83f));
            var leaf=new Color(.29f,.52f,.38f);var cloud=new Color(.96f,.98f,.93f,.55f);
            foreach(float x in new[]{.12f,.58f,.88f})
            {
                Oval(x,.85f,.12f,.035f,cloud);Oval(x-.025f,.867f,.055f,.05f,cloud);Oval(x+.025f,.865f,.06f,.04f,cloud);
            }
            // Quiet tropical islets replace the title art's dense cliffs and waterfalls.
            foreach(float x in new[]{.04f,.46f,.82f})
            {
                Quad(x,.54f,.19f,.045f,new Color(.64f,.66f,.51f),new Color(.74f,.73f,.55f));
                Triangle(new Vector2(x,.54f),new Vector2(x+.19f,.54f),new Vector2(x+.12f,.63f),new Color(.64f,.66f,.51f));
                Oval(x+.095f,.61f,.19f,.045f,new Color(.38f,.62f,.43f));
                for(int i=0;i<3;i++){Quad(x+.055f+i*.04f,.61f,.004f,.045f,new Color(.53f,.48f,.32f),new Color(.53f,.48f,.32f));Oval(x+.057f+i*.04f,.659f,.052f,.047f,new Color(.36f,.59f,.43f));}
            }
            Quad(0,.25f,1,.32f,new Color(.07f,.58f,.70f),new Color(.28f,.72f,.79f));
            for(int i=0;i<16;i++){float x=Mathf.Repeat(i*.173f,1);Quad(x,.31f+(i%5)*.045f,.035f+(i%3)*.02f,.002f,new Color(.77f,.96f,.94f,.45f),new Color(.77f,.96f,.94f,.45f));}
            Quad(0,0,1,.275f,new Color(.76f,.60f,.37f),new Color(.94f,.84f,.61f));
            Triangle(new Vector2(0,.27f),new Vector2(.57f,.27f),new Vector2(0,.40f),new Color(.94f,.84f,.61f));
            Triangle(new Vector2(.50f,.27f),new Vector2(1,.39f),new Vector2(1,.27f),new Color(.94f,.84f,.61f));
            // Edge greenery frames the bank while leaving the records and characters clear.
            for(int i=0;i<4;i++)
            {
                float y=.02f+i*.025f;Oval(.006f,y,.055f,.045f,leaf);Oval(.994f,y,.055f,.045f,leaf);
            }
            // One palm at the far edge suggests the river setting without competing with the cast.
            Quad(.975f,.37f,.008f,.18f,new Color(.56f,.39f,.23f),new Color(.67f,.49f,.27f));
            Oval(.96f,.565f,.07f,.024f,leaf);Oval(.99f,.565f,.07f,.024f,leaf);Oval(.978f,.59f,.028f,.065f,leaf);
        }
    }
}
