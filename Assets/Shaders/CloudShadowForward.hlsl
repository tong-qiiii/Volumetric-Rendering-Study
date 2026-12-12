#ifndef CLOUD_STUDY_SHADOW_FORWARD_INCLUDED
#define CLOUD_STUDY_SHADOW_FORWARD_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
TEXTURE3D(_NubisNoiseTex);
SAMPLER(sampler_NubisNoiseTex);
#include "NubisCloudDensityWorld.hlsl"

float4x4 _CloudShadowWorldToLocal;
float4 _CloudShadowWind;
float4 _CloudShadowPhase;
float _CloudShadowSculpt;
float _CloudShadowDensity, _CloudShadowCoverage, _CloudShadowEnabled, _CloudShadowSteps, _CloudShadowDebug;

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
    float opticalDepth=0;
    float3 windOffset=_CloudShadowWind.xyz*(_Time.y*_CloudShadowWind.w)+_CloudShadowPhase.xyz;
    [loop] for(int i=0;i<count;i++)
    {
        float distance=entry+(i+0.5)*stepLength;
        opticalDepth+=NubisCloudDensityWS(origin+direction*distance,windOffset,
            _CloudShadowDensity,_CloudShadowCoverage,_CloudShadowSculpt)*stepLength;
        if(opticalDepth>9.2)break;
    }
    return exp(-opticalDepth);
}

half4 CloudShadowFragmentPBR(InputData inputData, SurfaceData surfaceData)
{
    if(_CloudShadowDebug>0.5)
    {
        float visibility=CloudSunVisibility(inputData.positionWS+inputData.normalWS*0.05,GetMainLight().direction);
        return half4(visibility.xxx,1);
    }
    half4 color=UniversalFragmentPBR(inputData,surfaceData);
    #if defined(DEBUG_DISPLAY)
        return color;
    #endif
    if(_CloudShadowEnabled<0.5) return color;
    AmbientOcclusionFactor ao=CreateAmbientOcclusionFactor(inputData,surfaceData);
    Light sun=GetMainLight(inputData,CalculateShadowMask(inputData),ao);
    #ifdef _LIGHT_LAYERS
        if(!IsMatchingLightLayer(sun.layerMask,GetMeshRenderingLayer()))return color;
    #endif
    // Skip the density march where direct solar lighting is already absent.
    if(dot(inputData.normalWS,sun.direction)<=0 || max(sun.color.r,max(sun.color.g,sun.color.b))<=0
        || sun.shadowAttenuation<=0)return color;
    float visibility=CloudSunVisibility(inputData.positionWS+inputData.normalWS*0.05,sun.direction);
    BRDFData brdf;
    InitializeBRDFData(surfaceData,brdf);
    BRDFData coat=CreateClearCoatBRDFData(surfaceData,brdf);
    #if defined(_SPECULARHIGHLIGHTS_OFF)
        bool specularOff=true;
    #else
        bool specularOff=false;
    #endif
    half3 direct=LightingPhysicallyBased(brdf,coat,sun,inputData.normalWS,
        inputData.viewDirectionWS,surfaceData.clearCoatMask,specularOff);
    // Replace only the main-light term. Keep indirect sky, emission, point lights and alpha.
    color.rgb=max(color.rgb-(1.0-visibility)*direct,0);
    return color;
}

#define UniversalFragmentPBR CloudShadowFragmentPBR
#include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
#undef UniversalFragmentPBR
#endif
