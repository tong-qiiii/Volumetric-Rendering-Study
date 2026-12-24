Shader "CloudStudy/Meadow"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Shaders/CloudSunVisibility.hlsl"
            #include "../Shaders/AerialPerspective.hlsl"
            float4 _RegionalHorizon,_RegionalZenith,_RegionalSun;
            TEXTURE3D(_MeadowDetail);
            SAMPLER(sampler_MeadowDetail);
            struct Varyings
            {
                float4 clip:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                half4 tint:COLOR;
            };
            Varyings vert(float4 vertex:POSITION, float3 normal:NORMAL,half4 color:COLOR)
            {
                Varyings o;
                o.world=TransformObjectToWorld(vertex.xyz);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(normal);
                o.tint=color;
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                Light sun=GetMainLight();
                half3 n=normalize(i.normal);
                float vis=CloudSunVisibility(i.world,sun.direction);
                half3 albedo=i.tint.rgb;
                // Bind separately from cloud shadows. Static world coordinates
                // keep rock and meadow detail fixed while the clouds move.
                [branch] if(i.tint.a<.15)
                {
                    float3 p=i.world;
                    float stone=1-smoothstep(.40,.86,n.y);
                    float3 bands=SAMPLE_TEXTURE3D_LOD(_MeadowDetail,sampler_MeadowDetail,
                        p*float3(.014,.023,.014),0).gba-.48;
                    float3 grit=SAMPLE_TEXTURE3D_LOD(_MeadowDetail,sampler_MeadowDetail,
                        p.zxy*.062+bands*.027,0).gba-.48;
                    float grain=dot(bands,float3(.29,.38,.16))+dot(grit,float3(.24,.12,.09));
                    float stratum=sin(p.y*.91+bands.x*3+grit.x*.67);
                    // Ground alpha 0..1/8 fades rough grass and stone into
                    // smooth dunes, shoreline sand and snow across triangles.
                    float detail=lerp(.64,.21,saturate(i.tint.a*8));
                    albedo*=max(.52,1+detail*(grain+stone*(.10*stratum+.32*grit.y)));
                    n=normalize(n+detail*(bands*.65+grit*.58)*lerp(.27,.83,stone));
                }
                float d=saturate(.2+.8*dot(n,sun.direction));
                float3 light=max(.026,SampleSH(n))+.8*sun.color*d*lerp(.19,1,vis);
                float3 color=light*albedo;
                [branch] if(_CloudLocalWindow.w>0)
                {
                    float3 view=i.world-GetCameraPositionWS();
                    float distance=length(view);
                    float3 air=AerialSkyRadiance(view/max(.01,distance),_RegionalHorizon.rgb,
                        _RegionalZenith.rgb,sun.direction,_RegionalSun.rgb);
                    color=lerp(color,air,smoothstep(340,1180,distance));
                }
                return half4(color,1);
            }
            ENDHLSL
        }
        // The PC renderer with SSAO requests a depth/normal prepass. The
        // two-sided grass and foliage must occlude clouds in that pass too.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct V { float4 position:SV_POSITION; half3 n:TEXCOORD0; };
            V vert(float4 p:POSITION,float3 n:NORMAL)
            {
                V o;
                o.position=TransformObjectToHClip(p.xyz);
                o.n=TransformObjectToWorldNormal(n);
                return o;
            }
            half4 frag(V i):SV_Target {return half4(normalize(i.n),0);}
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask 0
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 vert(float4 p:POSITION):SV_POSITION {return TransformObjectToHClip(p.xyz);}
            half4 frag():SV_Target {return 0;}
            ENDHLSL
        }
    }
}
