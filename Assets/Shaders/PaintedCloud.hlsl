#ifndef PAINTED_CLOUD_INCLUDED
#define PAINTED_CLOUD_INCLUDED
#include "../CloudViews/CloudSceneShapes.hlsl"
TEXTURE3D(_PaintMask);
SAMPLER(sampler_PaintMask);
TEXTURE2D(_PaintOwners);
TEXTURE3D(_PaintShape);
TEXTURE3D(_PaintSpace);
float _PaintInvCount;

// World editing keeps one padded volume-space AABB per stroke, with an
// overflow union. Only reject intervals that are certainly outside all of
// them. The original sampling lattice and weights stay anchored to the ray.
float4 _PaintRanges[96]; // 2 * CloudSculpture.MaxRanges
float _PaintRangeCount;
float2 PaintedRange(float3 origin,float3 direction,float entry,float exit,out bool adaptive)
{
    adaptive=true;
    float3 inverse=lerp(-1.0,1.0,step(0.0,direction))/max(abs(direction),1e-10);
    float first=exit,last=entry;
    [loop] for(int i=0;i<(int)_PaintRangeCount;i++)
    {
        float3 a=(_PaintRanges[2*i].xyz-origin)*inverse;
        float3 b=(_PaintRanges[2*i+1].xyz-origin)*inverse;
        float3 lo=min(a,b),hi=max(a,b);
        float start=max(entry,max(max(lo.x,lo.y),lo.z));
        float end=min(exit,min(min(hi.x,hi.y),hi.z));
        if(start<end && _PaintRanges[2*i].w<.5)adaptive=false;
        first=start<end?min(first,start):first;
        last=start<end?max(last,end):last;
    }
    return float2(first,last);
}

// Mask.r is interpolated, IDs must never be interpolated across objects.
uint PaintedOwnerID(float3 uv)
{
    uint w,h,d;
    _PaintMask.GetDimensions(w,h,d);
    uint3 n=uint3(w,h,d);
    uint3 cell=min((uint3)(saturate(uv)*n),n-1);
    float2 key=_PaintMask.Load(int4(cell,0)).ga;
    return (uint)key.x+1024u*(uint)key.y;
}

float4 PaintedOwner(float3 uv)
{
    if(_PaintInvCount<=0)return float4(0,0,0,1);
    uint id=PaintedOwnerID(uv);
    return _PaintOwners.Load(int3(id & 255u,id >> 8u,0));
}

// Atlas coordinates address texel centres. Keep trilinear interpolation
// strictly inside one object's slices. Sizes mirror CloudBake in C#.
#ifdef CLOUD_PAINT
TEXTURE3D(_PaintScatter);
TEXTURE3D(_PaintLightDensity);
float3 _PaintLightOrigin, _PaintLightInvSize;
float4 PaintedSource(uint rule,float mu,float tau,float fill,float confidence)
{
    uint slot=(rule>>3)&255u;
    float u=.5+.5*sign(mu)*(1-sqrt(saturate(1-abs(mu))));
    float v=sqrt(saturate(tau/16));
    float w=saturate(fill*.5);
    float3 uv=float3((.5+95*u)/96,(.5+47*v)/48,(slot-1+(.5+11*w)/24)*_PaintInvCount);
    float4 value=SAMPLE_TEXTURE3D_LOD(_PaintScatter,sampler_PaintMask,uv,0);
    [branch] if((rule&4u)!=0u)
    {
        uv.z+=.5*_PaintInvCount;
        value=lerp(value,SAMPLE_TEXTURE3D_LOD(_PaintScatter,sampler_PaintMask,uv,0),confidence);
    }
    return value;
}
#endif

float3 PaintedLocal(float3 p,uint id)
{
    int3 cell=int3(id&255u,id>>8u,0);
    float4 pointWS=float4(p,1);
    return float3(dot(_PaintOwners.Load(cell+int3(256,0,0)),pointWS),
                  dot(_PaintOwners.Load(cell+int3(512,0,0)),pointWS),
                  dot(_PaintOwners.Load(cell+int3(768,0,0)),pointWS));
}

// Local XYZ are trilinearly sampled in 24^3 tiles. The six mask and
// six animated noise levels are bilinearly blended between tiles.
float PaintedSpace(float3 local,float volume,float mask,float noise)
{
    float3 coord=.5+23*saturate(.5+.5*local);
    uint w,h,d;
    _PaintSpace.GetDimensions(w,h,d);
    float2 tile=5*saturate(float2(mask,noise));
    float2 base=min(floor(tile),4);
    float2 blend=tile-base;
    float3 uv=float3(coord.xy+24*base,coord.z+24*(-volume-1))/float3(w,h,d);
    float3 dx=float3(1.0/6,0,0),dy=dx.yxz;
    float a=SAMPLE_TEXTURE3D_LOD(_PaintSpace,sampler_PaintMask,uv,0).r;
    float b=SAMPLE_TEXTURE3D_LOD(_PaintSpace,sampler_PaintMask,uv+dx,0).r;
    float result=lerp(a,b,blend.x);
    [branch] if(blend.y>0)
    {
        float c=SAMPLE_TEXTURE3D_LOD(_PaintSpace,sampler_PaintMask,uv+dy,0).r;
        float e=SAMPLE_TEXTURE3D_LOD(_PaintSpace,sampler_PaintMask,uv+dx+dy,0).r;
        result=lerp(result,lerp(c,e,blend.x),blend.y);
    }
    return result;
}

// Preserve the exact field used by earlier drawings and freehand graphs.
float PaintedNoise(float3 p,float phase)
{
    float4 a=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        p/146+.13-phase*float3(1,1,0),0);
    float3 warp=(a.gba-.48)*11;
    float s,c;
    sincos(phase*31.4159265,s,c);
    warp.xy=float2(c*warp.x+s*warp.y,c*warp.y-s*warp.x);
    float4 b=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        (p+warp)/68+.49-phase*float3(2,2,1),0);
    float4 e=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        (p+2*b.gba)/26+.71-phase*float3(6,4,2),0);
    return dot(a.rgb-float3(.67,.48,.48),float3(1.12,.52,.2))
          +dot(b.rgb-float3(.67,.48,.48),float3(.69,.29,.16))
          +dot(e.rg-float2(.67,.48),float2(.32,.17));
}

// Turn the broad displacement before sampling the same 119/58/23 metre
// relief as GroundSky. Integer offsets close the animated noise cycle.
float PaintedDetail(float3 p,float phase,float3 tuning)
{
    float4 flow=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        p/242+.31-phase*float3(1,0,0),0);
    float3 warp=(flow.gba-.48)*float3(23,11,18)*tuning.x;
    float s,c;
    sincos(phase*31.4159265,s,c);
    warp.xy=float2(c*warp.x+s*warp.y,c*warp.y-s*warp.x);
    float d=FairWeatherRelief(0,p,p+warp,8,tuning.y,tuning.z,phase);
    return saturate(.5+d/25);
}

// A native block computes its input here, at ray precision. Only the
// user's subsequent operations go through the normal lookup tables.
// The camera, sun visibility, terrain shadows and PaintSeed all enter here.
float PaintedInterior(float2 layers, float3 p, float phase,float4 owner)
{
    // Freehand graphs consume the combined mask. Native scene shapes have
    // a fixed coordinate system, so union the painted lobe after their lookup.
    float mask=owner.z<=-1024?layers.x:max(layers.x,layers.y);
    float envelope=smoothstep(0,.18,mask)*owner.w;
    float body=0;
    bool lookup=owner.x>=.5;
    float3 local=0;
    float volume=owner.z;
    float noise=0;
    float height=saturate((p.y-owner.y)*volume);
    [branch] if(volume<=-1024)
    {
        uint id=(uint)owner.y;
        float4 config=_PaintOwners.Load(int3(1024u+(id&255u),id>>8u,0));
        uint flags=(uint)config.w;
        uint kind=flags&15u;
        float field=0;
        [branch] if(kind==6u && volume==-1024)
            local.y=dot(_PaintOwners.Load(int3(512u+(id&255u),id>>8u,0)),float4(p,1));
        else local=PaintedLocal(p,id);
        [branch] if(kind>=7u)field=BiomeShape(kind,local,config.xyz,phase,flags);
        else [branch] if(kind==6u)field=PaintedDetail(p,phase,config.xyz);
        else field=CloudSceneShape(kind,local,config.xyz,phase);
        lookup=(flags&32u)==0u;
        body=field;
        volume+=1024;
        height=saturate(.5+.5*local.y);
        if((flags&16u)!=0u)noise=field;
        else mask=field;
        [branch] if((flags&64u)!=0u)noise=saturate(.5+PaintedNoise(p,phase)/1.5);
    }
    else
    {
        [branch] if(volume<0)local=PaintedLocal(p,(uint)owner.y);
        float n=PaintedNoise(p,phase);
        noise=saturate(.5+n/1.5);
        body=smoothstep(.21,.64,mask+n);
    }
    [branch] if(lookup)
    {
        [branch] if(volume<0)body=PaintedSpace(local,volume,mask,noise);
        else
        {
            uint w,h,depth;
            _PaintShape.GetDimensions(w,h,depth);
            uint slot=(uint)owner.x>>11;
            float3 uv=float3(.5+31*mask,.5+31*noise,16*slot+.5+15*height)/float3(w,h,depth);
            body=SAMPLE_TEXTURE3D_LOD(_PaintShape,sampler_PaintMask,uv,0).r;
        }
    }
    float density=body*envelope;
    [branch] if(owner.z<=-1024 && layers.y>.001)
    {
        float lobe=smoothstep(.21,.64,layers.y+PaintedNoise(p,phase))*smoothstep(0,.18,layers.y);
        density=max(density,lobe*owner.w);
    }
    return density;
}

float PaintedDensity(float3 uv, float3 p, float phase)
{
    float2 mask=SAMPLE_TEXTURE3D_LOD(_PaintMask,sampler_PaintMask,uv,0).rb;
    float density=0;
    [branch] if(max(mask.x,mask.y)>=.001)
    {
        float4 owner=PaintedOwner(uv);
        [branch] if(owner.w>0)density=PaintedInterior(mask,p,phase,owner);
    }
    return density;
}
#endif
