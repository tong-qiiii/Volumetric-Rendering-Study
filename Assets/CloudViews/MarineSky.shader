Shader "CloudStudy/Marine Sky"
{
    Properties
    {
        [NoScaleOffset] _NubisNoiseTex("Perlin-Worley",3D)="white"{}
        [HideInInspector] _LightField("Scattered sunlight",3D)="black"{}
        [HideInInspector] _HybridField("Coarse indirect sunlight",3D)="black"{}
        _Density("Extinction",Range(0,.25))=.068
        _Coverage("Cloud coverage",Range(0,1))=.58
        _MarineWind("Wind speed (m/s)",Range(0,5))=.48
        _ViewSteps("View samples",Range(32,256))=112
        _LightSteps("Sun samples",Range(2,16))=8
        _AmbientStrength("Ambient",Range(0,1))=.22
        _SkyFillStrength("Sky",Range(0,1))=.65
        [HideInInspector] _MieDiameter("Droplet diameter",Float)=10
        [HideInInspector] _MSContribution("Scattering scale",Float)=.45
        [HideInInspector] _MSExtinction("Extinction scale",Float)=.60
        [HideInInspector] _MSPhase("Phase retention",Float)=.45
        _HybridStyle("Hybrid indirect light bias", Range(0,1))=0.5
        [Enum(CloudLightingModel)] _CloudLightingMode("Scattering",Float)=4
        _CloudSculpt("Detail",Float)=7
        _RefineView("Integration",Float)=2
        [HideInInspector] _SkySteps("Sky samples",Float)=3
        [HideInInspector] _LightExtinction("Solar extinction",Float)=1
        [HideInInspector] _ScatteringAlbedo("Albedo",Float)=1
        [HideInInspector] _NubisShape("Transport",Float)=1
        [HideInInspector] _FieldReady("Field ready",Float)=0
        [HideInInspector] _ShowcaseFast("Showcase sampling",Float)=0
        [HideInInspector] _BeamReady("Shafts",Float)=0
        [HideInInspector] _RidgeReady("Ridges",Float)=0
        [HideInInspector] _BeamStrength("Shaft strength",Float)=0
        [HideInInspector] _SkyViewBlend("Sky radiance",Float)=0
        [HideInInspector] _SkyViewTex("Sky lookup",2D)="black"{}
        [HideInInspector] _SkyFillColor("Skylight",Color)=(.55,.66,.9,1)
        [HideInInspector] _MarineTime("Elapsed time",Float)=0
        [HideInInspector] _MarinePhase("Time of day",Float)=0
        [HideInInspector] _WaterShadows("Water shadows",Float)=1
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Front ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #pragma multi_compile_local_fragment _ CLOUD_MARINE_RESEARCH
            #define CLOUD_OCEAN
            #if !defined(CLOUD_MARINE_RESEARCH)
                #define MARINE_SHOW
            #endif
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE3D(_NubisNoiseTex);
            SAMPLER(sampler_NubisNoiseTex);
            TEXTURE3D(_LightField);
            SAMPLER(sampler_LightField);
            TEXTURE3D(_HybridField);
            #include "MarineDensity.hlsl"
            #include "../Shaders/CloudScattering.hlsl"
            #include "../Shaders/SkyView.hlsl"
            float _Density,_Coverage,_MarineWind,_MarineTime,_MarinePhase,_WaterShadows;
            float _HybridStyle,_ViewSteps,_LightSteps,_CloudLightingMode,_CloudSculpt,_RefineView;
            float _AmbientStrength,_SkyFillStrength,_FieldReady,_ShowcaseFast;
            float _LightExtinction,_ScatteringAlbedo,_SkySteps,_MieDiameter;
            float _MSContribution,_MSExtinction,_MSPhase,_NubisShape;
            float4 _SkyFillColor;
            static const float _CumulusMode=1, _StepSize=.1, _CloudBounce=.4;
            static const float4 _FogColor=1;
            struct V {float4 clip:SV_POSITION;float3 ray:TEXCOORD0;};
            V vert(float4 pos:POSITION)
            {
                V o;
                o.ray=TransformObjectToWorld(pos.xyz)-GetCameraPositionWS();
                o.clip=TransformObjectToHClip(pos.xyz);
                return o;
            }

            // A horizontal slab removes the visible sides of the local transport box.
            bool IntersectVolume(float3 p,float3 dir,out float start,out float end)
            {
                start=0;
                end=min(500,(dir.y>0 ? 214-p.y : p.y-70)/max(.0001,abs(dir.y)));
                return end>0;
            }
            float4 Field(float3 p)
            {
                return SAMPLE_TEXTURE3D_LOD(_LightField,sampler_LightField,
                    (p-float3(0,142,0))/float3(1536,144,1536)+.5,0);
            }

            float SampleDensity(float3 p,float3 wind,bool full)
            {
                // The research path uses the same density for the view, sunlight,
                // and sky.
                #ifndef MARINE_SHOW
                return Field(p).r;
                #else
                float value=0;
                if(!full && _FieldReady>.5) value=Field(p).r;
                else value=_Density*MarineShape(p,_Coverage,full ? _CloudSculpt : 6);
                return value;
                #endif
            }

            float SunDepth(float3 p,float3 dir,int n)
            {
                float a,b;
                IntersectVolume(p,dir,a,b);
                float tau=0;
                [loop] for(int k=0;k<n;k++)
                {
                    float s=b*k*k/(n*n);
                    float dt=b*(2*k+1)/(n*n);
                    tau+=dt*SampleDensity(p+dir*(s+.5*dt),0,false);
                    if(tau>10)break;
                }
                return tau;
            }
            float3 ClearSky(float3 dir,float3 sun,float3 rgb)
            {
                float h=saturate(dir.y);
                float mu=saturate(dot(dir,sun));
                float3 sky=lerp(float3(.0003,.117,.524),float3(.425,.471,.617),exp(-8.5*h));
                sky+=float3(.001,.097,.159)*exp(-5*abs(h-.28));
                sky+=float3(.098,.095,.085)*pow(mu,5);
                if(_MarinePhase>.5)
                {
                    float3 zenith=_MarinePhase<1.5 ? float3(.064,.109,.235) : float3(.025,.032,.089);
                    float3 horizon=_MarinePhase<1.5 ? float3(.92,.44,.20) : float3(.35,.205,.225);
                    sky=lerp(zenith,horizon,exp(-5*h));
                }
                float3 atmosphere=SunsetSkyRadiance(dir,sun,sky);
                sky=lerp(sky,atmosphere,.075);
                return sky+rgb*(.018*pow(mu,24)+.065*pow(mu,450)+2*smoothstep(.99986,.99998,mu));
            }

            #ifdef MARINE_SHOW
            float MarineViewDensity(float3 p,float t,out float detail,out float erosion,out float4 field,bool thick)
            {
                detail=1-smoothstep(550,1950,t);
                field=0;
                erosion=0;
                if(_FieldReady>.5)field=Field(p);
                float sigma=field.r;
                if(_FieldReady<.5 || (!thick && t<1300 && sigma>0))sigma=SampleDensity(p,0,true);
                if(sigma<.0003)return 0;
                if(_CloudSculpt>6.5 && detail>0)
                {
                    float4 f=MarineNoise(p/53.8+.28);
                    float4 b=MarineNoise((p+f.gba*1.8)/18.3+.13);
                    erosion=dot(f.rgb-float3(.67,.48,.48),float3(1.78,.59,.29))
                           +dot(b.rgb-float3(.67,.48,.48),float3(1.1,.38,.28));
                    sigma=max(0,sigma+_Density*detail*erosion*saturate(sigma*120));
                }
                return sigma;
            }
            float3 MarineSource(float3 p,float3 rgb,float3 sun,float lighting,float tau,
                bool cached,float detail,float erosion,float sigma)
            {
                float3 skyTint=_MarinePhase<.5 ? float3(.76,.84,1.11) :
                    (_MarinePhase<1.5 ? float3(.69,.65,.89) : float3(.33,.31,.65));
                float skyVis=exp(-.68*tau);
                float3 ambient=skyTint*(_AmbientStrength+_SkyFillStrength*(.055+.72*skyVis));
                float3 source=ambient+rgb*lighting;
                // Cooler, denser layer close to the condensation level.
                float base=smoothstep(83,109,p.y);
                source*=lerp(float3(.77,.83,.94),float3(1.18,1.15,1.06),base);
                if(cached && detail>0)
                {
                    // Short-range transmission restores relief lost at voxel scale.
                    float front=Field(p+sun*5).r;
                    float contrast=clamp((sigma-front)/max(.001,_Density),-.6,.6);
                    float relief=contrast*.87-erosion*.82;
                    float edgeDetail=Field(p+sun*2.7).r;
                    float shell=1-saturate(edgeDetail/max(.001,_Density));
                    relief+=.24*shell;
                    float exposed=Field(p+sun*11).r;
                    relief+=.39-.76*saturate(exposed/max(.001,_Density));
                    source*=exp2(detail*relief);
                }
                return source;
            }
            #endif

            #include "../Shaders/CloudRaymarch.hlsl"

            float3 SkyClouds(float3 ro,float3 dir,float3 sun,float3 rgb,float2 pixel,bool water)
            {
                float3 sky=ClearSky(dir,sun,rgb);
                if(dir.y<.007 || _Coverage<=0 || _Density<=0)return sky;
                float start=max(0,(77-ro.y)/dir.y);
                float end=min((194-ro.y)/dir.y,12450);
                if(end<=start)return sky;
                float4 result=MarchCloud(ro,dir,ro,dir,start,end,pixel,water);
                float opacity=result.a;
                float3 cloud=result.rgb;
                #ifdef MARINE_SHOW
                cloud=opacity*(1-exp(-1.24*cloud*float3(1.18,1.055,.91)/max(opacity,.0001)));
                #endif
                return lerp(sky,cloud+(1-opacity)*sky,smoothstep(.007,.02,dir.y));
            }

            float2 WaveSlope(float2 x,float time)
            {
                float2 a=MarineNoise(float3(x*float2(.055,.091)+float2(.018,.012)*time,.26+.013*time)).gb;
                float2 b=MarineNoise(float3(x*float2(.127,.179)-float2(.024,.025)*time,.71-.025*time)).gb;
                float2 c=MarineNoise(float3(x*float2(.261,.343)+float2(.033,.04)*time,.13+.04*time)).gb;
                float2 swell=float2(sin(dot(x,float2(1.47,2.70))+time*1.1),
                    cos(dot(x,float2(-.91,3.77))+time*1.95));
                return (a-.48)*.145+(b-.48)*.112+(c-.48)*.11+.018*swell;
            }
            float4 frag(V i):SV_Target
            {
                Light light=GetMainLight();
                float3 sun=light.direction;
                float3 ray=normalize(i.ray);
                float3 origin=GetCameraPositionWS();
                float3 wind=float3(1,0,.28)*_MarineTime*_MarineWind;
                bool water=ray.y<0;
                float distanceToSea=max(0,origin.y)/max(.00001,-ray.y);
                float3 hit=origin+ray*distanceToSea;
                float2 slope=0;
                if(water)
                {
                    #ifdef MARINE_SHOW
                    // Distant water has fully converged to flat horizon sky.
                    [branch] if(_ShowcaseFast>.5 && distanceToSea>=680)
                        return float4(ClearSky(float3(ray.x,0,ray.z),sun,light.color)*.83,1);
                    if(_ShowcaseFast<.5 || distanceToSea<105)
                    #endif
                    slope=.56*WaveSlope(hit.xz,_MarineTime)*(1-smoothstep(15,105,distanceToSea));
                    ray=reflect(ray,normalize(float3(slope.x,1,slope.y)));
                    ray.y=abs(ray.y);
                    origin=hit;
                }
                float3 color=SkyClouds(origin-wind,ray,sun,light.color,i.clip.xy,water);
                if(water)
                {
                    float h=saturate(ray.y);
                    float fresnel=.04+.93*pow(1-h,6);
                    float shade=1;
                    if(_WaterShadows>.5 && sun.y>.02)
                    {
                        #ifdef MARINE_SHOW
                        shade=.45+.55*exp(-SunDepth(hit-wind,sun,8));
                        #else
                        // Skip the clear air below the cloud slab.
                        float3 start=hit-wind+sun*(70/sun.y);
                        shade=.45+.55*exp(-CloudOpticalDepth(start,sun,0,8,500));
                        #endif
                    }
                    float3 sea=float3(.009,.157,.171)*(.34+shade*light.color*.32);
                    float rough=smoothstep(16,68,distanceToSea);
                    float3 reflected=lerp(color,ClearSky(float3(ray.x,0,ray.z),sun,light.color),.5+.43*rough)*.85;
                    color=lerp(sea,reflected,fresnel)*(.964+1.83*slope.y);
                    // A wide sun glint and finer unresolved wavelets.
                    float glint=pow(saturate(dot(ray.xz,sun.xz/max(.0001,length(sun.xz)))),3);
                    color+=light.color*float3(.125,.082,.052)*glint*(1-rough);
                    color+=.045*light.color*pow(saturate(dot(ray,sun)),128);
                    color=lerp(color,ClearSky(float3(ray.x,0,ray.z),sun,light.color)*.83,smoothstep(130,680,distanceToSea));
                }
                #ifndef MARINE_SHOW
                // The ocean camera has no post-process pass. Apply the lab's
                // display curve once to the entire HDR scene for every method.
                color=max(0,color);
                color=color/(1+color);
                #endif
                return float4(color,1);
            }
            ENDHLSL
        }
    }
}
