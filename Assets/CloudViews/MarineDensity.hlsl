#ifndef MARINE_DENSITY_INCLUDED
#define MARINE_DENSITY_INCLUDED

// The transported tile is 1536 m across. Every noise octave and weather
// feature is continuous across its horizontal seams. Heights are in metres.
float4 MarineNoise(float3 p)
{
    return SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,p,0);
}

float MarineCell(float2 p,float2 center,float2 extent)
{
    float2 d=p-center;
    d-=1536*round(d/1536);
    return 1-length(d/extent);
}

float MarineShape(float3 p,float coverage,float detail,float crestScale,float phase)
{
    if(p.y<=71 || p.y>=213 || coverage<=0) return 0;
    float2 h=p.xz/1536;
    float4 w=MarineNoise(float3(h.x+.23,.174,h.y+.51));
    float4 t=MarineNoise(float3(2*h.x+.14,.65,2*h.y+.13));
    float2 v=p.xz+(t.gb-.48)*26+(w.gb-.48)*34;
    // A broad overhead bank and two laterally separated cloud streets.
    float main=MarineCell(v,float2(19,177),float2(78,139));
    main=max(main,MarineCell(v,float2(-63,344),float2(104,154)));
    main=max(main,MarineCell(v,float2(-112,94),float2(28,34)));
    main=max(main,MarineCell(v,float2(227,310),float2(111,208)));
    main=max(main,MarineCell(v,float2(192,516),float2(116,93)));
    main=max(main,MarineCell(v,float2(-189,435),float2(88,54)));
    main=max(main,MarineCell(v,float2(-60,184),float2(49,72)));
    main=max(main,MarineCell(v,float2(-72,462),float2(142,76))*.56);
    main=max(main,MarineCell(v,float2(248,555),float2(206,120))*.76);
    float weather=(w.r-.654)*3.4+(w.g-.47)*.60+(t.r-.654)*1.3;
    float front=1-smoothstep(.68,1,length((frac((p.xz-float2(8,185))/1536+.5)-.5)*1536/float2(365,365)));
    float mass=lerp(weather-.065,.62*main+.27*weather-.07,front)+(coverage-.58)*1.42;
    if(mass<-.34)return 0;
    float4 body=MarineNoise(p/384+float3(.12,.41,.91)-phase*float3(1,0,0));
    float4 billow=MarineNoise((p+7*(body.gba-.48))/153.6+float3(.56,.14,.21)-phase*float3(2,1,1));
    float height=96+9*(w.r-.66)+9*(t.r-.66)+3*(body.g-.48);
    float y=p.y-height;
    // Raised bubbles near the lifting condensation level cast shadows
    // onto younger, flatter lobes drifting below the main bank.
    y-=6*front*smoothstep(-.1,.23,body.g+billow.r-1.09);
    float skirt=MarineCell(v,float2(6,215),float2(128,146));
    float crest=(12+39*saturate(mass*1.4)+28*(body.r-.66)+13*(body.g-.48))*crestScale;
    float edge=mass*83+41*(body.r-.66)+13*(body.g-.48)+9*(billow.g-.48);
    float depth=min(min(edge-abs(y-crest*.32)*.33+2,crest-y),y+7*(billow.g-.48)+7*(body.g-.48)+3*(billow.b-.48));
    depth+=13*(billow.r-.66)+6*(billow.b-.48);
    if(detail>6.5)
    {
        float4 erosion=MarineNoise((p+3*(billow.gba-.48))/64+.36-phase*float3(6,3,2));
        depth+=11*(erosion.r-.66)+4*(erosion.g-.48);
        if(detail>7.5)
        {
            // Vary thickness along the bands without changing the ocean tile period.
            float lift=smoothstep(.36,.67,w.b*.58+t.g*.42);
            depth+=smoothstep(0,21,y)*(lift-.5)*11;
            depth+=(erosion.b-.48)*3.6-(1-front)*smoothstep(.50,.72,t.b)*5;
        }
    }
    float thin=smoothstep(-.035,.19,.12*skirt+1.8*(body.r-.66)+.6*(billow.r-.66)+.19*(billow.g-.48)+coverage-.63);
    float veil=thin*(1-smoothstep(0,6,abs(y-6)))*.26*saturate(4*skirt);
    float shelf=MarineCell(v,float2(9,189),float2(88,38));
    shelf=max(shelf,MarineCell(v,float2(-51,309),float2(134,58)));
    shelf=max(shelf,MarineCell(v,float2(204,365),float2(134,142)));
    float low=p.y-84+4*(billow.g-.48)+9*(body.r-.66);
    float fringe=shelf*.8+(t.r-.66)+.55*(body.g-.48)+(coverage-.58)*1.6;
    float d=min(min(low,5+12*fringe-low),fringe*24)+9*(billow.r-.67)+3*(billow.b-.48);
    if(detail>7.5)d+=(body.b-.48)*4.6-1.8*smoothstep(.48,.76,t.b);
    return max(max(veil,.79*smoothstep(-2,3,d)),smoothstep(-1.8,4,depth))*saturate(coverage*7);
}

float MarineShape(float3 p,float coverage,float detail)
{
    return MarineShape(p,coverage,detail,1,0);
}
#endif
