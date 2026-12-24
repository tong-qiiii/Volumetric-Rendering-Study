#ifndef CLOUD_SUN_VISIBILITY_INCLUDED
#define CLOUD_SUN_VISIBILITY_INCLUDED
TEXTURE3D(_NubisNoiseTex);
SAMPLER(sampler_NubisNoiseTex);
#include "NubisCloudDensityWorld.hlsl"
#include "PaintedCloud.hlsl"
#include "CloudLocalWindow.hlsl"

float4x4 _CloudShadowWorldToLocal;
float4 _CloudShadowWind;
float4 _CloudShadowPhase;
float _CloudShadowSculpt;
float _CloudShadowDensity, _CloudShadowCoverage, _CloudShadowEnabled, _CloudShadowSteps, _CloudShadowDebug;
TEXTURE3D(_CloudShadowGrid);
float _CloudShadowCached;

float CloudSunVisibility(float3 origin, float3 direction)
{
    if (_CloudShadowEnabled < 0.5 || _CloudShadowDensity <= 0 || direction.y <= 0) return 1;
    float3 localOrigin=mul(_CloudShadowWorldToLocal,float4(origin,1)).xyz;
    float3 localDirection=mul((float3x3)_CloudShadowWorldToLocal,direction);
    float3 inverseDirection=rcp(lerp(-1.0,1.0,step(0.0,localDirection))*max(abs(localDirection),1e-7));
    float3 a=(-0.5-localOrigin)*inverseDirection;
    float3 b=(0.5-localOrigin)*inverseDirection;
    float3 low=min(a,b), high=max(a,b);
    float entry=max(0.0,max(low.x,max(low.y,low.z)));
    float exit=min(high.x,min(high.y,high.z));
    if (exit <= entry) return 1;
    int count=(int)clamp(_CloudShadowSteps,16,512);
    float stepLength=(exit-entry)/count;
    int first=0;
    [branch] if(_CloudShadowSculpt>12.5)
    {
        bool unused;
        float2 coverage=PaintedRange(localOrigin,localDirection,entry,exit,unused);
        if(coverage.x>=coverage.y)return 1;
        // Round outwards, keeping the original midpoint grid on the sun ray.
        first=max(0,(int)floor((coverage.x-entry)/stepLength));
        count=min(count,(int)ceil((coverage.y-entry)/stepLength));
    }
    float opticalDepth=0;
    float3 windOffset=_CloudShadowWind.xyz*(_Time.y*_CloudShadowWind.w)+_CloudShadowPhase.xyz;
    // The grid already includes extinction per metre. Keep the original
    // shadow-ray lattice, including its first and last partial intervals.
    float3 baseUV=localOrigin+.5-mul((float3x3)_CloudShadowWorldToLocal,sin(windOffset)*8);
    [loop] for(int i=first;i<count;i++)
    {
        float distance=entry+(i+0.5)*stepLength;
        float3 uv=baseUV+localDirection*distance;
        [branch] if(_CloudShadowSculpt>12.5)
        {
            float3 ws=origin+direction*distance;
            float fade=CloudLocalWeight(ws.xz);
            if(fade>0)opticalDepth+=_CloudShadowDensity*fade*fade*
                PaintedDensity(localOrigin+localDirection*distance+.5,ws,_CloudShadowPhase.w)*stepLength;
        }
        else
        {
            [branch] if(_CloudShadowCached>.5 && all(abs(uv-.5)<=.5))
                opticalDepth+=SAMPLE_TEXTURE3D_LOD(_CloudShadowGrid,sampler_LinearClamp,uv,0).r*stepLength;
            else opticalDepth+=NubisCloudDensityWS(origin+direction*distance,windOffset,
                _CloudShadowDensity,_CloudShadowCoverage,_CloudShadowSculpt,_CloudShadowPhase.w)*stepLength;
        }
        if(opticalDepth>9.2)break;
    }
    return exp(-opticalDepth);
}

#endif
