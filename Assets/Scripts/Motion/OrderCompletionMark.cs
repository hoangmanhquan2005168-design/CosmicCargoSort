using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    // Vector UI geometry: independent of font glyph coverage and sprite imports.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class OrderCompletionMark : MaskableGraphic
    {
        public static readonly Color Green=new Color(.08f,.70f,.24f,1);
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();var rect=GetPixelAdjustedRect();
            Vector2 a=new Vector2(-.30f,.02f),b=new Vector2(-.08f,-.20f),c=new Vector2(.31f,.30f);
            // A compact, softly outlined game glyph rather than a long text-like tick.
            Color edge=new Color(.025f,.38f,.11f,color.a);
            Stroke(mesh,a,b,.205f,edge);Stroke(mesh,b,c,.205f,edge);
            Disc(mesh,a,.1025f,edge);Disc(mesh,b,.1025f,edge);Disc(mesh,c,.1025f,edge);
            Stroke(mesh,a,b,.145f,color);Stroke(mesh,b,c,.145f,color);
            Disc(mesh,a,.0725f,color);Disc(mesh,b,.0725f,color);Disc(mesh,c,.0725f,color);
            // Keep the existing text anchor, with breathing room inside its rectangle.
            rect=new Rect(rect.center.x-rect.width*.37f,rect.center.y-rect.height*.43f,rect.width*.74f,rect.height*.86f);
            Vector2 min=new Vector2(float.PositiveInfinity,float.PositiveInfinity),max=-min;
            UIVertex vertex=default;
            for(int i=0;i<mesh.currentVertCount;i++){mesh.PopulateUIVertex(ref vertex,i);min=Vector2.Min(min,vertex.position);max=Vector2.Max(max,vertex.position);}
            for(int i=0;i<mesh.currentVertCount;i++){
                mesh.PopulateUIVertex(ref vertex,i);var p=vertex.position;
                vertex.position=new Vector3(rect.xMin+(p.x-min.x)/(max.x-min.x)*rect.width,rect.yMin+(p.y-min.y)/(max.y-min.y)*rect.height,0);
                mesh.SetUIVertex(vertex,i);
            }
        }
        private static void Stroke(VertexHelper mesh,Vector2 a,Vector2 b,float width,Color tint)
        {
            var d=(b-a).normalized;var n=new Vector2(-d.y,d.x)*width*.5f;int start=mesh.currentVertCount;
            mesh.AddVert(a+n,tint,Vector2.zero);mesh.AddVert(a-n,tint,Vector2.zero);
            mesh.AddVert(b-n,tint,Vector2.zero);mesh.AddVert(b+n,tint,Vector2.zero);
            mesh.AddTriangle(start,start+1,start+2);mesh.AddTriangle(start,start+2,start+3);
        }
        private static void Disc(VertexHelper mesh,Vector2 center,float radius,Color tint)
        {
            int start=mesh.currentVertCount;mesh.AddVert(center,tint,Vector2.zero);
            const int sides=10;
            for(int i=0;i<=sides;i++){
                float angle=i*Mathf.PI*2/sides;
                mesh.AddVert(center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius,tint,Vector2.zero);
                if(i>0)mesh.AddTriangle(start,start+i,start+i+1);
            }
        }
    }
}
