#ifndef CLOUD_STUDY_NUBIS_WORLD_DENSITY_INCLUDED
#define CLOUD_STUDY_NUBIS_WORLD_DENSITY_INCLUDED

// A connected stratocumulus deck, inspired by Nubis coverage/height/detail modeling.
// World-space sampling keeps billows round when the volume bounds are extended.
float NubisCloudDensityWS(float3 positionWS, float3 windOffset, float densityScale, float coverage)
{
    float3 p = positionWS - sin(windOffset) * 8.0;
    float4 weather = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex, sampler_NubisNoiseTex,
        float3(p.x / 620.0 + 0.23, 0.17, p.z / 620.0 + 0.41), 0);
    float4 crowns = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex, sampler_NubisNoiseTex,
        float3(p.x / 210.0 + 0.61, 0.37, p.z / 210.0 + 0.09), 0);
    float4 shape = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex, sampler_NubisNoiseTex,
        p / 150.0 + float3(0.23, 0.17, 0.41), 0);
    float4 detail = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex, sampler_NubisNoiseTex,
        p / 42.0 + float3(0.61, 0.37, 0.09), 0);

    // Regional weather raises/lowers the entire deck; smaller crowns share its base.
    float topHeight = 8.0 + (weather.r - 0.64) * 54.0
        + smoothstep(0.08, 0.94, crowns.g) * 16.0;
    float upperDepth = (topHeight - p.y) / 14.0;
    float billow = (shape.r - 0.66) * 2.4 + (shape.g - 0.46) * 1.1;
    float body = saturate(upperDepth + billow);

    // Small shallow rifts interrupt the upper surface without splitting the deck.
    float rift = smoothstep(0.72, 0.91, weather.g)
        * smoothstep(0.58, 0.76, crowns.r);
    body = saturate(body - rift * 0.45 * (1.0 - saturate(upperDepth)));
    float erosion = dot(1.0 - detail.gba, float3(0.625, 0.25, 0.125));
    body = saturate((body - erosion * 0.20) / max(1.0 - erosion * 0.20, 0.001));
    float surface = smoothstep(0.0, 0.25, body);
    // Retain a connected lower body instead of isolated puffs and floating balls.
    float lowerBody = 1.0 - smoothstep(topHeight - 25.0, topHeight - 16.0, p.y);
    float baseFade = smoothstep(-38.0, -28.0, p.y);
    return densityScale * coverage * max(surface, lowerBody) * baseFade;
}
#endif
