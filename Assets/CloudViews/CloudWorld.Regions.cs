using System.Collections.Generic;
using UnityEngine;
using Stroke=CloudSculpture.Stroke;

public sealed partial class CloudWorld
{
    readonly Stroke[] landmarks=new Stroke[11];
    List<Stroke> referenceClouds;
    int landmarkSeed,landmarkVersion;

    // The mountain viewpoint is on the foothills. Describe the terrain in
    // view, not the grass or water directly beneath the camera.
    int LocalRegion
    {
        get
        {
            var p=transform.position+transform.forward*235;
            return terrain.Weights(p.x,p.z).Dominant;
        }
    }
    string LocalWeather(CloudSeed recipe)
    {
        int region=LocalRegion;
        return $"前方  {CloudTerrain.Names[region]}    {CloudClimate.Label(region,recipe.weather)}";
    }

    int NearbyCloud()
    {
        int choice=0;
        float best=float.PositiveInfinity;
        for(int i=0;i<Drawing.Items.Count;i++)
        {
            var s=Drawing.Items[i];
            if(s.strength<=0)continue;
            Vector3 direction=s.center-transform.position;
            float cost=direction.magnitude+480*(1-Vector3.Dot(transform.forward,direction.normalized));
            if(cost<best){best=cost;choice=i;}
        }
        return choice;
    }

    // A low viewpoint for judging cloud bases against the sky. Evaluate it
    // on request only. Changing a slider never moves the camera with the cloud.
    void ViewFromBelow()
    {
        var map=new CloudTerrain(Drawing.Recipe);
        Stroke target=null;
        foreach(var s in Drawing.Items)
            if(s.strength>0){target=s;break;}
        if(target==null){Notify("先添加一朵云");return;}
        var focus=target.center;
        float lift=map.kind switch{5=>16,9=>18,10=>31,8=>14,_=>5};
        float span=Mathf.Max(target.halfSize.x,target.halfSize.z);
        float distance=Mathf.Clamp(span*1.48f,118,251);
        if(map.kind==9)distance=Mathf.Max(distance,223);
        if(target.shapePreset==11)distance=Mathf.Max(distance,1.84f*span);
        if(Drawing.Recipe.version>=6)
        {
            // Back up to retain the horizon beneath the higher cloud layer.
            float ground=Mathf.Max(0,map.Height(focus.x,focus.z));
            float reach=(focus.y-lift-ground*.45f)*1.32f;
            distance=Mathf.Max(distance,Mathf.Min(reach,292));
        }
        float best=float.PositiveInfinity;
        Vector3 position=default;
        for(int i=0;i<16;i++)
        {
            // Aim just to the side of the sun for a readable backlit edge.
            float angle=stage.Azimuth-15+(i%2==0?1:-1)*((i+1)/2)*22.5f;
            var p=focus+Quaternion.Euler(0,angle,0)*Vector3.back*distance;
            if(Mathf.Abs(p.x)>455 || Mathf.Abs(p.z)>455)continue;
            p.y=Mathf.Max(0,map.Height(p.x,p.z))+lift;
            float score=i*.9f+Mathf.Abs(focus.y-p.y-.74f*distance)*.035f;
            if(Drawing.Recipe.version>=6)score+=Mathf.Max(0,p.y+45-focus.y);
            // Keep an open foreground as well as a clear sightline to the
            // centre. A nearby dune can otherwise cover the whole horizon.
            for(int n=1;n<16;n++)
            {
                float t=n/16f;
                var q=Vector3.Lerp(p,focus,t);
                float hill=map.Height(q.x,q.z);
                score+=Mathf.Max(0,hill+lift*.65f-q.y);
                if(t<.5f)score+=Mathf.Max(0,hill-p.y-t*distance*.16f)*.4f;
            }
            if(score>=best)continue;
            best=score;
            position=p;
        }
        if(float.IsPositiveInfinity(best)){Home();return;}
        var delta=focus-position;
        yaw=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg-13;
        pitch=-Mathf.Clamp(Mathf.Atan2(delta.y,distance)*Mathf.Rad2Deg-10,15,42);
        depth=delta.magnitude;
        transform.SetPositionAndRotation(position,Quaternion.Euler(pitch,yaw,0));
        if(!Drawing.PreviewingWorld)Notify("仰视云底    R 返回全景");
    }

    // Frame the primary cloud and the ground below it. Use a neutral
    // reference for this seed so changing weather never changes the tour.
    void NextRegion()
    {
        if(CloudTerrain.Kind(Drawing.Recipe)!=CloudTerrain.Mixed)
        {
            if(Drawing.Recipe.version>=5)ViewFromBelow();
            return;
        }
        if(regionView==10){Home();return;}
        regionView=regionView==0?5:regionView+1;
        VisitArea(regionView);
        if(!Drawing.PreviewingWorld)Notify("观景点    "+CloudTerrain.Names[regionView]+"    V 下一处    R "+(Drawing.Regional?"起点":"全景"));
    }

    void VisitArea(int kind)
    {
        var map=new CloudTerrain(Drawing.Recipe);
        if(referenceClouds==null || map.seed!=landmarkSeed || Drawing.Recipe.version!=landmarkVersion)
        {
            landmarkSeed=map.seed;
            landmarkVersion=Drawing.Recipe.version;
            System.Array.Clear(landmarks,0,landmarks.Length);
            referenceClouds=CloudGenerator.Landmarks(map.seed,Drawing.Bounds,landmarks,landmarkVersion);
        }
        var target=landmarks[kind];
        if(target==null)
        {
            foreach(var other in landmarks)if(other!=null){target=other;break;}
            if(target==null)return;
        }
        var focus=target.center;
        float ground=Mathf.Max(0,map.Height(focus.x,focus.z));
        var below=new Vector3(focus.x,ground+5,focus.z);
        var aim=Vector3.Lerp(below,focus,.50f);
        float distance=kind switch{5=>288,7=>244,9=>214,_=>232};
        if(Drawing.Regional)
        {
            distance=kind switch{5=>290,6=>246,7=>275,8=>305,9=>300,_=>242};
            aim=Vector3.Lerp(below,focus,kind switch{8=>.38f,9=>.4f,_=>.60f});
        }
        float best=float.PositiveInfinity;
        Vector3 position=default;
        int directions=Drawing.Regional?36:24;
        for(int i=0;i<directions;i++)
        {
            float angle=map.InlandYaw+i*(360f/directions);
            Vector3 offset=Quaternion.Euler(0,angle,0)*Vector3.back*distance;
            var candidate=below+offset;
            float limit=Drawing.Regional?flyLimit-6:464;
            if(Mathf.Abs(candidate.x)>limit || Mathf.Abs(candidate.z)>limit)continue;
            float surface=Mathf.Max(0,map.Height(candidate.x,candidate.z));
            float context=0;
            if(Drawing.Regional)
            {
                // Look along this landscape rather than across the boundary.
                // Favour a local foreground and a matching distant skyline.
                context=RegionalViewCost(map,kind,candidate,offset,surface,target);
            }
            for(int level=0;level<3;level++)
            {
                float altitude=kind switch{5=>86,6=>64,7=>145,8=>75,9=>55,_=>74};
                candidate.y=Mathf.Max(surface+21,ground+altitude+54*level);
                if(Drawing.Regional)
                    candidate.y=surface+(kind switch{5=>20,6=>14,7=>29,8=>93,9=>39,_=>47})+30*level;
                // Avoid looking through a ridge or a foreground cloud,
                // especially when the short path from the centre crosses
                // the foothills. Prefer a view that includes some coastline.
                float cost=context+level*1.3f+surface*.006f;
                for(int n=1;n<12;n++)
                {
                    var p=Vector3.Lerp(candidate,below,n/12f);
                    float hill=map.Height(p.x,p.z)+5-p.y;
                    if(hill>0)cost+=hill*.14f;
                }
                if(cost>best)continue;
                foreach(var other in referenceClouds)
                {
                    if(other==target || (Drawing.Regional && (candidate-other.center).sqrMagnitude>600*600))continue;
                    float r=Mathf.Max(other.halfSize.x,other.halfSize.z)*.78f;
                    Vector3 inverse=new(1/r,1/other.halfSize.y,1/r);
                    var origin=Vector3.Scale(candidate-other.center,inverse);
                    float gap=Clearance(origin,Vector3.Scale(aim-candidate,inverse));
                    gap=Mathf.Min(gap,Clearance(origin,Vector3.Scale(focus-candidate,inverse)));
                    gap=Mathf.Min(gap,Clearance(origin,Vector3.Scale(below-candidate,inverse)));
                    cost+=Mathf.Max(0,1.62f-gap)*5;
                }
                var back=aim-offset*.53f;
                float behind=map.Height(back.x,back.z);
                if(kind==7 || kind==8)cost-=Mathf.Clamp01(behind/20)*(Drawing.Regional?0:.7f);
                else cost+=Mathf.Abs(behind-ground)*.004f;
                if(cost>=best)continue;
                best=cost;
                position=candidate;
            }
        }
        var delta=aim-position;
        yaw=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg-9;
        pitch=Mathf.Atan2(-delta.y,distance)*Mathf.Rad2Deg;
        depth=Mathf.Min(delta.magnitude,brushReach);
        transform.SetPositionAndRotation(position,Quaternion.Euler(pitch,yaw,0));
        if(Drawing.Regional && !Drawing.PreviewingWorld && editing)SelectCloud(NearbyCloud());
    }

    float RegionalViewCost(CloudTerrain map,int kind,Vector3 eyePoint,Vector3 offset,float surface,Stroke target)
    {
        var far=target.center-offset*.7f;
        var local=map.Weights(eyePoint.x,eyePoint.z);
        float context=5*(1-local[kind])+3*(1-map.Weights(far.x,far.z)[kind]);
        // An island reads best with the camera over the beach and open water
        // behind it. For summits, look up from the foothills, below the snow.
        if(kind==8)context=5*(1-local[8])+.48f*surface+.13f*Mathf.Max(0,map.Height(far.x,far.z));
        if(kind==9)context+=Mathf.Max(0,surface-63)*.15f;
        // Choose a direction with room for local companion clouds, avoiding
        // conspicuous silhouettes from the other side of a biome boundary.
        var forecast=CloudClimate.Resolve(kind,0);
        var forward=Quaternion.Euler(0,-9,0)*(-offset.normalized);
        var right=Vector3.Cross(Vector3.up,forward);
        float leftWeight=0,rightWeight=0;
        foreach(var s in referenceClouds)
        {
            if(s==target)continue;
            var d=s.center-eyePoint;
            d.y=0;
            float z=Vector3.Dot(d,forward);
            if(z<50 || d.sqrMagnitude>CloudSculpture.Sight*CloudSculpture.Sight)continue;
            float x=Vector3.Dot(d,right)/z;
            if(Mathf.Abs(x)>1.27f)continue;
            float weight=Mathf.InverseLerp(CloudSculpture.Sight,350,d.magnitude);
            if(s.shapePreset!=forecast.main && s.shapePreset!=forecast.secondary)
                context+=weight*2.8f;
            else
            {
                weight*=Mathf.InverseLerp(1.1f,.68f,Mathf.Abs(x))*Mathf.InverseLerp(.12f,.38f,Mathf.Abs(x-.16f));
                if(x<0)leftWeight+=weight;else rightWeight+=weight;
            }
        }
        return context-1.6f*(Mathf.Min(leftWeight,1.5f)+Mathf.Min(rightWeight,1.5f));
    }

    static float Clearance(Vector3 origin,Vector3 path)
    {
        float t=Mathf.Clamp(-Vector3.Dot(origin,path)/path.sqrMagnitude,0,.95f);
        return (origin+path*t).magnitude;
    }
}
