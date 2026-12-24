#ifndef CLOUD_STUDY_STORM_DENSITY_INCLUDED
#define CLOUD_STUDY_STORM_DENSITY_INCLUDED

// Signed interior distance in metres, scaled by the shortest radius.
float StormLobe(float3 p, float3 center, float3 radius)
{
    return (1-length((p-center)/radius))*min(radius.x,min(radius.y,radius.z));
}

// Positive distances are inside. Round the saddle where two large masses
// meet, without expanding their exposed silhouettes or blurring the noise.
float StormJoin(float a, float b, float width)
{
    float t=saturate(1-abs(a-b)/width);
    return max(a,b)+.25*width*t*t;
}

// Wind-relative coordinates shared by camera, light transport and ground shadows.
// The feeder cells merge at a common condensation level. The updraft spreads
// out downwind at the inversion, above a much narrower neck.
float StormCloud(float3 p, float amount, float model, float phase, float spread, float drift, float pillar)
{
    p.z-=251;
    if(amount<=0 || abs(p.z)>122 || p.y<12 || p.y>196) return 0;
    // Each octave travels an integer number of periods of the tiling 3D
    // noise per cycle. Keep height-dependent shear bounded even after hours.
    float4 flow=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        p/218+.34-phase*float3(1,1,-1),0);
    float updraft=smoothstep(30,85,p.y)*(1-smoothstep(117,165,p.y));
    float3 warp=flow.gba-.48;
    // Turn the displacement field in the vertical plane. The centre rises
    // faster than the flanks, which overturn in opposite directions.
    float s,c;
    sincos(phase*6.2831853*8,s,c);
    float side=clamp((p.x+32)/46,-1,1);
    float2 rolled=c*warp.xy+s*side*float2(-warp.y,warp.x);
    warp.xy=lerp(warp.xy,rolled,.35+.65*updraft);
    float3 q=p+warp*float3(18,12,16);
    float shear=smoothstep(65,158,p.y);
    if(model>11.5) q.x-=shear*drift;
    float3 v=q;
    v.x+=29;
    v.x*=57.0/pillar;
    float core=StormLobe(v,float3(0,92,4),float3(57,74,57));
    core=max(core,StormLobe(v,float3(-23,107,6),float3(39,47,39)));
    // The near face of the rising column reaches forward over the base.
    // Staggered feeder cells climb into it at different heights and depths.
    core=max(core,StormLobe(v,float3(32,90,-22),float3(39,53,43)));
    core=max(core,StormLobe(v,float3(-14,81,-33),float3(39,49,34)));
    core=max(core,StormLobe(v,float3(-55,82,-6),float3(33,43,38)));
    float feeders=StormLobe(q,float3(-19,52,6),float3(114,27,61));
    feeders=max(feeders,StormLobe(q,float3(-109,66,4),float3(36,32,36)));
    feeders=max(feeders,StormLobe(q,float3(-143,54,14),float3(39,23,33)));
    feeders=max(feeders,StormLobe(q,float3(34,76,-5),float3(40,39,45)));
    feeders=max(feeders,StormLobe(q,float3(68,62,-14),float3(30,26,28)));
    feeders=max(feeders,StormLobe(q,float3(95,55,18),float3(46,22,43)));
    feeders=max(feeders,StormLobe(q,float3(132,51,31),float3(30,16,23)));
    core=StormJoin(core,feeders,17);
    // Flatten the upper outflow progressively towards the trailing tip.
    float tail=smoothstep(-18,165,q.x);
    float3 cap=q;
    cap.y+=tail*6;
    float anvil=StormLobe(cap,float3(34,151,9),float3(spread,21,60));
    float extension=spread/128.0;
    anvil=max(anvil,StormLobe(cap,float3(34+57*extension,157,17),float3(92*extension,10,46)));
    anvil=max(anvil,StormLobe(q,float3(-5,138,9),float3(66,26,51)));
    anvil=max(anvil,StormLobe(q,float3(-24,160,-4),float3(34,21,33)));
    float distance=StormJoin(core,anvil,15)+(amount-.76)*20;
    if(distance < -21) return 0;

    // Billows of decreasing radius modulate the shell. Only the high,
    // downwind outflow stretches into horizontal ice filaments.
    float streak=tail*smoothstep(110,150,p.y);
    float3 u=q;
    u.x*=1-.62*streak;
    // Advect the feeder shelf and anvil horizontally, the tower vertically.
    // Blend the sampled fields, never the time offsets (which would stretch
    // the cloud at the transition and create a jump at the loop boundary).
    float3 cellUV=u/151+.62;
    float4 shelf=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        cellUV-phase*float3(3,0,-1),0);
    float4 rising=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        cellUV-phase*float3(1,3,-1),0);
    float4 lobes=lerp(shelf,rising,updraft);
    float4 curls=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
        (u+4*lobes.gba)/71+.16-phase*float3(4,4,-2),0);
    float relief=(RoundCloudCell(lobes.g)-.48)*13+(lobes.r-.66)*21
                +(RoundCloudCell(curls.g)-.48)*7+(curls.r-.66)*12;
    if(model>10.5)
    {
        float4 edge=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
            (u+3*curls.gba)/30+.75-phase*float3(9,10,-4),0);
        relief+=dot(edge.rgb-float3(.66,.48,.48),float3(8,5,2))+(curls.b-.48)*4;
    }
    distance+=clamp(relief,-18,18)*(1-.63*streak);
    // A lower condensation level under the moist updraft, lifting towards
    // the dry margins. The same moving eddies scallop the underside.
    float baseHeight=36+8*smoothstep(38,164,abs(q.x+22))
                    -(flow.r-.66)*16-(curls.g-.48)*7;
    distance=-StormJoin(-distance,baseHeight-p.y,9);
    float profile=smoothstep(-3.5,6,distance);
    float density=profile*(.84+.48*lobes.g)*(1-.56*streak);
    return density*smoothstep(0,.30,amount)*(1-smoothstep(182,195,p.y));
}

float StormCloud(float3 p, float amount, float model, float phase)
{
    return StormCloud(p,amount,model,phase,128,24,57);
}
#endif
