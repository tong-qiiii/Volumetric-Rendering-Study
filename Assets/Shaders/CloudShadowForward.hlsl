#ifndef CLOUD_STUDY_SHADOW_FORWARD_INCLUDED
#define CLOUD_STUDY_SHADOW_FORWARD_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "CloudSunVisibility.hlsl"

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
