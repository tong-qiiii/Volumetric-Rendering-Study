using System.Collections.Generic;
using UnityEngine;
using Stroke=CloudSculpture.Stroke;

// CW3 combines a regional weather rule with local terrain measurements.
// A patch keeps its random channels when a different weather type is chosen.
public sealed partial class CloudGenerator
{
    void PopulateBiome()
    {
        var forecast=CloudClimate.Resolve(settings);
        var sites=new List<Site>();
        for(int i=0;i<224;i++)
        {
            float x=-336+(i%16+.12f+.76f*Sample(i,71))*42;
            float z=-286+(i/16+.12f+.76f*Sample(i,72))*44;
            if(z < -110 && Mathf.Abs(x)<161)continue;
            float u=Sample(0,40)*72+x/163,v=Sample(0,41)*72+z/163;
            float climate=land.kind switch{5=>-.24f,6=>0,7=>.18f,8=>.14f,9=>.03f,_=>.26f};
            float humidity=settings.weather switch{1=>-.19f,2=>.22f,4=>.17f,_=>0};
            float wet=.71f*Mathf.PerlinNoise(u,v)+.29f*Mathf.PerlinNoise(u*2.4f,v*2.4f);
            sites.Add(EvaluateRelief(300+i,new Vector2(x,z),wet+climate+humidity));
        }
        var used=new List<Site>();
        void Spawn(int shape,int normalCount)
        {
            if(normalCount==0)return;
            int wanted=Mathf.Max(1,Mathf.RoundToInt(normalCount*(.28f+1.24f*cover)));
            float separation=shape switch{1 or 8 or 3=>167,4=>214,6 or 9 or 13=>137,12=>76,_=>109};
            // A humid site near the middle of the plain gives a foreground
            // cell from ground level. Leave the distant sites to the weather.
            bool meadow=settings.version>=5 && shape==7 && land.kind==6;
            var focal=meadow?new Vector2(27,12):new Vector2(66,121);
            if(settings.version>=5 && shape==7)separation=125;
            for(int i=0;i<wanted;i++)
            {
                int best=-1;
                float high=float.NegativeInfinity;
                for(int k=0;k<sites.Count;k++)
                {
                    var site=sites[k];
                    var p=site.point;
                    bool visible=meadow ? (p-focal).sqrMagnitude<80*80 :
                        p.y>24 && p.y<254 && p.x>-112 && p.x<193;
                    float score=Suitability(site,shape,land.kind)+Sample(site.id,shape+90)*.25f;
                    if(i==0 && used.Count==0)
                    {
                        score+=(visible?2.6f:0)-(meadow?.006f:.0025f)*Vector2.Distance(p,focal);
                        // Prefer the face seen from the valley. The far slope
                        // of a tall ridge can hide an entire level cloud bank.
                        if(settings.version>=6 && land.kind==9)
                        {
                            var approach=new Vector2(0,-304);
                            for(int n=1;n<=4;n++)
                            {
                                var q=Vector2.Lerp(p,approach,.12f*n);
                                score-=.034f*Mathf.Max(0,Ground(q)-CloudSeed.DefaultCloudBase+14);
                            }
                        }
                    }
                    else if(p.y<0)score-=p.y<-167?.37f:.12f;
                    float nearest=float.MaxValue;
                    foreach(var prior in used)
                        nearest=Mathf.Min(nearest,(prior.point-p).sqrMagnitude);
                    float gap=separation;
                    if(settings.version>=4 && (shape==7 || shape==8))
                        gap*=.77f+.44f*Sample(site.id,198);
                    float f=Mathf.Clamp01(Mathf.Sqrt(nearest)/gap);
                    score-=2.65f*(1-f)*(1-f);
                    if(settings.version>=5 && shape==8 && used.Count>0)
                        score-=CellCrowding(site,shape,1);
                    if(score>high){best=k;high=score;}
                }
                var picked=sites[best];
                sites.RemoveAt(best);
                BiomeGroup(picked,shape,used.Count==0,land.kind);
                used.Add(picked);
            }
        }
        Spawn(forecast.main,forecast.count);
        Spawn(forecast.secondary,forecast.extras);
    }

    float Suitability(Site s,int shape,int kind)
    {
        float score=ClimateScore(s,shape,kind);
        if(settings.version<6)return score;
        // Keep footprints fixed when the altitude slider moves. Place mountain
        // clouds on the shoulder, leaving the peaks to rise through the layer.
        float y=s.relief.ground;
        if(shape==9 || shape==10)
            score-=.018f*Mathf.Abs(y-(CloudSeed.DefaultCloudBase-26));
        return score-.09f*Mathf.Max(0,y-(CloudSeed.DefaultCloudBase-12));
    }
    float ClimateScore(Site s,int shape,int kind)
    {
        var r=s.relief;
        float y=Mathf.Max(0,r.ground);
        float rising=s.lift-.65f*r.shelter;
        float wet=.62f*s.moisture;
        if(shape==6)return .4f*s.moisture+Sample(s.id,118)*.34f;
        if(shape==12 || shape==1)
            return wet+.89f*r.pool-.006f*y+(kind==10 && r.ground<1?.42f:0);
        if(shape==9)return .009f*y+.34f*r.roughness+.18f*r.shelter;
        if(shape==10)return .42f*r.roughness+.52f*r.shelter+.005f*y;
        if(shape==3)return wet-.27f*r.roughness+.13f*rising;
        if(kind==8)
        {
            // Prefer sun-warmed island interiors and their windward sides
            // over the surrounding sea, particularly for convective towers.
            float island=Mathf.Clamp01((r.ground+1)/16);
            return wet+.26f*rising+island*(shape==11 || shape==4?1.65f:.76f);
        }
        if(shape==8)return wet-.28f*r.roughness;
        if(kind==10)return wet+.34f*rising+.32f*r.pool;
        return wet+.56f*rising-.002f*y;
    }

    float GroupScale(int id,bool primary,float regionalScale)=>
        (.79f+.31f*cover)*(.86f+.22f*Sample(id,49))*(primary?1.13f:1)*regionalScale;

    // Along and across the wind. Marine cells use local Z as the long axis.
    Vector2 CellSpan(int id,int shape,bool primary,float scale)
    {
        if(shape==8)return new Vector2(142+21*Signed(id,95),99+14*Signed(id,21))*scale;
        float width=(primary?77:42+26*Sample(id,59))*scale;
        return new Vector2(width,width*(.78f+.08f*Signed(id,182)));
    }

    // The mask stores one owner per voxel. Discourage intersections of broad
    // cloud interiors before stamping them. A soft cost still permits thin
    // fringes to meet when coverage is high or the coastline is narrow.
    float CellCrowding(Site site,int shape,float regionalScale)
    {
        var span=CellSpan(site.id,shape,false,GroupScale(site.id,false,regionalScale));
        float cx=Mathf.Abs(wind.x),cz=Mathf.Abs(wind.y);
        // Account for the box moving inwards at the volume boundary in Place.
        float rx=Mathf.Max(0,bounds.extents.x-2-cx*span.x-cz*span.y);
        float rz=Mathf.Max(0,bounds.extents.z-2-cz*span.x-cx*span.y);
        float x=Mathf.Clamp(site.point.x,bounds.center.x-rx,bounds.center.x+rx);
        float z=Mathf.Clamp(site.point.y,bounds.center.z-rz,bounds.center.z+rz);
        float cost=0;
        foreach(var other in clouds)
        {
            int form=other.shapePreset;
            if(form!=7 && form!=8 && form!=11)continue;
            var h=other.halfSize;
            float dx=x-other.center.x,dz=z-other.center.z;
            float u=(dx*wind.x+dz*wind.y)/(span.x+(form==8?h.z:h.x));
            float v=(dz*wind.x-dx*wind.y)/(span.y+(form==8?h.x:h.z));
            float overlap=Mathf.Max(0,1-u*u-v*v);
            cost+=overlap*overlap;
        }
        return 3.5f*cost;
    }

    void BiomeGroup(Site site,int shape,bool primary,int kind,float regionalScale=1)
    {
        int id=site.id;
        var r=site.relief;
        float ground=Mathf.Max(0,r.ground);
        float rain=site.moisture;
        float across=settings.wind+Signed(id,48)*(settings.weather==3?3:12);
        float size=GroupScale(id,primary,regionalScale);
        float up=thermal*(.64f+.48f*rain+.31f*site.lift-.16f*r.shelter);
        float jitter=Signed(id,51);
        float baseY=ground+81+24*jitter;
        bool scenic=settings.version>=5;
        int before=clouds.Count;
        void Volume(float y,float x,float h,float z,float angle)=>
            Add(site,shape,y,new Vector3(x,h,z)*size,angle);
        switch(shape)
        {
            case 1:
                Volume(ground+47+9*jitter,162,26+18*up,105-49*r.roughness,AlongContour(across,r));
                break;
            case 2:
                Volume(94+18*jitter,124,41+19*up,77,across);
                break;
            case 3:
                Volume(ground+87+14*jitter,134,30+21*up,168,settings.wind-90+jitter*2);
                break;
            case 4:
                float stormY=kind switch{5=>156,9=>ground+84,10=>128,_=>112};
                if(land.kind==CloudTerrain.Mixed)stormY=ground+(kind==5?108:77);
                float extent=primary?222:160;
                if(settings.version>=4)Volume(stormY+9*jitter,extent,85+32*up,129,across);
                else Volume(stormY+9*jitter,extent,97+41*up,101,across);
                break;
            case 6:
                float high=kind==9?244:land.kind==CloudTerrain.Mixed?150:168;
                if(scenic)
                    Volume(high+17+24*jitter,(settings.weather==3?217:165)+23*Signed(id,201),
                        19+7*up,51+11*Signed(id,202),across);
                else Volume(high+30*jitter,settings.weather==3?202:150,22+7*up,67+14*jitter,across);
                break;
            case 7:
                if(scenic)
                    FairCell(site,CellSpan(id,shape,primary,size),across,up,kind==8);
                else FlatCumulus(site,(primary?75:33+26*Sample(id,59))*size,
                    kind==8?84+ground*.7f+jitter*21:baseY+8,across,up);
                break;
            case 8:
                // MarineShape's long axis is local Z, like the wind streets.
                if(scenic)
                {
                    var span=CellSpan(id,shape,primary,size);
                    Add(site,shape,ground+83+8*jitter,new Vector3(span.y,(31+19*up)*size,span.x),
                        settings.wind-90+6*jitter);
                }
                else if(land.kind==CloudTerrain.Mixed)
                    Volume(ground+79+16*jitter,124+19*jitter,32+23*up,
                        94+17*Signed(id,21),across+Signed(id,95)*32);
                else Volume(ground+84+11*jitter,131,28+21*up,105,across);
                break;
            case 9:
                if(scenic)
                    Volume(ground+34+18*site.lift+11*up,103+23*jitter,26+14*up+6*jitter,
                        58-17*r.roughness,AlongContour(across,r));
                else Volume(ground+47+13*up,99+23*jitter,31+13*up+9*jitter,56,across);
                break;
            case 10:
                float length=settings.weather==3?145:105;
                if(scenic)
                {
                    // Anchor the head on the ridge and trail the rest leeward.
                    var anchor=site.point+Direction(across)*(length*size*.54f);
                    Place(Group(shape,new Vector3(length,23+15*up,31+11*rain)*size,across),
                        anchor,ground+22+10*up);
                }
                else
                {
                    var downwind=site.point+Direction(across)*(length*.39f*regionalScale);
                    Place(Group(shape,new Vector3(length,25+19*up,39)*size,across),
                        downwind,ground+39+10*up);
                }
                break;
            case 11:
                if(settings.version>=4)
                    Billows(site,(primary?82:51+26*Sample(id,59))*size,
                        ground+(kind==10?61:49)+jitter*9,across,up,kind==10);
                else TropicalTower(site,(primary?84:49+25*Sample(id,59))*size,
                    ground+(kind==10?76:57),across,up);
                break;
            case 12:
                float clearance=kind==10?24:13;
                Volume(ground+clearance+4*jitter,114,16+13*rain,
                    69-32*r.roughness,AlongContour(across,r));
                break;
            case 13:
                Volume(ground+62+7*jitter,83,46+24*up,232,across);
                break;
        }
        var s=clouds[before];
        if(settings.version>=4)
        {
            // Smaller volumes have a shorter optical path. Compensate in
            // extinction without turning fog and cirrus into solid objects.
            float optical=shape switch{
                6=>.97f,12=>.68f,9=>1.24f,4=>2.23f,13=>1.95f,11=>1.94f,
                10=>1.41f,_=>1.26f+.39f*rain};
            if(scenic)optical=shape switch{
                6=>.76f,7=>1.08f+.25f*rain,8=>1.22f+.23f*rain,_=>optical};
            s.density=Mathf.Min(2.85f,optical*Mathf.Lerp(1.35f,1,regionalScale));
            return;
        }
        s.density=shape switch{
            6=>.49f,12=>.42f,9=>.82f,4 or 13=>1.7f,
            11=>1.25f,_=>.82f+.32f*rain};
    }

    static void AddLobe(Stroke body,Vector3 offset,Vector3 radii)
    {
        body.lobes.Add(new CloudSculpture.Stamp{strength=1,heading=body.heading,radii=radii,
            points={Quaternion.Euler(0,-body.heading,0)*offset}});
    }
    // One local cell per editable cloud. Leave space for irregular relief
    // around the two shoulders and crown without shifting the cell centre.
    void FairCell(Site site,Vector2 span,float turn,float up,bool island)
    {
        int id=site.id;
        float h=span.x*(.46f+.22f*Mathf.Clamp01(up)+.065f*Signed(id,181));
        var radii=new Vector3(span.x,h,span.y);
        var body=Group(7,radii,turn);
        void Pad(Vector3 offset,Vector3 extent)=>
            AddLobe(body,Vector3.Scale(offset,radii),Vector3.Scale(extent,radii));
        float crest=.24f*Signed(id,183);
        Pad(new Vector3(crest,.36f,.12f*Signed(id,184)),new Vector3(.67f,.64f,.70f));
        for(int side=-1;side<=1;side+=2)
        {
            float x=.52f+.06f*Signed(id,186+side);
            float z=.17f*Signed(id,189+side);
            Pad(new Vector3(side*x,-.16f,z),new Vector3(1-x,.71f+side*crest*.4f,.74f));
        }
        // A shared condensation level varies less than the tops do. Windward
        // islands lift moist air but retain a lower base above the coast.
        float ground=Mathf.Max(0,site.relief.ground);
        float level=(island?59+.44f*ground:71+.33f*ground)+8*Signed(id,51)
            +11*site.lift-8*(site.moisture-.5f);
        Place(body,site.point,level+.52f*h);
    }
    void FlatCumulus(Site site,float width,float y,float turn,float up)
    {
        float h=width*(.32f+.22f*up);
        var s=Group(7,new Vector3(width,h,.77f*width),turn);
        if(settings.version>=4)
        {
            int id=site.id;
            float crest=.43f*Signed(id,181);
            float rise=.65f+.47f*Sample(id,182);
            AddLobe(s,new Vector3(crest*width,rise*.61f*h,0),
                new Vector3(.50f*width,(.58f+.24f*rise)*h,.54f*width));
            for(int j=0;j<4;j++)
            {
                float x=-.64f+.42f*j+.12f*Signed(id,183+j);
                float side=j%2==0?1:-1;
                float r=.26f+.19f*Sample(id,187+j);
                float peak=h*(.14f+.43f*Sample(id,191+j));
                AddLobe(s,new Vector3(x*width,peak,side*width*.23f),
                    new Vector3(r*width,.52f*h+.43f*peak,r*width));
            }
            Place(s,site.point,y);
            return;
        }
        for(int i=-1;i<=1;i++)
        {
            float r=width*(.38f+.16f*Sample(site.id,i+62));
            float peak=h*(i==0?.58f+.15f*Signed(site.id,19):.29f+.22f*Sample(site.id,41+i));
            float x=i*.46f+(i==0?.29f:.08f)*Signed(site.id,34+i);
            AddLobe(s,new Vector3(x*width,peak,.12f*width*Signed(site.id,88+i)),
                new Vector3(r,peak*1.1f+.14f*width,r));
        }
        Place(s,site.point,y);
    }
    // Build an offset updraft and connected shoulders growing out of a
    // shared base. All distances are fractions of the half-width. Even at
    // maximum convection the crown stays within one base diameter in height.
    void Billows(Site site,float width,float y,float turn,float up,bool forest)
    {
        int id=site.id;
        float vigour=Mathf.Clamp01(up);
        float growth=(forest?.52f:.42f)*vigour;
        float depth=.78f+.15f*Sample(id,115);
        // In humid air a second, younger updraft spreads out below the
        // crown. Use the same lobe count in the coarse mask as CW4.
        float spread=settings.version>=5 && forest ? site.moisture*(.55f+.45f*vigour) : 0;
        depth+=.09f*spread;
        var body=Group(11,width*new Vector3(1,.38f,depth),turn);
        float side=Sample(id,116)<.5f?-1:1;
        float root=side*(.10f+.20f*Sample(id,117));
        float lean=settings.weather==3?.42f:.09f+.11f*vigour;
        float tip=.73f+growth+.30f*Sample(id,118);
        // Match different scales at their bases so the underside stays
        // nearly level. The upper shell responds to convection and shear.
        void Grow(float x,float baseY,float z,float rx,float ry,float rz)
        {
            float h=baseY+ry;
            AddLobe(body,width*new Vector3(x+lean*h,h,z),width*new Vector3(rx,ry,rz));
        }
        float core=.56f+.11f*Sample(id,119);
        float front=.14f*Signed(id,120);
        Grow(root,-.24f,front,core,.45f*tip+.12f,.97f*core);
        float cap=.37f+.13f*Sample(id,121);
        Grow(root+.14f*Signed(id,122),tip-2*cap,front*.65f,
            1.12f*cap,cap,cap);
        // A lower, broader second updraft. Its position, not the rotation
        // of a regular set of lobes, controls the asymmetry of the mass.
        float shoulder=-side*(.28f+.16f*Sample(id,123)+.11f*spread);
        float shoulderH=tip*(.45f+.28f*Sample(id,124)+.11f*spread);
        Grow(shoulder,-.22f,-front-.14f*spread,.55f+.08f*spread,
            .5f*(shoulderH+.22f),.51f+.10f*spread);
        Grow(.64f*root+.36f*shoulder,-.2f,.08f,.47f,.29f+.21f*tip,.48f);
        for(int i=0;i<2;i++)
        {
            float sign=i==0?side:-side;
            float r=.29f+.12f*Sample(id,126+i);
            Grow(sign*(.61f+.13f*Sample(id,128+i)),-.22f,
                .19f*Signed(id,130+i),1.24f*r,r*(.83f+.26f*Sample(id,132+i)),1.14f*r);
        }
        // Offset secondary bulges along each parent. Never spawn free
        // floating satellites. Bias the smaller ones toward the cloud top.
        int count=3+(int)(4*Sample(id,134));
        for(int i=0;i<count;i++)
        {
            bool main=spread>.35f ? i%2==0 : i%3!=2;
            float azimuth=6.283185f*Sample(id,135+i);
            float r=.195f+.135f*Sample(id,143+i);
            float level=(main?tip:shoulderH)*(.36f+.35f*Sample(id,152+i));
            float offset=(main?core:.50f+.08f*spread)*(.63f+.15f*Sample(id,159+i));
            float x=(main?root:shoulder)+Mathf.Cos(azimuth)*offset;
            float z=(main?front:-front-.14f*spread)+Mathf.Sin(azimuth)*offset*.85f;
            Grow(x,level-r,z,r,r*1.07f,r*.93f);
        }
        Place(body,site.point,y);
    }
    // Keep the original geometry when replaying CW3 codes.
    void TropicalTower(Site site,float width,float y,float turn,float up)
    {
        var s=Group(11,new Vector3(width,.45f*width,.81f*width),turn);
        float tower=width*(land.kind==8?.38f+.70f*up:.63f+1.05f*up);
        for(int i=0;i<7;i++)
        {
            float f=i/6f;
            float r=width*(.69f-.25f*f+.11f*Signed(site.id,23+i));
            float x=.58f*(1-f)*Mathf.Sin(i*2.7f)+f*(settings.weather==3?.73f:.30f);
            AddLobe(s,new Vector3(width*x,f*tower,width*.24f*Signed(site.id,32+i)),new Vector3(r,r*1.21f,r));
        }
        for(int side=-1;side<=1;side+=2)
        {
            float crown=width*(.39f+.17f*Sample(site.id,72+side));
            AddLobe(s,new Vector3(side*width*.58f,crown*.63f,0),new Vector3(crown,crown*1.12f,crown));
        }
        Place(s,site.point,y);
    }
}
