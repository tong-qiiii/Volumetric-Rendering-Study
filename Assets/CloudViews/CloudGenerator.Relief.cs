using UnityEngine;

// CW2 terrain response. Class labels select the height function only.
// Placement and growth use measurements of the local surface, even when
// several different landforms occur within a single seeded world.
public sealed partial class CloudGenerator
{
    readonly struct Relief
    {
        public readonly float ground,shelter,pool,roughness,axis;
        public Relief(float ground,float shelter,float pool,float roughness,float axis)
        {
            this.ground=ground;this.shelter=shelter;this.pool=pool;
            this.roughness=roughness;this.axis=axis;
        }
    }
    float Ground(Vector2 p)
    {
        float h=land.Height(p.x,p.y);
        return land.kind==CloudTerrain.Mixed?Mathf.Max(0,h):h;
    }
    Site EvaluateRelief(int id,Vector2 p,float wet)
    {
        float ground=Ground(p);
        float upstream=Ground(p-wind*48);
        float barrier=Mathf.Max(upstream,Ground(p-wind*105));
        float lift=Mathf.Clamp01((ground-upstream)/38);
        float lee=Mathf.Clamp01((barrier-ground-7)/64);

        // Two-sided profiles separate a valley floor from a flat plateau.
        // The line with least variation gives a local axis for low banks.
        float low=float.MaxValue,high=0,axis=settings.wind,basin=0;
        for(int i=0;i<4;i++)
        {
            float angle=45*i;
            var d=Direction(angle)*70;
            float a=Ground(p+d)-ground,b=Ground(p-d)-ground;
            float relief=Mathf.Abs(a)+Mathf.Abs(b);
            if(relief<low){low=relief;axis=angle;}
            high=Mathf.Max(high,relief);
            basin=Mathf.Max(basin,Mathf.Min(a,b));
        }
        float rough=Mathf.Clamp01(high/93);
        float pool=Mathf.Clamp01(1-ground/58)*(.46f+.54f*Mathf.Clamp01(basin/33));
        float moisture=Mathf.Clamp01(wet+.23f*lift-.25f*lee+.13f*pool);
        float score=settings.weather switch{
            2=>.49f*wet+.92f*pool-.005f*ground,
            3=>.64f*wet+.32f*lift-.35f*lee-.002f*ground,
            4=>.54f*moisture+.73f*lift-.29f*lee-.001f*ground,
            1=>.73f*moisture+.24f*lift-.28f*lee-.0015f*ground,
            _=>.64f*moisture+.40f*lift+.45f*pool-.18f*lee};
        score+=Sample(id,4)*.15f;
        return new Site(id,p,moisture,lift,score,new Relief(ground,lee,pool,rough,axis));
    }
    Site MainSite(Vector2 focal)
    {
        var best=Evaluate(0,focal);
        float top=best.score;
        for(int i=0;i<24;i++)
        {
            var p=new Vector2(48+113*Signed(i,82),91+86*Signed(i,83));
            var candidate=Evaluate(0,p);
            float score=candidate.score-.0012f*Vector2.Distance(focal,p);
            if(score>top){best=candidate;top=score;}
        }
        return best;
    }
    static float AlongContour(float heading,Relief r)
    {
        float turn=Mathf.Repeat(r.axis-heading+90,180)-90;
        return heading+turn*Mathf.Clamp01(1.6f*r.roughness);
    }
    void BuildOverTerrain(Site site)
    {
        int id=site.id;
        var r=site.relief;
        bool main=id==0,near=site.point.y<0;
        float scale=(.73f+.38f*cover)*(.74f+.40f*site.moisture);
        if(site.point.y < -150)scale*=.64f;
        float growth=thermal*(.56f+.44f*site.moisture+.62f*site.lift-.24f*r.shelter);
        float turn=settings.wind+Signed(id,5)*15;
        float level=r.ground+57+Signed(id,6)*14+21*site.moisture;
        float width=(main?105+Signed(id,7)*12:38+47*Sample(id,7))*scale;
        switch(settings.weather)
        {
            case 2:
                LowBank(site,scale,128+Signed(id,8)*28,growth);
                break;
            case 4:
                if(main || (site.lift>.58f && site.point.y>155 && site.moisture>.5f))
                {
                    float height=88+57*growth;
                    float baseY=r.ground+27;
                    float mass=scale*(main?1:.57f);
                    Add(site,4,baseY+.74f*height*mass,
                        new Vector3(201+32*site.lift,height,122-25*r.roughness)*mass,settings.wind);
                }
                else if(!near && site.lift>.38f)
                    Puff(site,width,level-14,turn,growth*.78f);
                else LowBank(site,scale,90+25*site.moisture,growth);
                break;
            case 1:
                if(!main && r.roughness<.53f && Sample(id,8)<.33f)
                    Add(site,2,level+48,new Vector3(130,31+30*growth,87)*scale,turn);
                else Puff(site,width*.69f,level+40,turn,growth*.72f);
                break;
            default:
                if(!main && (near || r.pool>.36f || (site.lift<.23f && Sample(id,8)<.38f)))
                    LowBank(site,scale,79+45*r.pool,growth);
                else
                {
                    float up=main?.29f+growth*.87f:Mathf.Min(.88f,growth+.08f*site.lift);
                    Puff(site,width,level+(main?12:0),turn,up);
                }
                break;
        }
    }
    void LowBank(Site site,float scale,float span,float growth)
    {
        var r=site.relief;
        float level=r.ground+24+15*r.pool+8*Signed(site.id,9);
        float depth=span*(.73f-.42f*r.roughness);
        float thickness=20+16*r.pool+13*growth;
        float angle=AlongContour(settings.wind+Signed(site.id,5)*9,r);
        Add(site,1,level,new Vector3(span,thickness,depth)*scale,angle);
    }
    void TerrainStreet(int id,Vector2 origin,Vector2 across)
    {
        var site=Evaluate(id,origin);
        // Move a band towards rising air without breaking its lane.
        for(int i=-2;i<=2;i++)
        {
            if(i==0)continue;
            var next=Evaluate(id,origin+across*(18*i));
            if(next.score>site.score)site=next;
        }
        var r=site.relief;
        float scale=.66f+.30f*cover+.2f*site.moisture;
        float height=23+32*thermal+16*site.lift;
        float length=(145+Signed(id,7)*24)*(1-.21f*r.shelter);
        float yaw=Mathf.Lerp(settings.wind,AlongContour(settings.wind,r),.18f);
        Add(site,3,r.ground+68+thermal*13+Signed(id,6)*9,
            new Vector3(133-28*r.roughness,height,length)*scale,yaw-90+Signed(id,5)*2);
    }
    float GroundUnderCore(Vector3 center,Vector2 dir,Vector3 half)
    {
        var p=new Vector2(center.x,center.z);
        var x=dir*(half.x*.35f);
        var z=new Vector2(-dir.y,dir.x)*(half.z*.35f);
        return Mathf.Max(Mathf.Max(Ground(p+x),Ground(p-x)),Mathf.Max(Ground(p+z),Ground(p-z)));
    }
}
