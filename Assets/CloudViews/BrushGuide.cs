using UnityEngine;
using UnityEngine.UI;

// The volume shader draws the envelope. Keep the crosshair in screen space.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class BrushGuide : MaskableGraphic
{
    public static readonly Color SnapColor=new(.35f,1,.72f);
    public static readonly Color SkyColor=new(.45f,.8f,1);
    Vector2 reticle;
    public void Aim(Vector2 viewport,bool erase,bool hit,bool valid)
    {
        reticle=viewport;
        rectTransform.anchorMin=Vector2.zero;
        rectTransform.anchorMax=Vector2.one;
        rectTransform.sizeDelta=Vector2.zero;
        color=!valid?Color.white:erase?new Color(1,.46f,.25f):hit?SnapColor:SkyColor;
        SetVerticesDirty();
    }
    static void Line(VertexHelper mesh,Vector2 a,Vector2 b,float width,Color tint)
    {
        Vector2 n=Vector2.Perpendicular(b-a).normalized*(width*.5f);
        int i=mesh.currentVertCount;
        mesh.AddVert(a+n,tint,Vector2.zero);mesh.AddVert(b+n,tint,Vector2.zero);
        mesh.AddVert(b-n,tint,Vector2.zero);mesh.AddVert(a-n,tint,Vector2.zero);
        mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i,i+2,i+3);
    }
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var c0=Vector2.Scale(reticle-Vector2.up,rectTransform.rect.size);
        for(int i=0;i<4;i++)
        {
            var dir=i==0?Vector2.right:i==1?Vector2.up:i==2?Vector2.down:Vector2.left;
            Line(mesh,c0+3*dir,c0+11*dir,3,new Color(.08f,.05f,.035f,.85f));
            Line(mesh,c0+4*dir,c0+10*dir,1.5f,color);
        }
    }
}
