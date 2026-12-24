#ifndef PAINTED_RAYMARCH_INCLUDED
#define PAINTED_RAYMARCH_INCLUDED
#include "CloudLocalWindow.hlsl"

// A cloud supplies its own source function. The sun, sky, optical depth and
// optional incident field still describe a single world, including occlusion.
struct PaintIntegral
{
    float3 radiance;
    float depth, transmission, moment, weight;
};
float4 _PaintAdaptation;
TEXTURE2D(_BrushHit);
float _EraseEnabled, _AddStrength;
float4x4 _BrushFrame;

// Intersect the rotated world brush even where the existing cloud mask is
// empty. Use the camera's depth-clipped interval to keep terrain in front.
float4 AddEnvelope(float4 target,float3 eye,float3 direction,float entry,float exit)
{
    float3 p=mul((float3x3)_BrushFrame,eye-target.xyz);
    float3 d=mul((float3x3)_BrushFrame,direction);
    float t=clamp(-dot(d,p)/max(dot(d,d),1e-9),entry,exit);
    float3 local=p+t*d;
    float r=length(local);
    float aa=clamp(fwidth(r),.002,.045);
    float rim=1-smoothstep(aa,2.5*aa,abs(r-.985));
    float inside=1-smoothstep(.99-aa,1+aa,r);
    float fill=(1-smoothstep(.12,1,r))*_AddStrength;
    float3 color=target.w>0?float3(.015,.95,.62):float3(.06,.61,1.45);
    float alpha=inside*(.08+.34*saturate(fill)+.10*r*r)+.68*rim;
    return float4(lerp(color,color*1.55+.08,rim)*alpha,alpha);
}

void IntegratePaint(inout PaintIntegral ray, bool adaptive, uint rule, float density, float path, float t,
    float3 sampleOS, float3 sampleWS, float3 lightDirOS, float3 skyDirOS, float3 sunColor, float mu)
{
    bool cached=adaptive && ray.depth>=_PaintAdaptation.x;
    float tau=CloudOpticalDepth(sampleOS,lightDirOS,0,(int)clamp(_LightSteps,0,64),100,cached)*_LightExtinction;
    float indirect=0,confidence=0;
    [branch] if((rule&1u)!=0u && _FieldReady>.5)
    {
        float2 field=SAMPLE_TEXTURE3D_LOD(_LightField,sampler_LightField,sampleOS+.5,0).rg;
        indirect=max(0,field.g);
        confidence=saturate(field.r/max(.0001,density));
    }
    float4 source=PaintedSource(rule,mu,tau,indirect,confidence);
    float3 ambient=_AmbientStrength;
    if(_SkyFillStrength>0)
    {
        float skyDepth=CloudOpticalDepth(sampleOS,skyDirOS,0,(int)clamp(_SkySteps,1,3),100,cached);
        ambient+=_SkyFillColor.rgb*_SkyFillStrength*exp(-.65*skyDepth);
    }
    if(_SceneShadows>.5)
    {
        float shadow=MainLightRealtimeShadow(TransformWorldToShadowCoord(sampleWS));
        sunColor*=lerp(shadow,1,GetMainLightShadowFade(sampleWS));
    }
    float delta=density*path;
    float stepT=exp(-delta);
    float visible=ray.transmission*(1-stepT);
    float solar=visible*source.x;
    // B and F independently integrate each thinner effective medium on
    // the view path. Derive T from prior physical depth, so crossing an A,
    // C or D cloud never resets or borrows another cloud's scattering.
    [branch] if((rule&2u)!=0u)
    {
        const float3 scales=float3(.6,.36,.216);
        float3 weights=exp(-ray.depth*scales)*(1-exp(-delta*scales));
        solar+=dot(weights,source.yzw);
    }
    ray.radiance+=_FogColor.rgb*saturate(_ScatteringAlbedo)*(visible*ambient+solar*sunColor);
    ray.moment+=visible*t;
    ray.weight+=visible;
    ray.transmission*=stepT;
    ray.depth+=delta;
}

float4 MarchCloud(float3 originOS,float3 directionOS,float3 originWS,float3 rayDir,
    float entry,float exit,float2 pixel,bool water)
{
    bool adaptive;
    float2 coverage=PaintedRange(originOS,directionOS,entry,exit,adaptive);
    float4 target=0,overlay=0;
    [branch] if(_EraseEnabled>.5 || _AddStrength>0)target=LOAD_TEXTURE2D(_BrushHit,int2(0,0));
    [branch] if(_AddStrength>0 && target.w!=0)
        overlay=AddEnvelope(target,originWS,rayDir,entry,exit);
    [branch] if(coverage.x>=coverage.y)return overlay;
    if(_EraseEnabled<.5)target=0;
    Light sun=GetMainLight();
    float mu=clamp(dot(rayDir,sun.direction),-1,1);
    float3 lightDirOS=TransformWorldToObjectDir(sun.direction,false);
    float3 skyDirOS=TransformWorldToObjectDir(float3(0,1,0),false);
    float3 sunColor=sun.color*sun.distanceAttenuation;
    PaintIntegral ray=(PaintIntegral)0;
    ray.transmission=1;
    float cut=0;

    // Use the same sample locations for any combination of cloud graphs.
    int maxSamples=(int)clamp(_ViewSteps,16,_RefineView>2.5?768:256);
    bool stable=_RefineView>1.5 && _RefineView<2.5;
    // The narrow forward-scattering peak magnifies even tiny errors in
    // sun visibility. Keep full sampling towards the sun and at high gain.
    adaptive=adaptive && stable && _FieldReady>.5 && _PaintAdaptation.z>0 &&
        mu<.78 && max(sunColor.r,max(sunColor.g,sunColor.b))<3;
    int count=stable?maxSamples*2:(int)clamp(ceil((exit-entry)/max(_StepSize,.001)),1,maxSamples);
    float stepSize=(exit-entry)/count;
    float growth=exp2(log2(1+max(2*_ProjectionParams.z,exit)/45)/count);
    float boundary=0;
    float k=_RefineView>.5?.65:0;
    float jitter=frac(52.9829189*frac(dot(pixel,float2(.06711056,.00583715))));
    if(_RefineView>1.5)jitter=.5;
    else if(k>0)jitter=lerp(.5,jitter,.45);
    // Advance through the empty prefix in a tight loop. Do not jump via
    // log/pow: even one ULP can change ceil(span/1.05) and split a step.
    int begin=0;
    [branch] if(stable)
    {
        [loop] while(begin+1<count)
        {
            float next=(boundary+45)*growth-45;
            if(next>=coverage.x)break;
            boundary=next;
            begin++;
        }
    }
    [loop] for(int i=begin;i<count;i++)
    {
        float span=stepSize*(1-k+k*(2*i+1)/count);
        float start=entry+stepSize*i*(1-k+k*i/count);
        if(stable)
        {
            float next=i+1==count?exit:(boundary+45)*growth-45;
            start=max(boundary,entry);
            span=min(next,exit)-start;
            boundary=next;
            if(start>=exit)break;
            if(span<=0)continue;
        }
        if(start>coverage.y)break;
        if(!stable && start+span<coverage.x)continue;
        int parts=stable?(int)clamp(ceil(span/1.05),1,maxSamples<64?2:4):1;
        // Keep interval endpoints fixed. Only reduce subdivisions once the
        // material in front has attenuated the contribution of this interval.
        if(adaptive && ray.depth>=_PaintAdaptation.y)
            parts=min(parts,(int)max(1,ceil(span/(ray.depth<_PaintAdaptation.y+1.8?3.5:7.0))));
        float ds=span/parts;
        // A coarse interval may contain samples from different owners. Split
        // at each change of graph; never shade their combined mass with a
        // graph selected at an empty or unrelated centre of mass.
        uint rule=0;
        float mass=0,moment=0;
        int samples=0;
        [loop] for(int j=0;j<=parts;j++)
        {
            uint nextRule=0;
            float density=0;
            float t=start+(j+jitter)*ds;
            if(j<parts)
            {
                float3 pos=originOS+directionOS*t;
                float2 layers=SAMPLE_TEXTURE3D_LOD(_PaintMask,sampler_PaintMask,pos+.5,0).rb;
                float mask=max(layers.x,layers.y);
                [branch] if(mask>=.001)
                {
                    float4 owner=PaintedOwner(pos+.5);
                    nextRule=(uint)owner.x;
                    if(nextRule>0)
                    {
                        float3 ws=TransformObjectToWorld(pos);
                        float fade=CloudLocalWeight(ws.xz);
                        if(fade>0)density=_Density*fade*fade*PaintedInterior(layers,ws,_CloudWindPhase.w,owner);
                        // Only tint visible material inside the actual ellipsoid.
                        // Its falloff mirrors Stroke and the density envelope.
                        [branch] if(target.w>0 && density>0)
                        {
                            float3 local=mul((float3x3)_BrushFrame,ws-target.xyz);
                            float r2=dot(local,local);
                            if(r2<1 && PaintedOwnerID(pos+.5)==(uint)target.w)
                            {
                                float after=min(mask,smoothstep(.62,1,sqrt(r2)));
                                float loss=1-smoothstep(0,.18,after)/max(1e-6,smoothstep(0,.18,mask));
                                cut+=ray.transmission*density*ds*saturate(loss);
                            }
                        }
                    }
                }
            }
            [branch] if(mass>0 && (j==parts || (density>0 && nextRule!=rule)))
            {
                float distance=moment/mass;
                IntegratePaint(ray,adaptive,rule,mass/samples,ds*samples,distance,
                    originOS+directionOS*distance,originWS+rayDir*distance,
                    lightDirOS,skyDirOS,sunColor,mu);
                mass=moment=0;
                samples=0;
            }
            if(density>0)
            {
                rule=nextRule;
                mass+=density;
                moment+=density*t;
            }
            samples++;
        }
        // Multi-order and custom sources retain the fourth-term bound.
        if(ray.depth>(adaptive?_PaintAdaptation.z:21.321))break;
    }
    float opacity=1-ray.transmission;
    if(_AerialMode>.5 && ray.weight>1e-6)
        ray.radiance=ApplyAerialPerspective(ray.radiance,opacity,ray.moment/ray.weight,rayDir,
            originWS.y,_AerialDensity,_AerialExtinctionRGB.rgb,_AerialStart,_AerialScaleHeight,
            _AerialHorizon.rgb,_AerialZenith.rgb,_AerialSunDirection.xyz,_AerialSunColor.rgb);
    [branch] if(target.w>0)
    {
        // The contour follows the projected intersection, including holes
        // and partial occlusion. Keep the original premultiplied opacity.
        float edgeWidth=clamp(fwidth(cut)*1.35,.025,.15);
        float border=smoothstep(0,.04,cut)*(1-smoothstep(.045,.045+edgeWidth,cut));
        float fill=smoothstep(.01,.55,cut);
        float3 tint=lerp(float3(1.3,.055,.014),float3(2.2,.47,.075),border);
        ray.radiance=lerp(ray.radiance,tint*opacity,max(.50*fill,.94*border));
    }
    return overlay+(1-overlay.a)*float4(ray.radiance,opacity);
}
#endif
