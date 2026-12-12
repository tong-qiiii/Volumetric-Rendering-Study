#ifndef CLOUD_STUDY_NUBIS_WORLD_DENSITY_INCLUDED
#define CLOUD_STUDY_NUBIS_WORLD_DENSITY_INCLUDED

// A connected stratocumulus deck, inspired by Nubis coverage/height/detail modeling.
// World-space sampling keeps billows round when the volume bounds are extended.
float NubisCloudDensityWS(float3 positionWS, float3 windOffset, float densityScale, float coverage, float sculpt)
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
    // Vary the local cloud type continuously. Broad shelves support smaller growing towers.
    if (sculpt > 0.001)
    {
        float4 cell = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex, sampler_NubisNoiseTex,
            float3(p.x/365.0+0.78,0.52,p.z/365.0+0.14),0);
        float convection = smoothstep(0.45,0.79,cell.r*0.65+weather.b*0.35);
        float bank = smoothstep(0.31,0.76,crowns.g*0.64+cell.b*0.36);
        float uplift = 21.0*convection*bank + (cell.r-0.65)*23.0 - 9.0;
        topHeight += sculpt*uplift;
    }
    float upperDepth = (topHeight - p.y) / 14.0;
    float billow = (shape.r - 0.66) * 2.4 + (shape.g - 0.46) * 1.1;
    float body = saturate(upperDepth + billow);

    // Small shallow rifts interrupt the upper surface without splitting the deck.
    float rift = smoothstep(0.72, 0.91, weather.g)
        * smoothstep(0.58, 0.76, crowns.r);
    body = saturate(body - rift * 0.45 * (1.0 - saturate(upperDepth)));
    float erosion = dot(1.0 - detail.gba, float3(0.625, 0.25, 0.125));
    body = saturate((body - erosion * 0.20) / max(1.0 - erosion * 0.20, 0.001));
    if (sculpt > 0.001)
    {
        // Distort high frequencies near the interface only, leaving a connected core.
        float3 warp = (shape.gba-0.5)*6.0 + (detail.gba-0.5)*2.0;
        float4 curls = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
            (p+warp)/72.0+float3(0.17,0.83,0.64),0);
        float4 wisps = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
            (p+warp*0.4)/24.0+float3(0.31,0.09,0.71),0);
        float relief = (curls.r-0.64)*1.18+(curls.g-0.48)*0.52
                     + (detail.r-0.64)*0.66+(wisps.r-0.64)*0.48+(wisps.g-0.48)*0.16;
        float profile = upperDepth+billow-rift*0.45*(1.0-saturate(upperDepth));
        float edge = 1.0-smoothstep(0.15,0.95,abs(profile-0.25));
        float shell = profile+relief*edge-erosion*0.18;
        float soft = smoothstep(0.025,0.39,shell);
        body=lerp(body,soft,sculpt);
    }
    float surface = lerp(smoothstep(0.0,0.25,body),body,sculpt);
    // Retain a connected lower body instead of isolated puffs and floating balls.
    float lowerBody = 1.0 - smoothstep(topHeight - 25.0, topHeight - 16.0, p.y);
    float baseFade = smoothstep(-38.0, -28.0, p.y);
    return densityScale * coverage * max(surface, lowerBody) * baseFade;
}
#endif
