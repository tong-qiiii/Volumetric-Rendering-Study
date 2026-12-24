#ifndef CLOUD_STUDY_NUBIS_WORLD_DENSITY_INCLUDED
#define CLOUD_STUDY_NUBIS_WORLD_DENSITY_INCLUDED

// A connected stratocumulus deck, inspired by Nubis coverage/height/detail modeling.
// World-space sampling keeps billows round when the volume bounds are extended.
float LegacyCloudDensityWS(float3 positionWS, float3 windOffset, float densityScale, float coverage, float sculpt)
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

// Local vertical growth is controlled by a broad bank. Sample actual 3D
// cell distances for the crowns instead of lifting a 2D slice into peaks.
float RoundCloudCell(float invertedDistance)
{
    float d = 1.0 - invertedDistance;
    return 1.0 - smoothstep(0.025, 0.62, d*d);
}

// The extra controls are unit multipliers for the sandbox. The scene entry
// below supplies constants so static, transport and shadow passes agree.
float CloudBank(float3 p, float model, float phase, float lift, float roughness, float brushRadius)
{
    // Slow weather and the hollow below the lookout anchor the deck.
    // Only the smaller scales overturn. Integer UV offsets close the cycle
    // exactly on the repeating 3D noise; at phase zero retain the still view.
    float4 region = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        float3(p.x/810.0+0.23,0.17,p.z/810.0+0.41),0);
    float4 bank = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        float3((0.8*p.x+0.6*p.z)/463.0+0.62,0.52,(0.8*p.z-0.6*p.x)/463.0+0.35),0);
    float growth = smoothstep(.525,.79,region.r*.58+bank.r*.42);
    float3 bankDrift=phase*float3(1,0,0);
    float4 flow = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,p/272.0+float3(.23,.17,.41)-bankDrift,0);
    float3 warp=(float3(flow.g,flow.r,flow.b)-float3(.48,.67,.48))*float3(9,12,6);
    // Turn the displacement in the vertical plane of the prevailing wind.
    // Larger banks roll more strongly than the sheltered troughs.
    float s,c;
    sincos(phase*6.2831853*6,s,c);
    float2 windAxis=float2(.89442719,.44721360);
    float2 alongUp=float2(dot(warp.xz,windAxis),warp.y);
    float2 turn=((c-1)*alongUp+s*float2(alongUp.y,-alongUp.x))*(.55+.45*growth);
    warp.xz+=windAxis*turn.x;
    warp.y+=turn.y;
    float3 q=p+warp;
    float4 billow = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,q/252.0+float3(.61,.37,.09)-bankDrift,0);
    // Rising lobes break into smaller curls with nearly matching velocities.
    float4 lobes = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        q/113.0+float3(.47,.11,.71)-phase*float3(1,1,1),0);
    float4 curls = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        (q+(lobes.gba-.48)*2.0)/52.0+float3(.17,.83,.64)-phase*float3(3,2,1),0);
    float4 edge = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        p/27.0+float3(.31,.09,.71)-phase*float3(6,4,2),0);
    float base = 7.0+(region.r-.67)*42.0*lift+(bank.r-.67)*36.0*lift;
    float broad = ((RoundCloudCell(billow.g)-.46)*13.0+(flow.r-.67)*32.0)*lift;
    float lobesHeight = ((RoundCloudCell(lobes.g)-.46)*6.0+(lobes.r-.67)*13.0)*roughness;
    float curlsHeight = (RoundCloudCell(curls.g)-.46)*3.2+(curls.r-.67)*8.0
        + (RoundCloudCell(edge.g)-.46)*1.35+(edge.r-.67)*3.7;
    curlsHeight*=roughness;
    // A broad depression in the deck below the lookout keeps foreground
    // cloudlets below the parapet. It moves with the field, not the viewer.
    float hollow = 13.0*(1.0-smoothstep(32.0,100.0,length(p.xz)));
    float height = base + growth*6.0 + (.45+.67*growth)*broad
        + 1.27*lobesHeight + 1.52*curlsHeight - hollow;
    // Organize large updrafts along the weather front. Break the even
    // spacing of small puffs with shallow channels and taller windward banks.
    if(model>8.5)
    {
        float front = smoothstep(.37,.69,region.g*.52+bank.b*.48);
        float channel = smoothstep(.48,.77,bank.g*.72+flow.b*.28);
        float roll = dot(billow.rb-float2(.66,.48),float2(16,9));
        height += front*(7+roll)*growth-9*channel-1.5;
    }
    float depth = height - p.y;
    float body = smoothstep(-2.6,3.8,depth);
    if (model > 2.5)
    {
        // The connected core stays intact. The lobes are strongest in the
        // surface shell, with softer changes of extinction underneath.
        float shell = 1.0-smoothstep(2.0,12.0,abs(depth));
        float knobs = (RoundCloudCell(lobes.b)-.47)*3.4 + (RoundCloudCell(curls.b)-.47)*1.35;
        float pores = dot(curls.gba-.48,float3(.46,.36,.18));
        float profile = depth + .4*broad + .4*curlsHeight + shell*(knobs*.85+pores*2.0)*roughness;
        float core = 1.05+smoothstep(.24,.7,lobes.g+.4*pores);
        if(model>8.5)
        {
            // Wind-stretched filaments erode the surface only. Reuse the
            // low-frequency warp rather than adding another full noise stack.
            float3 drift=float3(p.x-.4*p.y,p.y,p.z+.18*p.y)+(curls.gba-.48)*2.4;
            float4 strand=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
                drift/float3(34,18,15)+.37-phase*float3(4,6,5),0);
            float cut=dot(strand.rgb-float3(.66,.48,.48),float3(5.5,2.8,1.5));
            profile+=shell*(cut-.35+(edge.b-.48)*2.1)*roughness;
            core*=.86+.19*growth;
        }
        body = smoothstep(-1.5,2.4,profile)*core;
    }
    // A finite brush needs its own coastline. Reuse the actual weather
    // and rolling lobes instead of terminating the deck at a smooth oval.
    if(brushRadius>.32)
    {
        float front=dot(float3(bank.g,region.b,billow.b)-.48,float3(.32,.26,.24));
        float edgeRoll=(lobes.r-.67)*.54+(curls.g-.48)*.27+(edge.b-.48)*.14;
        float fringe=.765-brushRadius+front+edgeRoll*min(roughness,1.35);
        body*=lerp(1.0,smoothstep(-.045,.11,fringe),smoothstep(.32,.57,brushRadius));
    }
    return body*smoothstep(-38.0,-28.0,p.y);
}

float CloudBank(float3 p, float model, float phase)
{
    return CloudBank(p,model,phase,1,1,0);
}

// A finite test object shared by camera, solar and scattering rays. Keep the
// lower boundary and the large lobes fixed when toggling surface erosion.
float LabCloud(float3 p, float model, float erosion, float floorCut, float crown, float phase)
{
    float4 flow = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,p/115.0+.37-phase*float3(1,1,0),0);
    float3 q = p + (flow.gba-.48)*float3(6,5,6)*saturate(erosion);
    float d = crown-length(q-float3(-6,4,0));
    d = max(d, 17.0-length(q-float3(13,-1,-3)));
    d = max(d, 15.5-length(q-float3(-24,-5,2)));
    d = max(d, 12.5-length(q-float3(29,-6,3)));
    d = max(d, 11.0-length(q-float3(-36,-9,-2)));
    d = max(d, 9.0-length(q-float3(39,-10,0)));
    d = max(d, 12.0-length(q-float3(-12,-6,-14)));
    d = max(d, 9.0-length(q-float3(5,-7,-16)));
    d = max(d, 8.0-length(q-float3(24,-9,-12)));
    d = min(d, p.y+floorCut+(flow.r-.65)*6.0*saturate(erosion));
    if (d < -6.0*max(1.0,erosion)) return 0;
    if (model > 4.5)
    {
        float4 billow = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,q/63.0+.62-phase*float3(2,2,1),0);
        float4 edge = SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
            (p+billow.gba*2.0)/22.0+.15-phase*float3(5,5,3),0);
        float relief = dot(billow.rgb-float3(.66,.48,.48),float3(11,6,2))
                     + dot(edge.rgb-float3(.66,.48,.48),float3(5,3,1));
        d += clamp(relief,-5.0,5.0)*erosion;
    }
    return smoothstep(-.9,3.4,d);
}

float LabCloud(float3 p, float model)
{
    return LabCloud(p,model,1,18,21,0);
}

// The editable cloud brush can supply its own updraft envelope while using
// exactly the same layers of relief as the original fair weather scene.
float FairWeatherRelief(float d,float3 p,float3 q,float model,float roughness,float edgeGain,float phase)
{
    float4 l=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,q/119+.36-phase*float3(1,1,0),0);
    float4 b=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,(q+4*l.gba)/58+.17-phase*float3(2,2,1),0);
    d+=(dot(l.rgb-float3(.66,.48,.48),float3(20,10,5))+
       dot(b.rgb-float3(.66,.48,.48),float3(10,5,3)))*roughness;
    if(model>6.5)
    {
        float4 e=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,(p+2*b.gba)/23+.72-phase*float3(5,5,2),0);
        d+=(dot(e.rgb-float3(.66,.48,.48),float3(6,3,1.5))-.7)*edgeGain;
        if(model>7.5)
            d+=((e.a-.48)*2.2+(b.g-.48)*3.6-smoothstep(.35,.71,l.b)*1.25)*edgeGain;
    }
    return d;
}

// Same local cell for the world grid and for a single editable biome stamp.
// The caller places the cell, supplies its growth seed and handles the border.
float FairWeatherCell(float3 v,float3 h,float baseNoise,float3 p,float3 q,
    float model,float shear,float roughness,float phase)
{
    if(model>7.5)
    {
        // Stagger growth stages and shear the upper turrets downwind.
        float activity=smoothstep(.12,.91,h.x*.64+h.z*.36);
        v.x-=max(0,v.y)*(.12+.23*h.y)*shear;
        v.z+=.11*max(0,v.y);
        v.y*=lerp(1.42,.82,activity);
        v.xz*=lerp(float2(.82,1.18),float2(1.14,.9),h.y);
    }
    v.x*=h.y>.5 ? 1 : -1;
    // A shared condensation level under a collection of growing turrets.
    float d=27-length((v-float3(0,4,0))*float3(.56,1.15,.90));
    d=max(d,19+11*h.y-length(v-float3(-12,17+11*h.y,-2)));
    d=max(d,21-length(v-float3(17,14,6)));
    d=max(d,16-length(v-float3(-36,7,1)));
    d=max(d,13-length(v-float3(39,5,-5)));
    d=max(d,14-length(v-float3(10,5,-19)));
    d=min(d,v.y+4+(baseNoise-.65)*15*saturate(roughness));
    if(d < -14*max(1.0,roughness)) return 0;
    d=FairWeatherRelief(d,p,q,model,roughness,roughness,phase);
    return smoothstep(-2.5,5.5,d);
}

// Staggered fair-weather cumulus. Perturb world coordinates before choosing the
// cell. A clear margin on all four sides prevents seams at cell boundaries.
float FairWeatherCloud(float3 p, float amount, float model, float shear, float roughness, float phase)
{
    if(p.y<52 || p.y>158 || amount<=0) return 0;
    float4 warp=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,p/242+.31,0);
    float3 q=p+(warp.gba-.48)*float3(23,11,18)*saturate(roughness);
    q.z+=27*sin(.014*p.x+.006*p.z);
    q.x+=18*sin(.019*p.z);
    float2 uv=(q.xz-float2(4,106))/float2(182,140);
    uv.x+=.5-frac(floor(uv.y+.5)*.5);
    float2 cell=floor(uv+.5);
    float3 h=frac(float3(cell.xyx)*float3(.1031,.1030,.0973)+float3(.33,.68,.19));
    h+=dot(h,h.yzx+33.33);
    h=frac((h.xxy+h.yzz)*h.zyx);
    float2 xz=(uv-cell)*float2(182,140);
    float margin=min(91-abs(xz.x),70-abs(xz.y));
    xz-=(h.xy-.5)*float2(31,32);
    float scale=(.55+.69*h.z)*(.5+.72*amount);
    float base=67+22*h.x;
    float3 v=float3(xz.x,q.y-base,xz.y)/scale;
    if(margin<=0)return 0;
    return FairWeatherCell(v,h,warp.r,p,q,model,shear,roughness,phase)*smoothstep(0,10,margin)*
        (1-smoothstep(560,680,length(p.xz)))*smoothstep(52,60,p.y)*(1-smoothstep(147,158,p.y));
}

float FairWeatherCloud(float3 p, float amount, float model)
{
    return FairWeatherCloud(p,amount,model,1,1,0);
}

#include "StormDensity.hlsl"

float NubisCloudDensityWS(float3 positionWS, float3 windOffset, float densityScale, float coverage, float sculpt, float rollPhase)
{
    float density = 0.0;
    [branch] if (sculpt > 9.5)
        density = densityScale * StormCloud(positionWS - sin(windOffset)*8.0,coverage,sculpt,rollPhase);
    else if (sculpt > 5.5 && sculpt < 8.5)
        density = densityScale * FairWeatherCloud(positionWS - sin(windOffset)*8.0,coverage,sculpt);
    else if (sculpt > 3.5 && sculpt < 5.5)
        density = densityScale * coverage * LabCloud(positionWS - sin(windOffset)*8.0, sculpt);
    else if (sculpt > 1.5)
        density = densityScale * coverage * CloudBank(positionWS - sin(windOffset) * 8.0, sculpt, rollPhase);
    else
        density = LegacyCloudDensityWS(positionWS, windOffset, densityScale, coverage, sculpt);
    return density;
}
#endif
