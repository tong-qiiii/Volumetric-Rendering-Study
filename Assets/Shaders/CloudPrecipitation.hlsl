#ifndef CLOUD_PRECIPITATION_INCLUDED
#define CLOUD_PRECIPITATION_INCLUDED
TEXTURE2D(_RainField);
SAMPLER(sampler_RainField);

// Filtering is shared by the droplet and mist passes. No rain outside
// the projected cloud footprint, above the base, or in a cleared column.
float4 RainColumn(float3 p,float4 rect)
{
    float2 uv=(p.xz-rect.xy)*rect.zw;
    float4 m=SAMPLE_TEXTURE2D_LOD(_RainField,sampler_RainField,uv,0);
    m.yz/=max(m.x,.001);
    if(any(uv<=0) || any(uv>=1))return 0;
    return m;
}

float RainBelow(float4 column,float height)
{
    return column.x*smoothstep(0,7,column.y-height);
}
#endif
