using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>A rounded cream badge and chunky pencil matching the game's action buttons.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CharacterTeamEditIcon : MaskableGraphic
    {
        public Vector2 VisualCenter => rectTransform.rect.center + Vector2.up*rectTransform.rect.height*.02f;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Circle(mesh, new Vector2(.5f,.47f), .46f, new Color(.04f,.13f,.20f,.24f));
            Circle(mesh, new Vector2(.5f,.52f), .46f, NodleihiUi.Hex("D6B77F"));
            Circle(mesh, new Vector2(.5f,.53f), .415f, NodleihiUi.Hex("FFF8DF"), true);
            Capsule(mesh,new Vector2(.37f,.40f),new Vector2(.67f,.70f),.115f,NodleihiUi.Navy);
            Capsule(mesh,new Vector2(.39f,.42f),new Vector2(.66f,.69f),.078f,NodleihiUi.Hex("F4BF4F"));
            Capsule(mesh,new Vector2(.61f,.64f),new Vector2(.67f,.70f),.077f,NodleihiUi.Hex("EF9486"));
            Capsule(mesh,new Vector2(.38f,.46f),new Vector2(.57f,.65f),.022f,new Color(1,1,.91f,.8f));
            Polygon(mesh,NodleihiUi.Navy,new Vector2(.25f,.28f),new Vector2(.29f,.48f),new Vector2(.45f,.32f));
            Polygon(mesh,NodleihiUi.Hex("FFE3A2"),new Vector2(.29f,.32f),new Vector2(.32f,.43f),new Vector2(.40f,.35f));
        }
        private void Circle(VertexHelper mesh,Vector2 centre,float radius,Color tint,bool shaded=false)
        {
            const int steps=48; int start=mesh.currentVertCount;
            Vertex(mesh,centre,tint);
            for(int i=0;i<=steps;i++)
            {
                float angle=i*Mathf.PI*2/steps;
                var p=centre+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                Color shade=shaded?Color.Lerp(NodleihiUi.Hex("F1DCAD"),tint,Mathf.Clamp01((p.y-.12f)/.55f)):tint;
                Vertex(mesh,p,shade);
                if(i>0)mesh.AddTriangle(start,start+i,start+i+1);
            }
        }
        private void Capsule(VertexHelper mesh,Vector2 a,Vector2 b,float radius,Color tint)
        {
            Vector2 direction=(b-a).normalized;
            Vector2 normal=new Vector2(-direction.y,direction.x)*radius;
            Polygon(mesh,tint,a-normal,a+normal,b+normal,b-normal);
            Circle(mesh,a,radius,tint); Circle(mesh,b,radius,tint);
        }
        private void Vertex(VertexHelper mesh,Vector2 p,Color tint)
        {
            var r=rectTransform.rect;var v=UIVertex.simpleVert;
            v.position=new Vector3(r.xMin+p.x*r.width,r.yMin+p.y*r.height);
            v.color=tint*color;mesh.AddVert(v);
        }
        private void Polygon(VertexHelper mesh, Color tint, params Vector2[] points)
        {
            int start = mesh.currentVertCount;
            foreach(var p in points) Vertex(mesh,p,tint);
            for(int i=1;i<points.Length-1;i++) mesh.AddTriangle(start,start+i,start+i+1);
        }
    }
}
