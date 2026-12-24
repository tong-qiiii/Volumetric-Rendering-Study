#ifndef CLOUD_RAYMARCH_INCLUDED
#define CLOUD_RAYMARCH_INCLUDED
// The scene supplies IntersectVolume, SampleDensity and coordinates in metres
// along a ray. The lab, both land views and the ocean share this integrator.
// MARINE_SHOW selects only the optional marine presentation shortcuts.
float CloudOpticalDepth(float3 positionOS, float3 sampleDirOS, float3 windOffset, int steps, float limit=100.0, bool cached=false)
{
    if (steps == 0)
        return 0.0;

    float entry;
    float exit;
    if (!IntersectVolume(positionOS, sampleDirOS, entry, exit) || exit <= 0.0)
        return 0.0;

    if (_CumulusMode > 0.5) exit=min(exit,limit);
    float stepLength = exit / steps;
    float opticalDepth = 0.0;
    #ifdef CLOUD_GRID_SHADOWS
    // The same moving volume supplies sunlight and sky shadow taps. Leave
    // the view density procedural so silhouettes retain fine erosion.
    float3 offset=TransformWorldToObjectDir(sin(windOffset+_CloudWindPhase.xyz)*8.0,false);
    #endif
    [loop]
    for (int i = 0; i < steps; i++)
    {
        float a=exit*pow((float)i/steps,2.0);
        float b=exit*pow((float)(i+1)/steps,2.0);
        float distance = _CumulusMode > .5 ? (a+b)*.5 : (i+.5)*stepLength;
        float weight = _CumulusMode > .5 ? b-a : stepLength;
        float3 sampleOS = positionOS + sampleDirOS * distance;
        #ifdef CLOUD_GRID_SHADOWS
        float3 uv=sampleOS-offset+.5;
        float sigma=SAMPLE_TEXTURE3D_LOD(_LightField,sampler_LightField,uv,0).r;
        opticalDepth += sigma * weight;
        #elif defined(CLOUD_PAINT)
        // Both caches contain extinction per metre, including _Density.
        [branch] if(cached)
        {
            float3 uv=(sampleOS-_PaintLightOrigin)*_PaintLightInvSize;
            opticalDepth+=SAMPLE_TEXTURE3D_LOD(_PaintLightDensity,sampler_LightField,uv,0).r*weight;
        }
        else
            opticalDepth+=SampleDensity(sampleOS,windOffset,false)*weight;
        #else
        opticalDepth += SampleDensity(sampleOS, windOffset, false) * weight;
        #endif
    }
    return opticalDepth;
}

#ifdef CLOUD_PAINT
// CloudWorld selects scattering at the owner of each segment. Never enter
// landscape-wide phase, octave, stylization or termination branches here.
#include "PaintedRaymarch.hlsl"
#else
float4 MarchCloud(float3 originOS,float3 directionOS,float3 originWS,float3 rayDir,
    float entry,float exit,float2 pixel,bool water)
{
    // The capture tool can request a dense midpoint reference. Keep
    // the interactive slider and all ordinary modes capped at 256.
    int maxSamples = (int)clamp(_ViewSteps,16.0,_RefineView>2.5 ? 768.0 : 256.0);
    int sampleCount = (int)clamp(ceil((exit - entry) / max(_StepSize, 0.001)), 1.0, (float)maxSamples);
    float uniformStep = (exit - entry) / sampleCount;
    Light mainLight = GetMainLight();
    #ifndef CLOUD_OCEAN
    float3 lightDirOS = TransformWorldToObjectDir(mainLight.direction, false);
    float cosTheta = clamp(dot(rayDir, mainLight.direction), -1.0, 1.0);
    float phase = RelativeHenyeyGreenstein(cosTheta, _Anisotropy);
    phase = lerp(phase, RelativeHenyeyGreenstein(cosTheta, _SecondaryAnisotropy), _PhaseBlend);
    #else
    float3 lightDirOS = mainLight.direction;
    float cosTheta = clamp(dot(rayDir,mainLight.direction),-1,1);
    float phase = lerp(CloudRelativeHG(cosTheta,.45),CloudRelativeHG(cosTheta,-.2),.25);
    #endif
    bool mieLighting = _CloudLightingMode > 0.5;
    bool hybrid = _CloudLightingMode > 7.5;
    bool fieldMode = hybrid || (_CloudLightingMode > 3.5 && _CloudLightingMode < 4.5);
    bool useField = fieldMode && _FieldReady > 0.5 && _NubisShape > 0.5;
    // The lab and research captures use 0.5. Only the landscape F slider
    // moves away from this neutral response. These terms are uniform per ray.
    #if defined(CLOUD_OCEAN) && !defined(MARINE_SHOW)
    const float style=0;
    #else
    float style=hybrid && useField ? 2*saturate(_HybridStyle)-1 : 0;
    #endif
    float softAmount=max(-style,0);
    float reliefAmount=max(style,0);
    float3 wrapLight=softAmount*(_AmbientStrength+_SkyFillStrength*.20)
        *float3(1.10,.62,.80);
    #ifdef MARINE_SHOW
    // The seascape already lifts the cloud base and compresses highlights.
    // Reserve headroom for the texture of sunlit white clouds.
    wrapLight*=.45;
    float octaveGain=1-.40*softAmount;
    #endif
    bool powder = _CloudLightingMode > 2.5 && _CloudLightingMode < 3.5;
    bool multiScattering = (_CloudLightingMode > 1.5 && _CloudLightingMode < 2.5)
        || hybrid || (fieldMode && !useField);
    float4 octavePhase = 0;
    float4 extinctionScale = 1;
    float4 scatteringRatio = 1;
    if (mieLighting)
    {
        float4 parameters = CloudMieParameters(_MieDiameter);
        float angularScale = 1.0;
        float e = 1.0;
        float s = saturate(_ScatteringAlbedo);
        // Frostbite / Wrenninge-style octaves: sigma_s*a^n, sigma_t*b^n.
        // a<=b keeps every effective octave's scattering albedo <=1.
        float b = clamp(_MSExtinction, 0.1, 0.95);
        float a = min(saturate(_MSContribution), b);
        [unroll] for (int order=0; order<4; order++)
        {
            octavePhase[order] = CloudRelativeMie(cosTheta, parameters, angularScale);
            extinctionScale[order] = e;
            scatteringRatio[order] = s / e;
            angularScale *= saturate(_MSPhase);
            e *= b;
            s *= a * saturate(_ScatteringAlbedo);
        }
        phase = octavePhase.x;
    }
    // URP does not populate the per-object light mask for the background
    // proxy. Its directional sunlight is the same light as the ocean's sky.
    float3 sunColor = mainLight.color;
    #ifndef CLOUD_OCEAN
    sunColor *= mainLight.distanceAttenuation;
    #endif
    // Dense numerical controls may exceed the interactive step limit.
    float lightLimit = _CloudSculpt > 3.5 || _RefineView>2.5 ? 64.0 : 8.0;
    int lightSteps = _LightExtinction > 0.0 ? (int)clamp(_LightSteps, 0.0, lightLimit) : 0;
    #ifdef CLOUD_OCEAN
    float3 skyDirOS = float3(0,1,0);
    #else
    float3 skyDirOS = TransformWorldToObjectDir(float3(0.0, 1.0, 0.0), false);
    #endif
    float3 skyColor = _SkyFillColor.rgb * _SkyFillStrength;
    int skySteps = (int)clamp(_SkySteps,1.0,3.0);
    #ifndef CLOUD_OCEAN
    float3 wind = _WindDirection.xyz / max(1e-4, length(_WindDirection.xyz));
    float3 windOffset = wind * (_Time.y * _NoiseSpeed);
    #else
    float3 windOffset = 0; // Ocean rays already start in moving cloud coordinates.
    #endif
    float transmittance = 1.0;
    float3 multiViewTransmittance = 1.0;
    float3 accumulatedColor = 0.0;
    float cloudDistanceSum = 0.0;
    float cloudDistanceWeight = 0.0;
    bool fast=_ShowcaseFast>.5 && _RefineView<2.5;
    // A small direct transmittance does not bound the higher orders of B/F.
    // Keep their original subdivisions, as well as strong forward highlights.
    bool adaptive=fast && !multiScattering && cosTheta<.78 &&
        max(sunColor.r,max(sunColor.g,sunColor.b))<3;

    float jitter = _CumulusMode > .5 ? frac(52.9829189*frac(dot(pixel,float2(.06711056,.00583715)))) : .5;
    #ifndef MARINE_SHOW
    // Remap interval boundaries with f(t)=t*(1-k+k*t). Its exact differences
    // sum to the original path length, including the depth-clipped final segment.
    float k = _RefineView>0.5 ? 0.65 : 0;
    if (k>0) jitter=lerp(0.5,jitter,0.45);
    // Anchor cells to camera distance so adjacent rays cannot move
    // every sample when they hit different depths. Clip both ends below.
    bool midpoint = _RefineView>1.5 && _NubisShape>0.5 && _CumulusMode>0.5;
    bool stableGrid = midpoint && _RefineView<2.5;
    if (midpoint) jitter=0.5;
    float growth = 1.0;
    if (stableGrid)
    {
        sampleCount = maxSamples * 2;
        float gridScale = max(2.0*_ProjectionParams.z,exit);
        growth = exp2(log2(1.0+gridScale/45.0)/sampleCount);
    }
    #else
    sampleCount=(int)clamp(_ViewSteps*(water?.32:1),24,220);
    // At steep elevations the slab is short. Retain the full budget on
    // long horizon rays, and use a coarser budget for rough reflections.
    if(fast)
    {
        int budget=water ? (int)ceil(_ViewSteps*.22) : (int)ceil((exit-entry)/2.35);
        sampleCount=min(sampleCount,max(24,budget));
    }
    uniformStep=(exit-entry)/sampleCount;
    if(_RefineView>1.5)jitter=lerp(.5,jitter,.28);
    #endif
    #ifndef CLOUD_OCEAN
    bool shafts = useField && _BeamReady>0.5 && _BeamStrength>0.0 && mainLight.direction.y>0;
    float3 beamOrigin = originWS - sin(windOffset+_CloudWindPhase.xyz)*8.0;
    #ifdef CLOUD_GRID_SHADOWS
    float3 fieldOrigin=originOS+.5-TransformWorldToObjectDir(sin(windOffset+_CloudWindPhase.xyz)*8.0,false);
    float3 brickRate=abs(directionOS)*_ActiveSize.xyz;
    float maxRate=max(brickRate.x,max(brickRate.y,brickRate.z));
    #endif
    // Mountains stay in world space while clouds move in the wind.
    float3 ridgeOrigin=mul(_WorldToRidge,float4(originWS,1)).xyz;
    float3 ridgeDirection=mul((float3x3)_WorldToRidge,rayDir);
    float beamEnergy=0;
    #endif
    float boundary = 0.0;
    int firstSample=0;
    #ifndef MARINE_SHOW
    // Advance through clear air on the same stable integration grid. Do not
    // re-space the samples after clipping or discard the last partial cell.
    [branch] if(fast && stableGrid)
    {
        [loop] while(firstSample+1<sampleCount)
        {
            float next=(boundary+45.0)*growth-45.0;
            if(next>entry)break;
            boundary=next;
            firstSample++;
        }
    }
    #else
    float3 marineHaze=ClearSky(rayDir,mainLight.direction,sunColor)*.40+
        .60*float3(.27,.324,.51)*(_MarinePhase>.5?.29:1);
    #endif
    [loop]
    for (int i = firstSample; i < sampleCount; i++)
    {
    #ifndef MARINE_SHOW
        float stepLength = uniformStep*(1.0-k+k*(2*i+1)/sampleCount);
        float start = entry + uniformStep*i*(1.0-k+k*i/sampleCount);
        if (stableGrid)
        {
            float next = (i+1==sampleCount) ? exit : (boundary+45.0)*growth-45.0;
            start = max(boundary,entry);
            stepLength = min(next,exit)-start;
            boundary = next;
            if(start>=exit)break;
            if(stepLength<=0)continue;
        }
        int parts = stableGrid ?
            (int)clamp(ceil(stepLength/1.05),1.0,maxSamples<64 ? 2.0 : 4.0) : 1;
        if(adaptive && transmittance<.10)
            parts=min(parts,(int)max(1,ceil(stepLength/(transmittance<.017?7.0:3.5))));
        bool emptyCell=false;
        #ifdef CLOUD_GRID_SHADOWS
        // Trilinear occupancy checks the surrounding bricks. Only use it
        // when the whole interval fits within that neighbourhood. The
        // procedural cloud still defines the visible surface of active cells.
        if(fast && _ActiveReady>.5 && stepLength*maxRate<.80)
        {
            float3 uv=fieldOrigin+directionOS*(start+.5*stepLength);
            if(all(abs(uv-.5)<.5))
                emptyCell=SAMPLE_TEXTURE3D_LOD(_ActiveCells,sampler_LightField,uv,0).r==0;
        }
        if(emptyCell && !shafts)continue;
        #endif
        // Integrate extinction within the cell first. Reuse its first
        // moment to place the more expensive lighting evaluation.
        float sum = 0, moment = 0;
        [loop] for (int j=0; j<(emptyCell?0:parts); j++)
        {
            float t = (j+jitter)/parts;
            float3 pointOS = originOS+directionOS*(start+t*stepLength);
            float d = SampleDensity(pointOS,windOffset,true);
            sum += d;
            moment += d*t;
        }
    #else
        float stepLength=uniformStep;
        float start=entry+uniformStep*i;
        float distanceAlongRay=start+jitter*stepLength;
        float3 sampleOS=originOS+directionOS*distanceAlongRay;
        float detail,erosion;
        float4 voxel;
        float density=MarineViewDensity(sampleOS,distanceAlongRay,detail,erosion,voxel,
            adaptive && transmittance<.10);
        if(density<=0)continue;
    #endif
    #ifndef CLOUD_OCEAN
        // Use the same receiver for direct sunlight in clouds and air.
        float ridgeLight=1;
        if(useField && _RidgeReady>.5 && (shafts || sum>0))
        {
            float3 uvw=ridgeOrigin+ridgeDirection*(start+.5*stepLength);
            float edge=.5-max(max(abs(uvw.x-.5),abs(uvw.y-.5)),abs(uvw.z-.5));
            if(edge>0)
            {
                float light=SAMPLE_TEXTURE3D_LOD(_RidgeLight,sampler_LinearClamp,uvw,0).r;
                ridgeLight=lerp(1,light,smoothstep(0,.035,edge));
            }
        }
        // Clear air contributes even when cloud density is zero.
        // The same depth-clipped cell and front-to-back attenuation
        // keep rays behind opaque terrain and dense cloud out of view.
        if (shafts)
        {
            float dist = start+.5*stepLength;
            float3 p = beamOrigin + rayDir*dist;
            float s=dot(p.xz,_BeamAxis.xy);
            float u=dot(p.xz,float2(_BeamAxis.y,-_BeamAxis.x));
            float v=p.y-s*_BeamAxis.z;
            float3 uvw=float3((u+144.0)/288.0,(v+32.0)/96.0,(s+32.0)/320.0);
            float fade=smoothstep(4.0,32.0,dist)*(1-smoothstep(130.0,220.0,dist))
                *smoothstep(0.0,0.06,min(min(uvw.y,1.0-uvw.y),min(uvw.z,.5-abs(uvw.x-.5))));
            if(fade>0)
            {
                float lit=SAMPLE_TEXTURE3D_LOD(_SunVisibility,sampler_SunVisibility,uvw,0).r;
                float haze=exp(-max(p.y-24.0,0.0)*.035-dist*.006);
                beamEnergy+=fade*transmittance*exp(-.5*sum/parts*stepLength)*lit*haze*stepLength*ridgeLight;
            }
        }
    #else
        float ridgeLight=1;
    #endif
    #ifndef MARINE_SHOW
        if (sum<=0) continue;
        float density = sum/parts;
        float distanceAlongRay = start + (parts>1 ? moment/sum : jitter)*stepLength;
        float3 sampleOS = originOS + directionOS * distanceAlongRay;

    #endif
        #if defined(MARINE_SHOW)
        float open=saturate(voxel.a/max(.43,saturate(voxel.r*75)));
        float sunDepth=useField && !hybrid ? -log(max(.0001,open)) : SunDepth(sampleOS,lightDirOS,lightSteps);
        #else
        float sunDepth = CloudOpticalDepth(sampleOS, lightDirOS, windOffset, lightSteps);
        #endif
        #ifdef MARINE_SHOW
        float sunTransmittance=exp(-max(0,sunDepth+erosion*detail*1.5));
        #else
        float sunTransmittance = exp(-sunDepth * _LightExtinction);
        #endif
        // A broader, less attenuated lobe approximates light scattered into the cloud interior.
        float fill = _CloudBounce * max(0.0, sqrt(sunTransmittance) - sunTransmittance);
        // Explicit scattering octaves replace the old ad-hoc bounce term.
        if (_CloudLightingMode > 1.5) fill = 0;
        if (powder)
        {
            // Artist comparison: a density-dependent powder response, strongest away from the sun.
            float powderTerm = 2.0*(1.0-exp(-2.0*sunDepth*_LightExtinction));
            sunTransmittance *= lerp(1.0,powderTerm,saturate(0.5-0.5*cosTheta));
        }
        // Only the indirect source is split. A single direct/sky integral
        // remains at view resolution. If the grid is unavailable F becomes B.
        float gridWeight=1;
        if (useField)
        {
    #ifndef CLOUD_OCEAN
            float3 advectedOS = sampleOS - TransformWorldToObjectDir(
                sin(windOffset+_CloudWindPhase.xyz)*8.0,false);
            float4 field = SAMPLE_TEXTURE3D_LOD(_LightField,sampler_LightField,advectedOS+0.5,0);
    #else
            #ifdef MARINE_SHOW
            float4 field=voxel;
            field.g*=(_CloudLightingMode==4 ? .47+.53*open : 1);
            #else
            float4 field=Field(sampleOS);
            #endif
    #endif
            #ifdef CLOUD_OCEAN
            if(hybrid)
                field=SAMPLE_TEXTURE3D_LOD(_HybridField,sampler_LightField,
                    (sampleOS-float3(0,142,0))/float3(1536,144,1536)+.5,0);
            #endif
            if(hybrid)
            {
                // Prefer the grid in dense, occluded interiors. At thin edges
                // and toward the solar aureole preserve directional octaves.
                float confidence=saturate(field.r/max(.0001,density));
                float shadow=smoothstep(.25,2.8,sunDepth*_LightExtinction);
                float forward=smoothstep(.45,.97,cosTheta);
                gridWeight=(.22+.68*shadow)*confidence*(1-.82*forward);
                float bias=2*saturate(_HybridStyle)-1;
                gridWeight=lerp(gridWeight,bias<0 ? 0 : confidence,abs(bias));
            }
            // G is the broad, indirect incoming source. Its albedo is applied at this collision below.
            fill = max(field.g,0.0)*gridWeight;
        }
        #ifdef MARINE_SHOW
        fill*=.75;
        #endif
        float lighting = phase * sunTransmittance * ridgeLight + fill;
        float sceneShadow = 1.0;
    #ifndef CLOUD_OCEAN
        if (_SceneShadows > 0.5)
        {
            float3 sampleWS = originWS + rayDir * distanceAlongRay;
            float shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(sampleWS));
            shadow = lerp(shadow, 1.0, GetMainLightShadowFade(sampleWS));
            sceneShadow = shadow;
            lighting *= shadow;
        }
    #endif
    #ifndef MARINE_SHOW
        float3 ambient = _AmbientStrength;
        float skyAccess=1;
        if (_SkyFillStrength > 0.0)
        {
            // An upward trace approximates sky occlusion, without integrating the whole hemisphere.
            float skyDepth = CloudOpticalDepth(sampleOS, skyDirOS, windOffset, skySteps);
            skyAccess=exp(-0.65 * skyDepth);
            ambient += skyColor * skyAccess;
        }
        float3 sourceColor = _FogColor.rgb * (ambient + sunColor * lighting);
    #else
        float skyAccess=sunTransmittance;
        float3 sourceColor=MarineSource(sampleOS,sunColor,mainLight.direction,lighting,sunDepth,
            useField,detail,erosion,density);
    #endif
        // Style the local cloud source before integrating it. Open faces
        // receive less wrap light than occluded pockets. Reuse visibility
        // already available here, with no extra shadow rays or texture taps.
        if(style!=0)
        {
            float access=lerp(skyAccess,sunTransmittance*ridgeLight,.65);
            float shade=1-saturate(access);
            sourceColor+=wrapLight*(.32+.68*shade);
            sourceColor*=1+reliefAmount*(.07-shade*float3(.68,.56,.43));
        }
        if (mieLighting) sourceColor *= scatteringRatio.x;
    #ifndef CLOUD_OCEAN
        // A transient local emitter. Integrate with the view transmittance
        // without changing the sun or invalidating the solar transport grid.
        [branch] if (_WeatherStrike.w > 0)
        {
            float3 delta = originWS + rayDir*distanceAlongRay - _WeatherStrike.xyz;
            float r2 = dot(delta,delta);
            float light = 3.8*exp2(-r2*.0017) + .86*exp2(-r2*.00020);
            sourceColor += float3(.52,.68,1.15) * (_WeatherStrike.w * light);
        }
    #endif
        float stepTransmittance = exp(-density * stepLength);
        float visibleWeight = transmittance * (1.0 - stepTransmittance);
        cloudDistanceSum += visibleWeight * distanceAlongRay;
        cloudDistanceWeight += visibleWeight;
        #ifdef MARINE_SHOW
        float air=exp(-max(distanceAlongRay-115,0)*.00041);
        accumulatedColor+=visibleWeight*lerp(marineHaze,sourceColor,air);
        #else
        accumulatedColor += visibleWeight * sourceColor;
        #endif
        if (multiScattering)
        {
            // Reuse the measured sun optical depth, but integrate each
            // thinner effective medium on BOTH sun and view paths.
            [unroll] for (int order=1; order<4; order++)
            {
                float localT = exp(-density * stepLength * extinctionScale[order]);
                float sunT = exp(-sunDepth * _LightExtinction * extinctionScale[order]);
                float3 incoming = sunColor * sceneShadow * octavePhase[order] * sunT;
                if(hybrid && useField)incoming*=1-gridWeight;
                #ifdef MARINE_SHOW
                incoming*=air*octaveGain;
                #endif
                accumulatedColor += _FogColor.rgb * incoming * scatteringRatio[order]
                    * multiViewTransmittance[order-1] * (1.0-localT);
                multiViewTransmittance[order-1] *= localT;
            }
        }
        transmittance *= stepTransmittance;
        if (multiScattering ? multiViewTransmittance.z < 0.01 : transmittance < 0.01)
            break;
    }

    float opacity = 1.0-transmittance;
    #ifndef CLOUD_OCEAN
    if (_AerialMode > 0.5 && cloudDistanceWeight > 1e-6)
    {
        float distance = cloudDistanceSum/cloudDistanceWeight;
        accumulatedColor = ApplyAerialPerspective(accumulatedColor,opacity,distance,rayDir,
            originWS.y,_AerialDensity,_AerialExtinctionRGB.rgb,_AerialStart,_AerialScaleHeight,
            _AerialHorizon.rgb,_AerialZenith.rgb,_AerialSunDirection.xyz,_AerialSunColor.rgb);
    }
    if (shafts)
    {
        float aerosol=RelativeHenyeyGreenstein(cosTheta,.72);
        accumulatedColor+=beamEnergy*_BeamStrength*.013*aerosol*sunColor;
    }
    #endif
    return float4(accumulatedColor, opacity);
}
#endif // CLOUD_PAINT
#endif
