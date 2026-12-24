#ifndef CLOUD_STUDY_SKY_VIEW
#define CLOUD_STUDY_SKY_VIEW
TEXTURE2D(_SkyViewTex);
SAMPLER(sampler_SkyViewTex);
#ifndef SKY_BLEND_IN_MATERIAL
float _SkyViewBlend;
#endif
float3 SunsetSkyRadiance(float3 direction,float3 sun,float3 authored)
{
    if(_SkyViewBlend<=0)return authored;
    float cosAz=dot(direction.xz,sun.xz)/max(length(direction.xz)*length(sun.xz),1e-6);
    float2 uv=float2(acos(clamp(cosAz,-1.0,1.0))/3.14159265,
        sqrt(asin(saturate(direction.y))/1.57079633));
    float3 sky=SAMPLE_TEXTURE2D_LOD(_SkyViewTex,sampler_SkyViewTex,uv,0).rgb;
    // Keep a twilight floor and the scene's existing artistic color grading.
    float3 radiance=lerp(authored,sky,_SkyViewBlend);
    // Warm forward haze and a cooler anti-solar belt at low sun angles.
    // Shared by the skydome, distant clouds and opaque terrain.
    float sunset=(1-smoothstep(.06,.32,abs(sun.y)))*smoothstep(-.12,.01,sun.y);
    float horizon=exp(-7*abs(direction.y));
    float warm=pow(saturate(dot(direction,sun)),9);
    return radiance+sunset*horizon*(float3(.12,.042,.01)*warm+
        float3(.012,.017,.04)*(1-warm));
}
#endif
