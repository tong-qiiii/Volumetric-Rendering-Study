using System.Collections.Generic;
using UnityEngine;

// CW4. Allocate the weather over the map, then choose locations from one
// shared set. Neighbouring regions compete for space even across a shoreline.
public sealed partial class CloudGenerator
{
    public static List<CloudSculpture.Stroke> Landmarks(int seed,Bounds bounds,CloudSculpture.Stroke[] anchors,
        int version=CloudSeed.CurrentVersion)
    {
        var recipe=CloudSeed.Default((int)CloudLightingModel.LightVolume);
        // Keep the original tour poses independent of the editor's cloud amount.
        recipe.coverage=CloudSeed.StudyCoverage;
        recipe.version=version;
        recipe.seed=seed;
        var model=new CloudGenerator(recipe,bounds);
        model.PopulateRegions(anchors);
        return model.clouds;
    }
    void PopulateRegions(CloudSculpture.Stroke[] anchors=null)
    {
        bool extended=settings.MapScale>1;
        int side=extended?42:22;
        float span=extended?690*settings.MapScale:626;
        int count=side*side;
        var sites=new Site[count];
        var mix=new CloudTerrain.Blend[count];
        var area=new float[11];
        float humidity=settings.weather switch{1=>-.18f,2=>.24f,4=>.22f,_=>0};
        float u0=Sample(0,40)*72,v0=Sample(0,41)*72;
        for(int i=0;i<count;i++)
        {
            float x=span*((i%side+.16f+.68f*Sample(i,71))/side-.5f);
            float z=span*((i/side+.16f+.68f*Sample(i,72))/side-.5f);
            var weights=mix[i]=land.Weights(x,z);
            for(int k=5;k<=10;k++)area[k]+=weights[k]/count;
            float u=u0+x/163,v=v0+z/163;
            float wet=.71f*Mathf.PerlinNoise(u,v)+.29f*Mathf.PerlinNoise(u*2.4f,v*2.4f);
            wet+=humidity-.27f*weights[5]+.17f*weights[7]+.13f*weights[8]+.26f*weights[10];
            sites[i]=EvaluateRelief(300+i,new Vector2(x,z),wet);
        }
        if(extended)
        {
            PopulateContinent(sites,mix,area,side,anchors);
            return;
        }
        var used=new bool[count];
        var placed=new List<(Vector2 point,float radius)>();
        void Spawn(int kind,int shape,bool primary)
        {
            float spacing=shape switch{3 or 4 or 13=>150,1 or 6 or 8=>121,9 or 10=>94,12=>66,_=>78};
            if(settings.version>=5 && (shape==7 || shape==11))spacing=primary?106:91;
            if(!primary && (shape==7 || shape==8))
                spacing*=.74f+.48f*Sample(placed.Count,198);
            float Scale(int index)
            {
                float scale=shape switch{4=>.49f,13=>.51f,3 or 1=>.61f,8=>.66f,
                    11=>kind==8?.61f:.71f,6=>.58f,10=>.63f,12=>.67f,_=>.73f};
                if(settings.version>=5 && shape==7 && (kind==6 || kind==8))scale=primary?.87f:.82f;
                // Allow a few larger formations among smaller fragments.
                if(!primary && (shape==7 || shape==8 || shape==11))
                    scale*=.79f+.29f*Sample(sites[index].id,170);
                return scale*(.85f+.15f*mix[index][kind]);
            }
            float best=float.NegativeInfinity;
            int choice=-1;
            for(int i=0;i<count;i++)
            {
                if(used[i] || mix[i][kind]<.20f)continue;
                var s=sites[i];
                float score=3.9f*mix[i][kind]+Suitability(s,shape,kind)+.4f*Sample(s.id,90+shape);
                if(kind==8)score+=.52f*Mathf.Clamp01(s.relief.ground/12);
                if(kind==7)score-=mix[i][8]+mix[i][6];
                // Keep the centre of a wide bank over its region when its
                // outer lobes hit the editable volume's edge.
                float edge=Mathf.Max(Mathf.Abs(s.point.x),Mathf.Abs(s.point.y));
                score-=Mathf.Max(0,edge+.62f*spacing-325)*.012f;
                if(primary)score-=.0018f*s.point.magnitude;
                else if(settings.version>=5 && (shape==7 || shape==8))
                    score-=CellCrowding(s,shape,Scale(i));
                foreach(var other in placed)
                {
                    float separation=.5f*(other.radius+spacing);
                    float t=Mathf.Clamp01(1-Vector2.Distance(s.point,other.point)/separation);
                    score-=5*t*t;
                }
                if(score>best){choice=i;best=score;}
            }
            if(choice<0)return;
            used[choice]=true;
            var site=sites[choice];
            placed.Add((site.point,spacing));
            BiomeGroup(site,shape,primary,kind,Scale(choice));
            if(primary && anchors!=null)anchors[kind]=clouds[clouds.Count-1];
        }
        // Reserve the characteristic form first, then the smaller companion
        // forms. Coverage adjusts their numbers with the local area.
        for(int pass=0;pass<3;pass++)
        for(int k=5;k<=10;k++)
        {
            var f=CloudClimate.Resolve(k,settings.weather);
            if(pass==0){Spawn(k,f.main,true);continue;}
            if(pass==1)
            {
                if(f.extras>0 && cover>=.26f)Spawn(k,f.secondary,false);
                continue;
            }
            float factor=(.15f+1.46f*cover)*Mathf.Sqrt(area[k])*.89f;
            int mains=Mathf.Clamp(Mathf.RoundToInt(f.count*factor),1,6);
            int extra=Mathf.Clamp(Mathf.RoundToInt(f.extras*factor),0,3);
            for(int i=1;i<mains;i++)Spawn(k,f.main,false);
            for(int i=1;i<extra;i++)Spawn(k,f.secondary,false);
        }
    }

    // CW7. Lay down one progressive sequence across the whole map. Changing
    // coverage only changes its length and the sizes of the individual cells.
    // The camera can cross region boundaries without reseeding the cloud field.
    void PopulateContinent(Site[] sites,CloudTerrain.Blend[] mix,float[] area,int side,
        CloudSculpture.Stroke[] anchors)
    {
        int count=sites.Length;
        var region=new int[count];
        var core=new float[count];
        var pressure=new float[count];
        var quota=new float[11];
        var placed=new int[11];
        var companions=new int[11];
        for(int i=0;i<count;i++)
        {
            int k=region[i]=mix[i].Dominant;
            // Estimate how much of a typical cloud footprint stays above
            // the same terrain, using the adjacent jittered samples.
            float neighbours=mix[i%side==0?i:i-1][k]+mix[i%side==side-1?i:i+1][k]+
                mix[i<side?i:i-side][k]+mix[i>=count-side?i:i+side][k];
            core[i]=.6f*mix[i][k]+.1f*neighbours;
        }
        float total=0;
        for(int k=5;k<=10;k++)
        {
            var f=CloudClimate.Resolve(k,settings.weather);
            // The forecast counts describe single-biome maps. Use them as
            // relative abundances, then weight by the actual area of each.
            float abundance=.63f+.044f*(f.count+f.extras);
            if(k==5)abundance*=.67f;
            quota[k]=area[k]*abundance;
            total+=quota[k];
        }
        int budget=Mathf.RoundToInt(185*total*(.22f+1.345f*cover));
        bool Spawn(int kind,bool primary)
        {
            var f=CloudClimate.Resolve(kind,settings.weather);
            bool second=companions[kind]<Mathf.RoundToInt((placed[kind]+1f)*f.extras/(f.count+f.extras)) && !primary;
            int shape=second?f.secondary:f.main;
            float best=float.NegativeInfinity;
            int choice=-1;
            for(int i=0;i<count;i++)
            {
                if(region[i]!=kind || float.IsPositiveInfinity(pressure[i]))continue;
                var site=sites[i];
                float score=(primary?3.8f:1.42f)*core[i]+.73f*Suitability(site,shape,kind)
                    +.68f*Sample(site.id,90+shape)-pressure[i];
                if(kind==8)score+=.42f*Mathf.Clamp01(site.relief.ground/14);
                if(primary)score-=.00052f*site.point.magnitude;
                if(score>best){best=score;choice=i;}
            }
            if(choice<0)return false;
            var pick=sites[choice];
            float scale=shape switch{
                4 or 13=>.66f,1 or 3 or 6=>.78f,8=>.84f,7=>1.10f,11=>.87f,
                10 or 12=>.80f,_=>.93f};
            // Fragment the fringe of each bank at the ecotone. Distinctive
            // silhouettes retain their full size deeper inside each region.
            float interior=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.34f,.9f,core[choice]));
            scale*=.69f+.31f*interior;
            BiomeGroup(pick,shape,primary,kind,scale);
            var cloud=clouds[clouds.Count-1];
            cloud.density*=.74f+.26f*interior;
            if(primary && anchors!=null)anchors[kind]=cloud;
            placed[kind]++;
            if(second)companions[kind]++;

            // Accumulate proximity once per new cell instead of scanning
            // all earlier strokes for every candidate. Keep wider gaps between
            // unlike regions and around broad storm fronts.
            float width=shape switch{1 or 3 or 4 or 6 or 8 or 13=>38,9 or 10 or 12=>16,_=>0};
            for(int i=0;i<count;i++)
            {
                float d2=(sites[i].point-pick.point).sqrMagnitude;
                if(d2>470*470)continue;
                bool unlike=region[i]!=kind;
                float gap=(unlike?196:132)+width;
                if(d2<gap*gap)pressure[i]=float.PositiveInfinity;
                else
                {
                    float t=1-Mathf.Sqrt(d2)/470;
                    pressure[i]+=(unlike?5.5f:2.8f)*t*t;
                }
            }
            return true;
        }
        for(int k=5;k<=10;k++)Spawn(k,true);
        while(clouds.Count<budget)
        {
            // Interleave the regions by their share of the map so later
            // passes fill gaps rather than replacing earlier placements.
            int next=0;
            float best=0;
            for(int k=5;k<=10;k++)
            {
                float priority=quota[k]/(placed[k]+.5f);
                if(priority>best){best=priority;next=k;}
            }
            if(next==0)break;
            if(!Spawn(next,false))quota[next]=0;
        }
    }
}
