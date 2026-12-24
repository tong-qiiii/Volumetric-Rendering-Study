#ifndef CLOUD_WORLD_SCENE_SHAPES_INCLUDED
#define CLOUD_WORLD_SCENE_SHAPES_INCLUDED

#include "../Shaders/NubisCloudDensityWorld.hlsl"
#include "MarineDensity.hlsl"

// Mirror CloudShapePresets IDs and their three slider values. Each transform
// frames a useful part of the scene in metres in the brush's [-1,1] box.
// The caller owns the editable brush envelope and extinction multiplier.
// Each new noise offset advances an integer number of repeats per cycle.
float CloudSceneShape(uint shapeId, float3 local, float3 tuning, float phase)
{
    float density=0;
    [branch] if(shapeId==1u)
    {
        // A strip of the weather front beyond the original lookout hollow.
        // Keep the condensation level fixed as the artist raises the top.
        float3 p=local*float3(291,54,157)+float3(0,0,185);
        p.y-=54*(tuning.y-.12)*smoothstep(-.88,-.07,local.y);
        float radius=length(local*float3(1,.84,1));
        density=saturate(CloudBank(p,9,phase,tuning.x/.65,tuning.z/1.45,radius));
    }
    else [branch] if(shapeId==2u)
    {
        // Multiple staggered cells, each with its own growth and wind shear.
        float3 p=local*float3(349,83,226)+float3(110,100,4);
        float coverage=.92+1.7*(tuning.y-.55);
        density=FairWeatherCloud(p,coverage,8,tuning.x/.28,tuning.z/.79,phase);
    }
    else [branch] if(shapeId==3u)
    {
        // Centre on the two banks and the lateral street in MarineShape.
        float x=(local.x+tuning.y*sin(3.14159265*local.z))*.5/max(.01,tuning.x);
        float3 p=float3(42+420*x,116+77*local.y,280+289*local.z);
        density=MarineShape(p,.57,8,tuning.z/.39,phase);
    }
    else [branch] if(shapeId==4u)
    {
        // StormCloud subtracts its scene's 251 m downrange offset internally.
        float3 p=local*float3(256,118,108)+float3(0,98,251);
        density=saturate(StormCloud(p,.76,12,phase,tuning.x,tuning.y,max(.01,tuning.z)));
    }
    else [branch] if(shapeId==5u)
    {
        float3 p=local*float3(65,32,38);
        density=LabCloud(p,5,tuning.x/15,tuning.y,tuning.z,phase);
    }
    return density;
}

// CW5 uses local coordinates for both relief and geometry. A small cloud
// retains the same hierarchy of features as one seen close to the camera.
// Use whole texture periods per cycle so the animated field loops cleanly.
float BiomeCumulus(float3 local,float3 tuning,float3 seed,float phase)
{
    float roughness=clamp(tuning.z,0,2);
    float3 v=local*float3(68,43,49);
    float3 p=v+seed*331;
    float4 flow=MarineNoise(p/242+.31-phase*float3(1,0,0));
    float3 warp=(flow.gba-.48)*float3(23,11,18)*saturate(roughness);
    v.y+=(1-2*saturate(tuning.x))*43-4;
    // GroundSky bends the grid over hundreds of metres. Only the relative
    // bend of a single cell belongs in a brush that can later be rotated.
    v.x+=local.z*(seed.z-.5)*13;
    v.z+=(seed.x-.5)*12*local.x*local.x;
    return FairWeatherCell(v+warp,seed,flow.r,p,p+warp,8,clamp(tuning.y,-1,1)/.26,roughness,phase);
}

float BiomeBank(float3 local,float3 tuning,float3 seed,float phase)
{
    // Frame a bank and parts of its neighbours, with the long axis downwind.
    // Mirror the band across its axis, never reverse its downwind direction.
    float across=local.x*(seed.x<.5?-1:1);
    float3 p=float3(across*86*clamp(tuning.x,.7,4)+52*(seed.y-.5),
                    114+local.y*63,248+local.z*244+108*(seed.z-.5));
    float density=MarineShape(p,clamp(.74-.30*tuning.y,.36,.82),8,clamp(tuning.z/.39,.2,2),phase);
    // Thin the outer bank before intersecting another editable brush.
    float r=dot(local.xz,local.xz);
    return density*(1-smoothstep(.39,.83,r));
}

float BiomeCirrus(float3 v,float3 tuning,float3 seed,float phase)
{
    // Stretch the octaves along the flow, then bend the strands together.
    // The feather fades along its length before reaching the brush boundary.
    float fray=clamp(tuning.z,0,2);
    float4 flow=MarineNoise(seed+v*float3(.38,.12,.31)-phase*float3(1,0,0));
    float along=saturate(.5+.55*v.x);
    float z=v.z+clamp(tuning.x,-1,1)*v.x*v.x+.3*v.x*(seed.x-.5)
          +fray*(flow.g-.48)*.42;
    float y=v.y+.34*v.x+.18*v.x*v.x+.22*z+fray*(flow.b-.48)*.35;
    float3 p=float3(.17*v.x,.21*y,.87*z)+seed.yzx;
    float4 plume=MarineNoise(p-phase*float3(1,0,0));
    float4 strand=MarineNoise(2.7*p+.17*plume.gba*fray-phase*float3(3,0,0));
    float broad=(plume.r-.66)*1.3+(plume.g-.48)*.32;
    float fine=(strand.r-.66)*.86+(strand.b-.48)*.26;
    float thickness=.36-.13*along+.44*broad;
    float face=1-smoothstep(.02,max(.08,thickness),abs(y));
    float taper=1-smoothstep(.24,.96,1.34*z*z+v.x*v.x+.18*along);
    float fibres=smoothstep(-.21,.36,broad+fine*fray+.4*(flow.r-.66)+.09-.17*along);
    return saturate(tuning.y)*face*taper*(.055+.945*fibres)*(.84-.35*along);
}

// A smooth windward rim and broken leeward edges share a single warped
// flow. Vary the crest along the ridge so it doesn't read as concentric discs.
float BiomeMountain(uint kind,float3 v,float3 tuning,float3 seed,float phase)
{
    float gain=clamp(tuning.z,0,2);
    float3 p=v*float3(.52,.28,.39)+seed;
    float4 flow=MarineNoise(p-phase*float3(1,0,0));
    float4 roll=MarineNoise(2.1*p+.14*flow.gba-phase*float3(2,1,0));
    float4 edge=MarineNoise(5.2*p+.18*roll.gba-phase*float3(4,2,1));
    float n=(flow.r-.66)*.76+(roll.r-.66)*.60+(roll.g-.48)*.23
           +(edge.r-.66)*.39+(edge.b-.48)*.17;
    float3 q=v+gain*(flow.gba-.48)*float3(.35,.24,.32);
    float density=0;
    [branch] if(kind==10u)
    {
        float r=1.15*q.x*q.x+1.58*q.z*q.z;
        float y=q.y+.25*r-.14*q.x+.12*q.z;
        float cap=q.x+.18;
        float d=.35*(1-r)-abs(y+.08);
        float upper=.20*(1-2.1*cap*cap-2.65*q.z*q.z)-abs(y-clamp(tuning.x,.15,.8)+.08);
        float rim=clamp(tuning.y,.025,.4);
        d=max(d,upper)+gain*n*(.55+.88*r);
        density=smoothstep(-rim,rim,d)*(1-smoothstep(.48,1.18,r-.84*gain*n));
    }
    else
    {
        float fall=saturate(.5+.5*q.x);
        float y=q.y-clamp(tuning.x,-1,1)*q.x+.14*(flow.b-.48);
        float width=.49-clamp(tuning.y,0,.6)*q.x;
        float d=width-length(float3(.44*q.x,y,.88*q.z))+gain*n*(.83+.86*fall);
        density=smoothstep(-.13,.21,d)*smoothstep(-.94,-.34,q.x)*(1-.68*fall);
    }
    return density;
}

float BiomeShape(uint kind,float3 local,float3 tuning,float phase,uint flags)
{
    float2 key=float2((flags>>7)&255u,(flags>>15)&255u)/255.0;
    float3 seed=float3(key,frac(dot(key,float2(12.31,5.37))));
    float field=0;
    [branch] if(kind==8u)field=BiomeCumulus(local,tuning,seed,phase);
    else [branch] if(kind==9u)field=BiomeBank(local,tuning,seed,phase);
    else [branch] if(kind==7u)field=BiomeCirrus(local,tuning,seed,phase);
    else [branch] if(kind<=11u)field=BiomeMountain(kind,local,tuning,seed,phase);
    else
    {
        float3 p=local*float3(99,74,85)+seed*409;
        float4 flow=MarineNoise(p/242+.31-phase*float3(1,0,0));
        float3 warp=(flow.gba-.48)*float3(23,11,18)*tuning.x;
        field=saturate(.5+FairWeatherRelief(0,p,p+warp,8,tuning.y,tuning.z,phase)/24);
    }
    return field;
}
#endif
