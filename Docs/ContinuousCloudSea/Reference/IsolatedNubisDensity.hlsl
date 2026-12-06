#ifndef CLOUD_STUDY_NUBIS_DENSITY_INCLUDED
#define CLOUD_STUDY_NUBIS_DENSITY_INCLUDED

// Original implementation inspired by Schneider's Nubis (SIGGRAPH 2017):
// height profiles, coverage remapping, Perlin-Worley shape and detail erosion.
float RemapCloudDensity(float value, float lowerBound)
{
    return saturate((value - lowerBound) / max(1.0 - lowerBound, 0.001));
}

float NubisCloudDensity(float3 positionOS, float3 windOffset)
{
    float3 position = positionOS * float3(330.0, 120.0, 300.0);
    position -= sin(windOffset) * 8.0;

    float4 shapeNoise = SAMPLE_TEXTURE3D_LOD(
        _NubisNoiseTex, sampler_NubisNoiseTex,
        position / 120.0 + float3(0.23, 0.17, 0.41), 0);
    float4 detailNoise = SAMPLE_TEXTURE3D_LOD(
        _NubisNoiseTex, sampler_NubisNoiseTex,
        position / 48.0 + float3(0.61, 0.37, 0.09), 0);
    float detailFbm = dot(detailNoise.gba, float3(0.625, 0.25, 0.125));
    float2 weatherWarp = (shapeNoise.gb - 0.5) * 8.0;
    float result = 0.0;

    [unroll]
    for (int group = 0; group < 5; group++)
    {
        float2 center = group == 0 ? float2(-65, -60)
            : group == 1 ? float2(48, -45)
            : group == 2 ? float2(-36, 28)
            : group == 3 ? float2(66, 65) : float2(-75, 82);
        float2 radius = group == 0 ? float2(53, 48)
            : group == 1 ? float2(50, 45)
            : group == 2 ? float2(62, 56)
            : group == 3 ? float2(64, 61) : float2(53, 56);
        float baseHeight = group == 1 ? -21.0 : -25.0;
        float topHeight = group == 0 ? 52.0 : group == 1 ? 42.0
            : group == 2 ? 56.0 : group == 3 ? 48.0 : 43.0;
        float height = (position.y - baseHeight) / (topHeight - baseHeight);
        float heightProfile = smoothstep(0.0, 0.085, height)
            * (1.0 - smoothstep(0.72, 1.0, height));

        // Upper cross-sections contract into towers. Bases remain broad and soft.
        float towerWidth = lerp(1.08, 0.82, smoothstep(0.28, 1.0, height));
        float footprint = length((position.xz + weatherWarp - center) / radius) / towerWidth;
        float coverage = 1.0 - smoothstep(0.24, 1.0, footprint);
        coverage *= lerp(0.96, 0.82, smoothstep(0.35, 1.0, height));

        // Cellular modulation breaks smooth large envelopes into connected billows.
        float baseShape = lerp(RemapCloudDensity(shapeNoise.r, 0.24), shapeNoise.g, 0.35);
        float shape = RemapCloudDensity(baseShape * heightProfile, 1.0 - coverage);
        // Remapping preserves dense cores while fine cellular detail erodes edges.
        float erosion = lerp(detailFbm, 1.0 - detailFbm, saturate(height * 4.0));
        shape = RemapCloudDensity(shape, erosion * 0.24);
        float interiorProfile = lerp(0.82, 1.18, smoothstep(0.05, 0.62, height));
        result = max(result, smoothstep(0.0, 0.18, shape) * interiorProfile);
    }

    return _Density * _Coverage * result;
}
#endif
