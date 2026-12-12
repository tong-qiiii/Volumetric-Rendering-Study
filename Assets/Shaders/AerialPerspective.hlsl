#ifndef CLOUD_STUDY_AERIAL_INCLUDED
#define CLOUD_STUDY_AERIAL_INCLUDED
#include "SkyView.hlsl"

// Analytic, height-dependent haze. This is not a planetary atmosphere LUT.
float AerialExponentialMean(float x)
{
    return x < 0.001 ? 1.0 - x*0.5 + x*x/6.0 : (1.0-exp(-x))/x;
}

float AerialOpticalLength(float distance, float cameraHeight, float rayHeight,
    float startDistance, float scaleHeight)
{
    float length = max(distance-startDistance, 0.0);
    if (length <= 0.0) return 0.0;
    float a = cameraHeight + rayHeight*startDistance;
    float b = a + rayHeight*length;
    float low = min(a,b), high = max(a,b);
    if (high <= 0.0) return length;
    float height = max(scaleHeight, 1.0);
    if (high-low < 0.001) return length*exp(-max(a,0.0)/height);
    float positiveLow = max(low,0.0);
    float positiveSpan = high-positiveLow;
    float fraction = positiveSpan/(high-low);
    float positiveMean = exp(-positiveLow/height)*AerialExponentialMean(positiveSpan/height);
    return length*((1.0-fraction) + fraction*positiveMean);
}

float3 AerialSkyRadiance(float3 direction, float3 horizon, float3 zenith,
    float3 sunDirection, float3 sunColor)
{
    float h = pow(saturate(direction.y),0.45);
    float3 sun = sunDirection/max(length(sunDirection),1e-5);
    float glow = pow(saturate(dot(direction,sun)),150.0)*0.18;
    // Same authored sky gradient and broad glow; the solar disk is not a haze source.
    return SunsetSkyRadiance(direction,sun,lerp(horizon,zenith,h)+sunColor*glow);
}

float3 ApplyAerialPerspective(float3 premultipliedRadiance, float opacity,
    float distance, float3 direction, float cameraHeight, float density,
    float3 extinctionTint, float startDistance, float scaleHeight,
    float3 horizon, float3 zenith, float3 sunDirection, float3 sunColor)
{
    if (density<=0.0 || distance<=startDistance) return premultipliedRadiance;
    float opticalLength = AerialOpticalLength(distance,cameraHeight,direction.y,startDistance,scaleHeight);
    float3 airT = exp(-max(density,0.0)*max(extinctionTint,0.0)*opticalLength);
    float3 source = AerialSkyRadiance(direction,horizon,zenith,sunDirection,sunColor);
    // Premultiplied composition: clear cloud pixels must add zero air radiance.
    return airT*premultipliedRadiance + opacity*(1.0-airT)*source;
}
#endif
