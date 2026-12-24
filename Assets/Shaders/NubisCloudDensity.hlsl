#ifndef CLOUD_STUDY_NUBIS_DENSITY_INCLUDED
#define CLOUD_STUDY_NUBIS_DENSITY_INCLUDED
#include "NubisCloudDensityWorld.hlsl"
float NubisCloudDensity(float3 positionOS, float3 windOffset)
{
    return NubisCloudDensityWS(TransformObjectToWorld(positionOS), windOffset + _CloudWindPhase.xyz, _Density, _Coverage, _CloudSculpt, _CloudWindPhase.w);
}
#endif
