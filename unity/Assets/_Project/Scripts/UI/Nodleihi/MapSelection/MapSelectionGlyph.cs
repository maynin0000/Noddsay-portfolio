using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>Small vector symbols remain crisp at any canvas scale and require no font glyphs.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MapSelectionGlyph : MaskableGraphic
    {
        public enum Shape { Check, Lock, Star, Arrow, Compass, Back, StartFlag, Home }
        public Shape shape;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (shape == Shape.Check)
            {
                Line(mesh, new Vector2(.18f,.49f),new Vector2(.42f,.25f),.13f);
                Line(mesh, new Vector2(.42f,.25f),new Vector2(.85f,.78f),.13f);
            }
            else if(shape == Shape.Lock)
            {
                Quad(mesh,new Vector2(.19f,.08f),new Vector2(.81f,.6f));
                for(int i=0;i<20;i++)
                {
                    float a=i*Mathf.PI/20, b=(i+1)*Mathf.PI/20;
                    Line(mesh,new Vector2(.5f+Mathf.Cos(a)*.23f,.59f+Mathf.Sin(a)*.3f),new Vector2(.5f+Mathf.Cos(b)*.23f,.59f+Mathf.Sin(b)*.3f),.1f);
                }
            }
            else if(shape == Shape.Back)
            {
                Line(mesh,new Vector2(.65f,.8f),new Vector2(.35f,.5f),.12f);
                Line(mesh,new Vector2(.35f,.5f),new Vector2(.65f,.2f),.12f);
            }
            else if(shape == Shape.Arrow)
            {
                Line(mesh,new Vector2(.2f,.5f),new Vector2(.8f,.5f),.11f);
                Line(mesh,new Vector2(.54f,.78f),new Vector2(.82f,.5f),.11f);
                Line(mesh,new Vector2(.54f,.22f),new Vector2(.82f,.5f),.11f);
            }
            else if(shape == Shape.StartFlag)
            {
                Quad(mesh,new Vector2(.14f,.08f),new Vector2(.22f,.94f));
                Quad(mesh,new Vector2(.08f,.04f),new Vector2(.28f,.11f));
                for(int row=0;row<3;row++)for(int column=0;column<4;column++)
                {
                    if((row+column)%2!=0)continue;
                    var cell=new Vector2(.22f+column*.17f,.48f+row*.14f);
                    Quad(mesh,cell,cell+new Vector2(.17f,.14f));
                }
                Line(mesh,new Vector2(.22f,.48f),new Vector2(.90f,.48f),.025f);
                Line(mesh,new Vector2(.22f,.90f),new Vector2(.90f,.90f),.025f);
                Line(mesh,new Vector2(.90f,.48f),new Vector2(.90f,.90f),.025f);
            }
            else if(shape == Shape.Home)
            {
                Triangle(mesh,new Vector2(.05f,.48f),new Vector2(.5f,.93f),new Vector2(.95f,.48f));
                Quad(mesh,new Vector2(.71f,.70f),new Vector2(.81f,.91f));
                Quad(mesh,new Vector2(.18f,.09f),new Vector2(.40f,.52f));
                Quad(mesh,new Vector2(.60f,.09f),new Vector2(.82f,.52f));
                Quad(mesh,new Vector2(.40f,.35f),new Vector2(.60f,.52f));
            }
            else
            {
                int points=shape==Shape.Star?10:8;
                for(int i=0;i<points;i++)
                {
                    float a=Mathf.PI/2+i*2*Mathf.PI/points,b=Mathf.PI/2+(i+1)*2*Mathf.PI/points;
                    Triangle(mesh,new Vector2(.5f,.5f),new Vector2(.5f,.5f)+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*(i%2==0?.48f:.22f),new Vector2(.5f,.5f)+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*(i%2==0?.22f:.48f));
                }
            }
        }
        private void Quad(VertexHelper mesh,Vector2 a,Vector2 b)
        { Triangle(mesh,a,new Vector2(a.x,b.y),b); Triangle(mesh,a,b,new Vector2(b.x,a.y)); }
        private void Line(VertexHelper mesh,Vector2 a,Vector2 b,float width)
        {
            Vector2 n=new Vector2(-(b-a).y,(b-a).x).normalized*width*.5f;
            Triangle(mesh,a-n,a+n,b+n); Triangle(mesh,a-n,b+n,b-n);
        }
        private void Triangle(VertexHelper mesh,Vector2 a,Vector2 b,Vector2 c)
        { int i=mesh.currentVertCount; Vertex(mesh,a); Vertex(mesh,b); Vertex(mesh,c); mesh.AddTriangle(i,i+1,i+2); }
        private void Vertex(VertexHelper mesh,Vector2 p)
        {
            Rect r=rectTransform.rect; var v=UIVertex.simpleVert;
            v.position=new Vector3(r.xMin+p.x*r.width,r.yMin+p.y*r.height); v.color=color; mesh.AddVert(v);
        }
    }
}
