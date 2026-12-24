using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Stroke=CloudSculpture.Stroke;

[Serializable]
public struct CloudSeed
{
    public const int CurrentVersion=7;
    public const int MixedCoverage=82, StudyCoverage=58;
    // The archipelago and mainland expand horizontally. Single-biome
    // studies and existing saved maps retain their original metre scale.
    public float MapScale=>version>=7 && terrain==0?5f:1f;
    public const int DefaultCloudBase=160;
    public int CloudBase=>DefaultCloudBase+altitude;
    public int version,seed,weather,coverage,convection,wind,altitude,mode,terrain;
    public int densityOffset;
    public int DensityPercent=>100+densityOffset;
    public bool IsGenerated=>version!=0;
    public bool Valid=>terrain>=0 && ((version==1 && terrain==0) || (version==2 && terrain<=4) ||
        (version>=3 && version<=CurrentVersion && terrain<=6)) &&
        weather>=0 && weather<=4 && (version>=4?DensityPercent>=40 && DensityPercent<=180:densityOffset==0) &&
        coverage>=10 && coverage<=100 && convection>=0 && convection<=100 &&
        wind>=-180 && wind<=180 && altitude>=-30 && altitude<=55 && CloudMethods.Index(mode)>=0;

    public static CloudSeed Default(int mode)=>new(){
        version=CurrentVersion,seed=2026,coverage=MixedCoverage,convection=55,wind=15,mode=mode
    };

    // This compact code describes only the generator. Edited strokes belong in the save file.
    public string Code=>FormattableString.Invariant($"CW{version}/{seed}/{weather}/{coverage}/{convection}/{wind}/{altitude}/{mode}")+
        (version>=2?"/"+terrain.ToString(CultureInfo.InvariantCulture):"")+
        (version>=4 && densityOffset!=0?"/"+DensityPercent.ToString(CultureInfo.InvariantCulture):"");
    public static bool TryParse(string code,out CloudSeed result)
    {
        result=default;
        if(string.IsNullOrWhiteSpace(code) || code.Length>96)return false;
        var p=code.Trim().Split('/');
        int version=p[0] switch{"CW1"=>1,"CW2"=>2,"CW3"=>3,"CW4"=>4,"CW5"=>5,"CW6"=>6,"CW7"=>7,_=>0};
        if(version==0 || p.Length!=(version==1?8:9) && !(version>=4 && p.Length==10))return false;
        var v=new int[9];
        for(int i=0;i<p.Length-1;i++)
            if(!int.TryParse(p[i+1],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out v[i]))return false;
        var r=new CloudSeed{version=version,seed=v[0],weather=v[1],coverage=v[2],convection=v[3],
            wind=v[4],altitude=v[5],mode=v[6],terrain=v[7],densityOffset=p.Length==10?v[8]-100:0};
        if(!r.Valid)return false;
        result=r;
        return true;
    }
}

// A generation pass creates ordinary, fully editable world-space brush groups.
// Random channels are keyed by site, not by iteration order or Unity's global RNG.
public sealed partial class CloudGenerator
{
    readonly CloudSeed settings;
    readonly Bounds bounds;
    readonly float cover,thermal;
    readonly Vector2 wind;
    readonly CloudTerrain land;
    readonly List<Stroke> clouds=new();
    readonly struct Site
    {
        public readonly int id;
        public readonly Vector2 point;
        public readonly float moisture,lift,score;
        public readonly Relief relief;
        public Site(int id,Vector2 point,float moisture,float lift,float score,Relief relief=default)
        {
            this.id=id;this.point=point;this.moisture=moisture;this.lift=lift;this.score=score;
            this.relief=relief;
        }
    }

    CloudGenerator(CloudSeed recipe,Bounds volume)
    {
        settings=recipe;
        land=new CloudTerrain(recipe);
        bounds=volume;
        cover=recipe.coverage*.01f;
        thermal=recipe.convection*.01f;
        wind=Direction(recipe.wind);
    }
    static Vector2 Direction(float degrees)
    {
        float a=degrees*Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(a),Mathf.Sin(a));
    }
    public static List<Stroke> Generate(CloudSeed recipe,Bounds bounds)
    {
        if(!recipe.Valid)throw new ArgumentException("无效的云场配方",nameof(recipe));
        var generator=new CloudGenerator(recipe,bounds);
        if(generator.land.kind==CloudTerrain.Mixed)generator.PopulateRegions();
        else if(recipe.version>=3)generator.PopulateBiome();
        else generator.Populate();
        if(recipe.densityOffset!=0)
            foreach(var s in generator.clouds)s.density=Mathf.Min(3,s.density*.01f*recipe.DensityPercent);
        return generator.clouds;
    }
    float Sample(int id,int channel)=>CloudTerrain.Sample(settings.seed,id,channel);
    float Signed(int id,int channel)=>2*Sample(id,channel)-1;
    Site Evaluate(int id,Vector2 p)
    {
        // Neighbouring sites share a wet/dry pattern. Rising terrain in the
        // wind direction favours deeper cells on windward slopes.
        float u=72*Sample(0,40)+p.x/180,v=72*Sample(0,41)+p.y/180;
        float wet=.72f*Mathf.PerlinNoise(u,v)+.28f*Mathf.PerlinNoise(2.7f*u,2.7f*v);
        if(land.kind!=0)return EvaluateRelief(id,p,wet);
        Vector2 upwind=p-wind*48;
        float terrain=MeadowTerrain.Height(p.x,p.y);
        float lift=Mathf.Clamp01((terrain-MeadowTerrain.Height(upwind.x,upwind.y))/22);
        float score=wet+.20f*lift+.22f*Sample(id,4);
        if(settings.weather==2)score=wet-.006f*terrain+.22f*Sample(id,4);
        return new Site(id,p,wet,lift,score);
    }
    void Populate()
    {
        // Reserve one group in view of the editor's home camera. The rest
        // use stratified candidates and a shrinking exclusion radius.
        var focal=new Vector2(55+Signed(0,1)*48,78+Signed(0,2)*47);
        if(settings.weather==3){Streets(focal);return;}
        int count=settings.weather switch{
            1=>3+Mathf.RoundToInt(17*cover),2=>4+Mathf.RoundToInt(14*cover),
            4=>2+Mathf.RoundToInt(11*cover),_=>4+Mathf.RoundToInt(20*cover)};
        bool fog=land.kind!=0 && settings.weather==2;
        var sites=new List<Site>();
        float bottom=float.MaxValue;
        int columns=fog?18:12,rows=fog?17:10;
        for(int i=1;i<=columns*rows;i++)
        {
            float x=(fog?-297:-330)+((i-1)%columns+.12f+.76f*Sample(i,1))*(fog?33:55);
            float z=(fog?-272:-118)+((i-1)/columns+.12f+.76f*Sample(i,2))*(fog?33:44);
            var p=new Vector2(x,z);
            if(z<0 && Mathf.Abs(x)<128 && settings.weather!=2)continue;
            var site=Evaluate(i,p);
            bottom=Mathf.Min(bottom,site.relief.ground);
            sites.Add(site);
        }
        // Keep a low deck in the valley even when large gaps remain on
        // neighbouring high plateaus. Increase the fill level with coverage.
        if(fog)sites.RemoveAll(s=>s.relief.ground>bottom+18+24*cover);
        sites.Sort((a,b)=>a.score==b.score?a.id.CompareTo(b.id):b.score.CompareTo(a.score));
        var chosen=new List<Site>{land.kind==0?Evaluate(0,focal):MainSite(focal)};
        if(fog && chosen[0].relief.ground>bottom+18+24*cover)chosen[0]=sites[0];
        for(float distance=148;chosen.Count<count && distance>30;distance*=.79f)
        {
            foreach(var site in sites)
            {
                bool fits=true;
                foreach(var other in chosen)
                {
                    float gap=other.id==0 && settings.weather==4?190:distance;
                    if((site.point-other.point).sqrMagnitude<gap*gap){fits=false;break;}
                }
                if(!fits)continue;
                chosen.Add(site);
                if(chosen.Count==count)break;
            }
        }
        foreach(var site in chosen)Build(site);
        if(fog)return;
        // Continue around the back of the starting viewpoint without
        // placing a cloud on top of the camera. The valley can be flown through.
        int rear=Mathf.RoundToInt(cover*4);
        for(int i=0;i<rear;i++)
        {
            int id=i+121;
            float side=(i%2==0?1:-1)*(i<2?246:136);
            Build(Evaluate(id,new Vector2(side+Signed(id,1)*32,
                (i<2?-190:-304)+Signed(id,2)*20)));
        }
    }

    void Build(Site site)
    {
        if(land.kind!=0){BuildOverTerrain(site);return;}
        int id=site.id;
        bool main=id==0;
        float scale=(.75f+.42f*cover)*(.75f+.45f*site.moisture);
        if(site.point.y < -150)scale*=.68f;
        float rise=thermal*(.68f+.34f*site.moisture+.36f*site.lift);
        float turn=settings.wind+Signed(id,5)*18;
        float level=66+Signed(id,6)*22+16*site.moisture;
        float size=main?112+11*Signed(id,7):43+43*Sample(id,7);
        switch(settings.weather)
        {
            case 2:
                Add(site,1,58+Signed(id,6)*10,new Vector3(186,28+34*rise,127)*scale,
                    settings.wind+Signed(id,5)*11);
                break;
            case 4 when main:
                Add(site,4,110+35*rise,new Vector3(235,94+69*rise,128)*scale,settings.wind);
                break;
            case 4:
                if(site.point.y>140 && site.moisture>.48f)
                    Add(site,4,91+40*rise,new Vector3(140,60+60*rise,84)*scale,turn);
                else Add(site,1,level-17,new Vector3(115,32+20*rise,69)*scale,turn);
                break;
            case 1:
                if(!main && Sample(id,8)<.34f)
                    Add(site,2,level+36,new Vector3(142,37+33*rise,94)*scale,turn);
                else Puff(site,size*scale*.71f,level+31,turn,rise*.72f);
                break;
            default:
                if(!main && site.point.y>90 && Sample(id,8)<.27f)
                    Puff(site,size*scale*.75f,level+54+Signed(id,14)*32,turn,rise*.61f);
                else if(!main && (site.point.y<0 || Sample(id,8)<.44f))
                    Add(site,1,level-29,new Vector3(88,23+19*rise,56)*scale,turn);
                else if(main)Puff(site,size*scale,level+18,turn,rise*1.32f);
                else Puff(site,size*scale,level+Signed(id,13)*23,turn,rise*.82f);
                break;
        }
    }
    void Puff(Site site,float size,float y,float angle,float rise)
    {
        int id=site.id;
        float height=size*(.28f+.19f*rise);
        var s=Group(0,new Vector3(size,height,.65f*size),angle);
        var axis=Direction(angle);
        Vector3 along=new(axis.x,0,axis.y);
        float crown=.26f*Signed(id,19)+.15f*rise;
        for(int i=0;i<3;i++)
        {
            float x=i==1?crown:(i-1)*.48f+.09f*Signed(id,10+i);
            float h=size*(.29f+rise*(.54f+.13f*Signed(id,15+i)));
            if(i!=1)h*=.41f+.24f*Sample(id,24+i);
            float r=size*(.39f+.16f*Sample(id,20+i)+(i==1?.17f:0));
            s.lobes.Add(new CloudSculpture.Stamp{
                points={along*(x*size)+Vector3.up*(h*.69f)},radii=new Vector3(r,h,r*.91f),
                heading=s.heading,strength=1});
        }
        Place(s,site.point,y);
    }
    void Streets(Vector2 focal)
    {
        // Rotate the strip lattice as a whole. The marine blueprint's
        // ridges run along its local Z axis.
        Vector2 across=new(-wind.y,wind.x);
        int count=1+Mathf.RoundToInt(5*cover);
        Vector2 origin=(focal-new Vector2(55,78))*.65f;
        for(int i=0;i<count;i++)
        {
            int lane=(i%3) switch{1=>-1,2=>1,_=>0};
            float stagger=Signed(i%3,9)*54;
            float side=(i==0 || i==4 || i==5)?1:-1;
            Vector2 point=origin+across*(lane*205+Signed(i,4)*9)+wind*(side*135+stagger);
            if(land.kind!=0){TerrainStreet(i,point,across);continue;}
            var site=Evaluate(i,point);
            float size=.69f+.31f*cover+.16f*site.moisture;
            Add(site,3,85+Signed(i,6)*8+thermal*12,new Vector3(133,24+32*thermal,148+Signed(i,7)*32)*size,
                settings.wind-90+Signed(i,5)*2);
        }
    }
    Stroke Group(int shape,Vector3 radii,float angle)=>new(){
        naturalContour=settings.version>=4 && shape>CloudShapePresets.Count,
        sceneDetail=settings.version>=4 && shape>0,
        detailedBiome=settings.version>=5 && shape>CloudShapePresets.Count,
        shapePreset=shape,presetMode=settings.mode,points={Vector3.zero},radii=radii,
        heading=Mathf.DeltaAngle(0,angle),strength=1
    };
    void Add(Site site,int shape,float y,Vector3 radii,float angle)=>Place(Group(shape,radii,angle),site.point,y);
    void Place(Stroke s,Vector2 point,float height)
    {
        // Fit in local coordinates first. Keep even the rotated box corners
        // inside the volume, including all lobes and altitude offsets.
        s.Fit();
        var dir=Direction(s.heading);
        float c=Mathf.Abs(dir.x),a=Mathf.Abs(dir.y);
        var h=s.halfSize;
        var extent=new Vector3(c*h.x+a*h.z,h.y,a*h.x+c*h.z);
        var max=bounds.extents-Vector3.one*2;
        float k=Mathf.Min(1,Mathf.Min(max.x/extent.x,Mathf.Min(max.y/extent.y,max.z/extent.z)));
        if(land.kind!=0 && s.shapePreset==1)
        {
            // Shorten long valley banks at the boundary rather than moving
            // the centre sideways onto a neighbouring mountain.
            float kx=(max.x-Mathf.Abs(point.x-bounds.center.x))/extent.x;
            float kz=(max.z-Mathf.Abs(point.y-bounds.center.z))/extent.z;
            k=Mathf.Min(k,Mathf.Max(.56f,Mathf.Min(kx,kz)));
        }
        var limit=Vector3.Max(Vector3.zero,max-k*extent);
        var center=new Vector3(point.x,height+settings.altitude,point.y)+k*s.center;
        center=Vector3.Min(bounds.center+limit,Vector3.Max(bounds.center-limit,center));
        float vertical=k;
        if(settings.version>=6)
        {
            // Align the condensation level, not the brush centres. A mountain
            // can pierce the layer. Raising an especially tall storm compresses
            // only its Y range, never its footprint or the neighbouring bases.
            float floor=Mathf.Clamp(settings.CloudBase,bounds.min.y+3,bounds.max.y-3);
            float depth=CloudShapePresets.BaseDepth(s.shapePreset);
            float headroom=(bounds.max.y-2-floor)/(1+depth);
            float under=(floor-bounds.min.y-2)/(1-depth);
            vertical=Mathf.Min(k,Mathf.Min(headroom,under)/h.y);
            center.y=floor+depth*vertical*h.y;
        }
        else
        {
            float ground=land.Height(center.x,center.z);
            if(settings.version>=3)ground=Mathf.Max(0,ground);
            if(land.kind!=0)
            {
                // Legacy worlds lifted each individual cloud to clear the terrain.
                float core=GroundUnderCore(center,dir,h*k);
                if(s.shapePreset==1 || s.shapePreset==12)core=Mathf.Min(core,ground+8);
                ground=Mathf.Max(ground,core);
                float room=Mathf.Max(5,(bounds.max.y-10-ground)*.5f);
                if(k*h.y>room)
                {
                    vertical=k=room/h.y;
                    limit=bounds.extents-Vector3.one*2-k*extent;
                }
            }
            float baseY=ground+8+k*h.y*(s.shapePreset==4?.6f:.86f);
            center.y=Mathf.Min(bounds.center.y+limit.y,Mathf.Max(center.y,baseY));
        }
        var scale=new Vector3(k,vertical,k);
        var offset=center-Vector3.Scale(s.center,scale);
        void Move(CloudSculpture.Stamp part)
        {
            part.radii=Vector3.Scale(part.radii,scale);
            part.points[0]=offset+Vector3.Scale(part.points[0],scale);
        }
        Move(s);
        foreach(var lobe in s.lobes)Move(lobe);
        s.boxed=false;
        s.Fit();
        clouds.Add(s);
    }
}
