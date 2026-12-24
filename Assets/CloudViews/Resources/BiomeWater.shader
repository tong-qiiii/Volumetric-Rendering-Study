Shader "CloudStudy/BiomeWater"
{
    Properties
    {
        [HideInInspector] _WaterNoise ("Wave detail", 3D) = "" {}
        [HideInInspector] _WaterClouds ("Cloud density", 3D) = "" {}
        [HideInInspector] _SkyViewTex ("Sky view", 2D) = "black" {}
        [HideInInspector] _Horizon ("Horizon", Color) = (.8,.91,1,1)
        [HideInInspector] _Zenith ("Zenith", Color) = (.08,.36,.76,1)
        [HideInInspector] _SunColor ("Sun", Color) = (5,4.8,4.4,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        Cull Back ZWrite On ZTest LEqual
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _WaterGrid, _WaterStyle, _WaterWind;
            float4 _Horizon, _Zenith, _SunColor, _SunDirection;
            float _WaterPhase, _WaterEnvelope, _SkyViewBlend;
        CBUFFER_END

        // All passes project the same terrain triangles onto y=0. The final
        // strip of ocean reaches the horizon beyond the camera's far plane.
        float4 WaterPosition(float3 p,out float3 world)
        {
            // Extend the two axes independently. Scaling both coordinates
            // folds the corner cells of the non-uniform terrain grid.
            p.xz*=lerp(1.0.xx,_WaterGrid.zz,step(_WaterGrid.xy,abs(p.xz)));
            world=TransformObjectToWorld(p);
            world.y=0;
            float4 pos=TransformWorldToHClip(world);
            #if UNITY_REVERSED_Z
                // Keep fully distant triangles in front of the skybox even
                // when all three vertices lie behind the far clip plane.
                pos.z=max(pos.z,pos.w*8e-6);
            #else
                pos.z=min(pos.z,pos.w*.999992);
            #endif
            return pos;
        }
        float4 DepthVertex(float3 p:POSITION):SV_POSITION
        {
            float3 world;
            return WaterPosition(p,world);
        }
        ENDHLSL

        Pass
        {
            Name "Water"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex WaterVertex
            #pragma fragment WaterFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #define SKY_BLEND_IN_MATERIAL
            #include "../../Shaders/AerialPerspective.hlsl"
            #include "../../Shaders/CloudLocalWindow.hlsl"
            TEXTURE3D(_WaterNoise);
            SAMPLER(sampler_WaterNoise);
            TEXTURE3D(_WaterClouds);
            SAMPLER(sampler_WaterClouds);
            float4x4 _CloudShadowWorldToLocal;
            float _CloudShadowEnabled;

            // Low-frequency shadows and reflected cloud cover are evaluated
            // per vertex. Clip the two rays to the actual editable volume.
            float CloudCover(float3 origin,float3 direction)
            {
                if(_CloudShadowEnabled<.5 || direction.y<=0)return 0;
                float3 p=mul(_CloudShadowWorldToLocal,float4(origin,1)).xyz+.5;
                float3 d=mul((float3x3)_CloudShadowWorldToLocal,direction);
                float3 inv=(step(0,d)*2-1)/max(abs(d),1e-7);
                float3 a=-p*inv,b=(1-p)*inv;
                float3 lo=min(a,b),hi=max(a,b);
                float enter=max(0,max(lo.x,max(lo.y,lo.z)));
                float leave=min(hi.x,min(hi.y,hi.z));
                if(leave<=enter)return 0;
                float ds=(leave-enter)/20;
                float tau=0;
                [loop] for(int j=0;j<20;j++)
                {
                    float3 uv=p+d*(enter+(j+.5)*ds);
                    float2 layers=SAMPLE_TEXTURE3D_LOD(_WaterClouds,sampler_WaterClouds,uv,0).rb;
                    float density=_WaterEnvelope>.5?.054*smoothstep(.09,.65,max(layers.x,layers.y)):layers.x;
                    float fade=CloudLocalWeight(origin.xz+direction.xz*(enter+(j+.5)*ds));
                    tau+=density*ds*fade*fade;
                    if(tau>5)break;
                }
                return 1-exp(-tau);
            }
            struct Varyings
            {
                float4 clip:SV_POSITION;
                float3 sea:TEXCOORD0;
                float2 cover:TEXCOORD1;
            };
            Varyings WaterVertex(float3 p:POSITION)
            {
                Varyings o;
                float3 world;
                o.clip=WaterPosition(p,world);
                o.sea=float3(world.xz,-p.y);
                float3 ray=normalize(world-GetCameraPositionWS());
                o.cover=float2(CloudCover(world,_SunDirection.xyz),CloudCover(world,reflect(ray,float3(0,1,0))));
                return o;
            }
            float3 Sky(float3 ray)
            {
                return AerialSkyRadiance(ray,_Horizon.rgb,_Zenith.rgb,_SunDirection.xyz,_SunColor.rgb);
            }

            // Each noise scroll and swell travels an integer number of periods
            // over the 120 s world clock. Fade subpixel ripples at grazing angles.
            float3 Waves(float2 xz,out float grain)
            {
                float2 wind=_WaterWind.xy,across=float2(-wind.y,wind.x);
                float2 p=float2(dot(xz,wind),dot(xz,across))+_WaterStyle.xy*279;
                float footprint=max(length(ddx(p)),length(ddy(p)));
                float t=_WaterPhase;
                float3 a=SAMPLE_TEXTURE3D_LOD(_WaterNoise,sampler_WaterNoise,
                    float3(p*float2(.0061,.0039),.37)+float3(-2,0,1)*t,0).gba-.48;
                float3 b=SAMPLE_TEXTURE3D_LOD(_WaterNoise,sampler_WaterNoise,
                    float3(p*float2(.029,.017),.61)+float3(-6,1,-2)*t,0).gba-.48;
                float3 c=SAMPLE_TEXTURE3D_LOD(_WaterNoise,sampler_WaterNoise,
                    float3(p*float2(.139,.072),.11)+float3(-13,-3,3)*t,0).gba-.48;
                float swell=sin(dot(p,float2(.37,.085))+a.z*3.2+a.y*4.1-32*TWO_PI*t);
                float secondary=sin(dot(p,float2(.23,-.17))+a.x*4.7-27*TWO_PI*t);
                float2 slope=(.16*a.xy+float2(.017,.008)*swell+float2(.013,-.015)*secondary)
                    *(1-smoothstep(2,14,footprint));
                slope+=.17*b.xy*(1-smoothstep(.43,3.2,footprint));
                slope+=.155*c.xy*(1-smoothstep(.08,.75,footprint));
                slope*=_WaterWind.z;
                grain=a.z+b.z*.65+c.z*.33;
                float2 n=slope.x*wind+slope.y*across;
                return normalize(float3(n.x,1,n.y));
            }
            half4 WaterFragment(Varyings i):SV_Target
            {
                float2 xz=i.sea.xy;
                float3 toEye=GetCameraPositionWS()-float3(xz.x,0,xz.y);
                float range=length(toEye);
                float3 view=toEye/max(.001,range);
                float grain;
                float3 normal=Waves(xz,grain);
                float island=_WaterStyle.z,river=_WaterStyle.w;
                float depth=max(0,i.sea.z)*(1+.28*grain);
                float3 sun=_SunDirection.xyz;
                float3 light=GetMainLight().color*smoothstep(-.01,.08,sun.y);
                float visibility=1-.76*i.cover.x;
                float3 irradiance=.08+.19*_Horizon.rgb+light*visibility*(.21+.25*saturate(sun.y));

                // Effective optical depth from the seabed. Red vanishes first
                // in the lagoon, leaving a band of turquoise around each island.
                float3 deep=lerp(float3(.005,.052,.129),float3(.004,.088,.155),island);
                float3 shelf=lerp(float3(.014,.23,.28),float3(.008,.46,.412),island);
                float3 sand=lerp(float3(.102,.414,.429),float3(.28,.66,.50),island);
                float3 body=lerp(deep,shelf,exp2(-depth*.068));
                body=lerp(body,sand,exp2(-depth*.32));
                float3 stream=lerp(float3(.012,.082,.061),float3(.104,.22,.104),exp2(-depth*.79));
                body=lerp(body,stream,river);
                float crest=sin(depth*3.8+grain*5-24*TWO_PI*_WaterPhase);
                float foam=(1-smoothstep(.08,1.45,depth+.75*grain))*(.62+.35*crest)*(1-river);
                body=lerp(body,float3(.83,.93,.91),foam);
                body*=irradiance*(1+.19*grain+1.14*max(-.2,dot(normal,sun)));

                float3 reflected=reflect(-view,normal);
                reflected.y=abs(reflected.y);
                float3 sky=Sky(reflected);
                sky=lerp(sky,_Horizon.rgb*(.71+.25*visibility),.69*i.cover.y);
                float fresnel=.031+.92*pow(1-saturate(dot(view,normal)),5);
                float3 color=lerp(body,sky,fresnel*(1-.51*river));
                float glint=saturate(dot(reflected,sun));
                color+=light*visibility*(.079*pow(glint,82)+1.95*pow(glint,1350));
                float haze=_CloudLocalWindow.w>0?smoothstep(340,1180,range):smoothstep(770,4800,range);
                color=lerp(color,Sky(-view),haze);
                return half4(max(color,0),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment WaterNormal
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 WaterNormal():SV_Target
            {
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct=PackNormalOctQuadEncode(float3(0,1,0));
                    return half4(PackFloat2To888(saturate(oct*.5+.5)),0);
                #else
                    return half4(0,1,0,0);
                #endif
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment WaterDepth
            half4 WaterDepth():SV_Target {return 0;}
            ENDHLSL
        }
    }
}
