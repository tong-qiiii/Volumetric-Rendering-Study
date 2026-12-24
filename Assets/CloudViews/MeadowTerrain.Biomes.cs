using UnityEngine;

// CW3 terrain IDs are part of the saved world format.
public sealed partial class MeadowTerrain
{
    const int Desert=5,Plains=6,Ocean=7,Islands=8,Alpine=9,Rainforest=10;

    static Color Seabed(float y)=>Color.Lerp(
        new Color(.012f,.047f,.085f,0),new Color(.53f,.52f,.31f,0),Mathf.InverseLerp(-30,0,y));

    void OceanFloor()
    {
        // No shoreline or vegetation on this grid. Keep the full extent for
        // collision, but spend the fine sampling budget on land and coasts.
        const int cells=72;
        for(int j=0;j<=cells;j++)
        for(int i=0;i<=cells;i++)
        {
            float x=1364f*i/cells-682,z=1364f*j/cells-682;
            float y=world.Height(x,z);
            int k=Point(new Vector3(x,y,z),Seabed(y));
            if(i==0 || j==0)continue;
            Tri(k-cells-2,k-1,k);
            Tri(k-cells-2,k,k-cells-1);
        }
    }

    Color BiomeColor(Vector3 p,float slope,float grain)
    {
        float y=p.y;
        if(world.kind==Desert)
        {
            float sunbleached=.5f*Noise(p.x,p.z,46)+.23f*grain+.27f*Mathf.InverseLerp(6,50,y);
            var sand=Color.Lerp(new Color(.61f,.232f,.052f),new Color(.97f,.72f,.34f),sunbleached);
            float bands=.5f+.5f*Mathf.Sin(.62f*y+3*grain);
            var stone=Color.Lerp(new Color(.31f,.089f,.038f),new Color(.67f,.268f,.09f),bands);
            return Color.Lerp(sand,stone,Mathf.InverseLerp(1.14f,2.4f,slope)*.52f);
        }
        float wood=Forest(p.x,p.z);
        if(world.kind==Plains)
        {
            float dry=.38f*grain+.62f*Noise(p.x,p.z,53);
            var turf=Color.Lerp(new Color(.063f,.188f,.035f),new Color(.44f,.555f,.117f),dry);
            return Color.Lerp(turf,new Color(.045f,.154f,.036f),wood*wood*.65f);
        }
        if(world.kind==Alpine)
        {
            float line=y+20*(grain-.5f);
            var meadow=Color.Lerp(new Color(.17f,.24f,.076f),new Color(.015f,.071f,.053f),wood);
            var granite=Color.Lerp(new Color(.092f,.115f,.146f),new Color(.38f,.38f,.366f),grain);
            float bare=Mathf.Max(Mathf.InverseLerp(82,116,line),Mathf.InverseLerp(.47f,1.27f,slope));
            float snow=Mathf.InverseLerp(133,156,line-Mathf.Min(24,slope*6));
            return Color.Lerp(Color.Lerp(meadow,granite,bare),new Color(.86f,.917f,.99f),snow);
        }

        bool coast=world.kind==Islands;
        var bank=coast?new Color(.91f,.755f,.45f):new Color(.156f,.103f,.049f);
        var wet=coast?new Color(.49f,.383f,.218f):new Color(.062f,.054f,.027f);
        if(y<0)return Color.Lerp(Seabed(y),wet,Mathf.InverseLerp(-3,0,y));
        var shore=Color.Lerp(wet,bank,Mathf.InverseLerp(0,coast?1.4f:.7f,y));
        var turfColor=coast?new Color(.24f,.371f,.06f):new Color(.061f,.19f,.047f);
        var moss=Color.Lerp(turfColor,new Color(.016f,.072f,.036f),wood);
        var hill=Color.Lerp(moss,new Color(.155f,.128f,.095f),Mathf.InverseLerp(.83f,1.58f,slope));
        return Color.Lerp(shore,hill,Mathf.InverseLerp(coast?2.5f:.6f,coast?6:2,y+1.8f*(grain-.5f)));
    }

    // Jittered planting cells avoid regular rows. Increase cell size at the
    // edge to keep the near and middle distance detailed in the aerial view.
    float PlantAxis(int i,int half)
    {
        float t=(i+Range(.06f,.94f))/half;
        return t*(305+165*Mathf.Abs(t));
    }
    void PlantBiome()
    {
        if(world.kind==Ocean)return;
        int half=world.kind switch{Desert=>10,Plains=>23,Alpine=>42,Islands=>46,_=>36};
        for(int j=-half;j<half;j++)
        for(int i=-half;i<half;i++)
        {
            float x=PlantAxis(i,half),z=PlantAxis(j,half);
            float y=Surface(x,z,out float slopeSquared);
            if(y<.55f || slopeSquared>1)continue;
            var p=new Vector3(x,y-.35f,z);
            float cover=Forest(x,z),roll=Range(0,1);
            switch(world.kind)
            {
                case Desert:
                    if(roll<.22f && slopeSquared<.3f)Cactus(p,Range(2.1f,5));
                    else if(roll>.6f)
                    {
                        float r=Range(.7f,3.8f);
                        Mass(p+Vector3.up*.35f*r,r,.72f*r,new Color(.44f,.141f,.053f),6);
                    }
                    break;
                case Plains:
                    if(roll<.45f*cover*cover)Broadleaf(p,Range(5,11),false);
                    break;
                case Islands:
                    if(y<2.7f)break;
                    if(y<9 && roll<.45f)Palm(p,Range(6,13));
                    else if(y>5 && roll<.68f+.32f*cover)Broadleaf(p,Range(4,9)+4*cover,true);
                    break;
                case Alpine:
                    if(y<107 && roll<.28f+.72f*cover)Pine(x,z,Range(5,10)+cover*3);
                    break;
                case Rainforest:
                    float h=Range(9,17)+5*cover+(roll<.09f?8:0);
                    Broadleaf(p,h,true);
                    break;
            }
        }
        if(world.kind==Plains)Grass(4200);
        if(world.kind==Islands)
        {
            // A separate pass keeps the taller palm silhouettes independent
            // of the number of low fan palms along the edge of the beach.
            for(int i=0;i<1800;i++)
            {
                float x=Range(-360,360),z=Range(-285,380);
                float y=Surface(x,z,out float slopeSquared);
                if(y<3.4f || y>12 || slopeSquared>.66f)continue;
                var p=new Vector3(x,y+.39f,z);
                Mass(p,1.15f,.83f,new Color(.045f,.179f,.032f),5);
                Fronds(p+Vector3.up*.33f,Range(3.5f,5.3f));
            }
        }
    }

    static Vector3 Radial(float a)=>new(Mathf.Cos(a),0,Mathf.Sin(a));

    // Two irregular rings, darker at the base and brighter on the upper
    // surface. Used for rounded broadleaf crowns and weathered sandstone.
    void Mass(Vector3 p,float radius,float height,Color tint,int sides)
    {
        int top=Point(p+Vector3.up*height,tint*1.26f);
        int bottom=Point(p-Vector3.up*height,tint*.41f);
        float yaw=Range(0,2*Mathf.PI);
        for(int i=0;i<sides;i++)
        {
            var ray=Radial(yaw+i*(2*Mathf.PI/sides))*radius*Range(.8f,1.14f);
            Point(p+ray-Vector3.up*(height*Range(.15f,.46f)),tint*Range(.49f,.74f));
            Point(p+ray*.84f+Vector3.up*(height*Range(.42f,.76f)),tint*Range(.84f,1.13f));
        }
        for(int i=0;i<sides;i++)
        {
            int a=bottom+1+i*2,b=bottom+1+(i+1)%sides*2;
            Tri(top,b+1,a+1);Tri(a,a+1,b);Tri(b,a+1,b+1);Tri(bottom,a,b);
        }
    }

    // A short tapered section. End caps are only needed on exposed tips.
    void Stem(Vector3 p,Vector3 end,float r,float tip,Color tint,int sides,bool cap=false)
    {
        var up=(end-p).normalized;
        var right=Vector3.Cross(up,Mathf.Abs(up.y)>.9f?Vector3.forward:Vector3.up).normalized;
        var forward=Vector3.Cross(up,right);
        int start=vertices.Count;
        for(int i=0;i<sides;i++)
        {
            float a=i*2*Mathf.PI/sides;
            var dir=right*Mathf.Cos(a)+forward*Mathf.Sin(a);
            Point(p+dir*r,tint*.66f);
            Point(end+dir*tip,tint);
        }
        int center=cap?Point(end+up*tip,tint*1.1f):-1;
        for(int i=0;i<sides;i++)
        {
            int a=start+i*2,b=start+(i+1)%sides*2;
            Tri(a,b,a+1);Tri(a+1,b,b+1);
            if(cap)Tri(center,a+1,b+1);
        }
    }

    void Broadleaf(Vector3 p,float height,bool tropical)
    {
        bool close=p.x*p.x+p.z*p.z<145*145;
        float r=height*Range(.36f,.48f)+(tropical?1f:0);
        var center=p+Vector3.up*(height-r*.7f);
        var leaf=tropical
            ?Color.Lerp(new Color(.009f,.089f,.047f),new Color(.135f,.343f,.054f),Range(0,1))
            :Color.Lerp(new Color(.045f,.182f,.029f),new Color(.349f,.465f,.05f),Range(0,1));
        var bark=new Color(.124f,.063f,.026f);
        Stem(p,center,height*.042f,height*.019f,bark,close?6:3);
        Mass(center,r,.72f*r,leaf,close?7:5);
        if(!close && height<22)return;
        float yaw=Range(0,2*Mathf.PI);
        for(int i=0;i<2;i++)
        {
            var lobe=center+Radial(yaw+2.6f*i)*(.72f*r)-Vector3.up*(r*Range(.12f,.49f));
            Stem(Vector3.Lerp(p,center,.48f),lobe,.041f*r,.02f*r,bark,3);
            Mass(lobe,r*.63f,r*.49f,leaf*Range(.65f,1.08f),5);
        }
    }

    void Cactus(Vector3 p,float h)
    {
        var green=Color.Lerp(new Color(.059f,.163f,.092f),new Color(.166f,.278f,.084f),Range(0,1));
        Stem(p,p+Vector3.up*h,.068f*h,.05f*h,green,6,true);
        var side=Radial(Range(0,2*Mathf.PI))*h;
        for(int i=0;i<2;i++)
        {
            var joint=p+Vector3.up*(h*Range(.31f,.53f));
            var elbow=joint+side*Range(.16f,.28f)+Vector3.up*(.07f*h);
            Stem(joint,elbow,.047f*h,.037f*h,green,5);
            Stem(elbow-Vector3.up*(.032f*h),elbow+Vector3.up*(h*Range(.15f,.35f)),.041f*h,.033f*h,green,5,true);
            side=-side;
        }
    }

    void Palm(Vector3 p,float h)
    {
        var bark=new Color(.295f,.164f,.074f);
        var lean=Radial(Range(0,2*Mathf.PI))*h*Range(.12f,.33f);
        var bend=p+Vector3.up*(h*.49f)+lean*.69f;
        var top=p+Vector3.up*h+lean;
        Stem(p,bend,.035f*h,.023f*h,bark,5);
        Stem(bend,top,.023f*h,.017f*h,bark*1.2f,5);
        Fronds(top,h);
    }

    void Fronds(Vector3 top,float h)
    {
        for(int i=0;i<10;i++)
        {
            var dir=Radial(2.4f*i+Range(-.14f,.14f));
            float size=h*Range(.34f,.54f);
            var side=Vector3.Cross(Vector3.up,dir)*(.106f*size);
            var leaf=Color.Lerp(new Color(.018f,.128f,.044f),new Color(.227f,.436f,.061f),i/9f);
            var rise=Vector3.up*(.19f+i*.04f);
            var inner=top+size*(dir*.32f+rise*.76f);
            var outer=top+size*(dir*.72f+rise-Vector3.up*.14f);
            var end=top+size*(dir+rise-Vector3.up*.58f);
            int a=Point(top,leaf*.51f);
            Point(inner-side,leaf);Point(inner+side,leaf);
            Point(outer-side*.66f,leaf*1.17f);Point(outer+side*.66f,leaf*1.17f);
            Point(end,leaf*.72f);
            Tri(a,a+1,a+2);Tri(a+2,a+1,a+3);Tri(a+2,a+3,a+4);Tri(a+4,a+3,a+5);
        }
    }
}
