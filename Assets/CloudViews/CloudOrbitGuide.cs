using UnityEngine;
using UnityEngine.UI;

// This canvas is an overlay. Picking and drawing use the same projected
// segments, including when a ring is viewed nearly edge on.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class CloudOrbitGuide : MaskableGraphic
{
    enum Grip { None, Sun, GoldRing, MintRing }
    const int Steps=144;
    const float Step=360f/Steps;
    static readonly Color Gold=new(1,.76f,.32f), Mint=new(.25f,1,.85f),
        Outline=new(.025f,.08f,.13f,.66f), Ice=new(.77f,.92f,1,.64f);
    struct Segment
    {
        public Vector3 a,b; // Pixel coordinates, plus camera-space depth.
        public float first,last;
        public bool visible;
    }
    readonly Segment[] horizontal=new Segment[Steps], vertical=new Segment[Steps];
    readonly Vector3[] corners=new Vector3[8];
    Camera eye;
    Vector3 center,forward,nearPoint,goldTangent;
    Vector3 dragSun,dragGold,dragAxis;
    float radius,azimuth,elevation,scale;
    bool rings,farSide;
    Grip grip;
    Vector2 grab;
    float lastAngle;

    public bool Dragging=>grip!=Grip.None;
    public Vector3 LightPosition=>center+radius*DirectionAt(azimuth,elevation);
    // Matches -sun.transform.forward in SunsetSeaLighting.SetSun.
    public static Vector3 DirectionAt(float azimuth,float elevation)
    {
        float a=azimuth*Mathf.Deg2Rad, e=elevation*Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(a)*Mathf.Cos(e),Mathf.Sin(e),Mathf.Cos(a)*Mathf.Cos(e));
    }
    protected override void OnEnable()
    {
        base.OnEnable();
        raycastTarget=false;
        rectTransform.anchorMin=Vector2.zero;
        rectTransform.anchorMax=Vector2.one;
        rectTransform.sizeDelta=rectTransform.anchoredPosition=Vector2.zero;
    }
    protected override void OnDisable(){CancelDrag();base.OnDisable();}
    public void CancelDrag(){grip=Grip.None;}
    public void Show(Camera camera,Vector3 center,Vector3 halfSize,float heading,
                     float radius,float azimuth,float elevation,bool rings)
    {
        eye=camera;
        this.center=center;
        this.radius=radius;
        // A new lighting preset supplies a direction but no roll. Start its
        // gold tangent due east, even at a pole. Keep the transported frame
        // between gestures so neither ring springs back on release.
        if(goldTangent.sqrMagnitude<.5f || this.azimuth!=azimuth || this.elevation!=elevation)
        {
            goldTangent=Vector3.Cross(Vector3.up,DirectionAt(azimuth,0));
            CancelDrag();
        }
        this.azimuth=azimuth;
        this.elevation=elevation;
        this.rings=rings && eye && radius>0;
        if(!this.rings)CancelDrag();
        scale=Mathf.Clamp(Screen.height/900f,.85f,1.8f);
        var rotation=Quaternion.Euler(0,-heading,0);
        for(int i=0;i<8;i++)
        {
            var corner=new Vector3((i&1)==0?-halfSize.x:halfSize.x,
                (i&2)==0?-halfSize.y:halfSize.y,(i&4)==0?-halfSize.z:halfSize.z);
            corners[i]=center+rotation*corner;
        }
        if(eye)
        {
            forward=eye.transform.forward;
            nearPoint=eye.transform.position+forward*eye.nearClipPlane;
            if(this.rings)ProjectRings();
        }
        SetVerticesDirty();
    }

    // Clip before dividing by depth. A wire crossing the near plane must
    // never turn into a full-screen line behind the observer.
    Segment Project(Vector3 a,Vector3 b,float angle=0)
    {
        float da=Vector3.Dot(a-nearPoint,forward), db=Vector3.Dot(b-nearPoint,forward);
        if(da<=0 && db<=0)return default;
        float start=da<0?da/(da-db):0, end=db<0?da/(da-db):1;
        return new Segment {
            visible=true, first=angle+Step*start, last=angle+Step*end,
            a=eye.WorldToScreenPoint(Vector3.Lerp(a,b,start)),
            b=eye.WorldToScreenPoint(Vector3.Lerp(a,b,end))
        };
    }
    void ProjectRings()
    {
        // Each great circle starts at the sun. Their two tangents form
        // an orthonormal basis, so both radii stay constant at all heights.
        Vector3 sun=radius*DirectionAt(azimuth,elevation);
        ProjectRing(horizontal,sun,radius*goldTangent,grip==Grip.GoldRing?lastAngle:0);
        ProjectRing(vertical,sun,Vector3.Cross(sun,goldTangent),grip==Grip.MintRing?lastAngle:0);
    }
    void ProjectRing(Segment[] segments,Vector3 u,Vector3 v,float start)
    {
        Vector3 a=center+u;
        for(int i=0;i<Steps;i++)
        {
            float angle=(i+1)*Step*Mathf.Deg2Rad;
            Vector3 b=center+Mathf.Cos(angle)*u+Mathf.Sin(angle)*v;
            segments[i]=Project(a,b,start+i*Step);
            a=b;
        }
    }
    float Closest(Segment[] ring,Vector2 pixel,float previous,out float angle)
    {
        float best=float.PositiveInfinity, distance=best;
        angle=previous;
        foreach(var s in ring)
        {
            if(!s.visible)continue;
            Vector2 ab=s.b-s.a, ap=pixel-(Vector2)s.a;
            float u=Mathf.Clamp01(Vector2.Dot(ap,ab)/Mathf.Max(.0001f,ab.sqrMagnitude));
            float d=(ap-u*ab).magnitude;
            // Perspective-correct interpolation along the chord.
            if(!eye.orthographic)u=u*s.a.z/Mathf.Lerp(s.b.z,s.a.z,u);
            float a=Mathf.Lerp(s.first,s.last,u);
            // Resolve coincident front/back arcs using the last grabbed angle.
            float score=d+Mathf.Abs(Mathf.DeltaAngle(previous,a))*scale*(Dragging?.02f:.004f);
            if(score>=best)continue;
            best=score;distance=d;angle=a;
        }
        return distance;
    }

    public bool Handle(Vector2 pixel,bool down,bool held,ref float azimuth,ref float elevation)
    {
        if(!rings || !eye || !isActiveAndEnabled){CancelDrag();return false;}
        if(!held && !down){bool was=Dragging;CancelDrag();return was;}
        if(down)
        {
            CancelDrag();
            Vector3 sun=eye.WorldToScreenPoint(LightPosition);
            if(sun.z>=eye.nearClipPlane && Vector2.Distance(pixel,sun)<15*scale)
            {
                grip=Grip.Sun;
                grab=(Vector2)sun-pixel;
                var ray=eye.ScreenPointToRay(sun);
                farSide=Vector3.Dot(ray.direction,LightPosition-center)>0;
                return true;
            }
            float dg=Closest(horizontal,pixel,0,out float g);
            float dm=Closest(vertical,pixel,0,out float m);
            if(Mathf.Min(dg,dm)>10*scale)return false;
            grip=dg<=dm?Grip.GoldRing:Grip.MintRing;
            lastAngle=grip==Grip.GoldRing?g:m;
            dragSun=DirectionAt(azimuth,elevation);
            dragGold=goldTangent;
            dragAxis=grip==Grip.GoldRing?Vector3.Cross(dragSun,dragGold):-dragGold;
        }
        if(!Dragging)return false;
        Vector3 unit;
        if(grip==Grip.Sun)
        {
            var ray=eye.ScreenPointToRay(pixel+grab);
            Vector3 offset=ray.origin-center;
            float t=-Vector3.Dot(offset,ray.direction);
            Vector3 closest=offset+t*ray.direction;
            float h=Mathf.Sqrt(Mathf.Max(0,radius*radius-closest.sqrMagnitude));
            // Keep the same side of the sphere throughout a gesture. Outside
            // its projected disk continue along the tangent silhouette.
            if(h>0)unit=(closest+(farSide || t<h?h:-h)*ray.direction).normalized;
            else if(eye.orthographic)unit=closest.normalized;
            else
            {
                Vector3 view=(eye.transform.position-center).normalized;
                float c=Mathf.Clamp01(radius/Vector3.Distance(center,eye.transform.position));
                unit=c*view+Mathf.Sqrt(1-c*c)*Vector3.ProjectOnPlane(ray.direction,view).normalized;
            }
            goldTangent=Quaternion.FromToRotation(DirectionAt(azimuth,elevation),unit)*goldTangent;
        }
        else
        {
            // Rotate the entire frame about the selected ring's normal.
            // Its arc remains fixed under the mouse, the other ring swivels.
            if(!down)Closest(grip==Grip.GoldRing?horizontal:vertical,pixel,lastAngle,out lastAngle);
            lastAngle=Mathf.DeltaAngle(0,lastAngle);
            var turn=Quaternion.AngleAxis(lastAngle,dragAxis);
            unit=turn*dragSun;
            goldTangent=turn*dragGold;
        }
        float flat=Mathf.Sqrt(unit.x*unit.x+unit.z*unit.z);
        if(flat>1e-6f)azimuth=Mathf.Repeat(Mathf.Atan2(unit.x,unit.z)*Mathf.Rad2Deg,360);
        elevation=Mathf.Clamp(Mathf.Atan2(unit.y,flat)*Mathf.Rad2Deg,-90,90);
        goldTangent=Vector3.ProjectOnPlane(goldTangent,DirectionAt(azimuth,elevation)).normalized;
        this.azimuth=azimuth;
        this.elevation=elevation;
        SetVerticesDirty();
        return true;
    }

    Vector2 Local(Vector2 p)
    {
        Rect r=rectTransform.rect;
        return r.min+new Vector2(p.x*r.width/Screen.width,p.y*r.height/Screen.height);
    }
    static void Line(VertexHelper mesh,Vector2 a,Vector2 b,float width,Color tint)
    {
        Vector2 n=Vector2.Perpendicular(b-a).normalized*(width*.5f);
        int i=mesh.currentVertCount;
        mesh.AddVert(a+n,tint,Vector2.zero);mesh.AddVert(b+n,tint,Vector2.zero);
        mesh.AddVert(b-n,tint,Vector2.zero);mesh.AddVert(a-n,tint,Vector2.zero);
        mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i,i+2,i+3);
    }
    void Wire(VertexHelper mesh,Segment s,float width,Color tint)
    {
        if(!s.visible)return;
        Vector2 a=Local(s.a),b=Local(s.b);
        var shadow=Outline;
        shadow.a*=tint.a;
        Line(mesh,a,b,scale*(width+1.8f),shadow);
        Line(mesh,a,b,scale*width,tint);
    }
    void Ring(VertexHelper mesh,Segment[] segments,Color tint,float depth,bool back,bool active)
    {
        if(back)tint.a=.55f;
        for(int i=0;i<Steps;i++)
        {
            Segment s=segments[i];
            if(!s.visible || ((s.a.z+s.b.z)*.5f>depth)!=back || (back && i%2!=0))continue;
            Wire(mesh,s,active?3.5f:2.3f,tint);
        }
    }
    void Disc(VertexHelper mesh,Vector2 p,float r,Color tint,bool glow=false)
    {
        int root=mesh.currentVertCount;
        mesh.AddVert(p,tint,Vector2.zero);
        if(glow)tint.a=0;
        for(int i=0;i<=32;i++)
        {
            float a=i*(2*Mathf.PI/32);
            Vector2 v=p+r*scale*new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            mesh.AddVert(v,tint,Vector2.zero);
            if(i>0)mesh.AddTriangle(root,root+i+1,root+i);
        }
    }
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if(!eye || Screen.width==0 || Screen.height==0)return;
        float depth=eye.WorldToScreenPoint(center).z;
        for(int i=0;i<8;i++)for(int axis=1;axis<=4;axis*=2)
        {
            if((i&axis)!=0)continue;
            var edge=Project(corners[i],corners[i|axis]);
            var ink=Ice;
            if((edge.a.z+edge.b.z)*.5f>depth)ink.a=.31f;
            Wire(mesh,edge,1,ink);
        }
        if(!rings)return;
        Wire(mesh,Project(center,LightPosition),1,new Color(1,.82f,.46f,.68f));
        for(int i=0;i<2;i++)
        {
            Ring(mesh,horizontal,Gold,depth,i==0,grip==Grip.GoldRing);
            Ring(mesh,vertical,Mint,depth,i==0,grip==Grip.MintRing);
        }
        Vector3 sun=eye.WorldToScreenPoint(LightPosition);
        if(sun.z<eye.nearClipPlane)return;
        Vector2 light=Local(sun);
        Disc(mesh,light,grip==Grip.Sun?41:32,new Color(1,.56f,.06f,.86f),true);
        Disc(mesh,light,17,new Color(.09f,.13f,.16f,.88f));
        for(int i=0;i<8;i++)
        {
            float a=i*Mathf.PI/4;
            Vector2 v=scale*new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            Line(mesh,light+v*11,light+v*15,2.4f*scale,Gold);
        }
        Disc(mesh,light,10,Outline);Disc(mesh,light,8.4f,Gold);
        Disc(mesh,light,6.1f,new Color(1,.98f,.81f));
    }
}
