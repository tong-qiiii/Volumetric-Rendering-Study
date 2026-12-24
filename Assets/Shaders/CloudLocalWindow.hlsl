#ifndef CLOUD_LOCAL_WINDOW_INCLUDED
#define CLOUD_LOCAL_WINDOW_INCLUDED
// Camera-centred, continuous falloff inside the snapped paint window.
// A zero radius leaves the original finite-volume scenes unchanged.
float4 _CloudLocalWindow;
float CloudLocalWeight(float2 pointXZ)
{
    if(_CloudLocalWindow.w<=0)return 1;
    float2 d=pointXZ-_CloudLocalWindow.xy;
    float2 r=_CloudLocalWindow.zw*_CloudLocalWindow.zw;
    return 1-smoothstep(r.x,r.y,dot(d,d));
}
#endif
