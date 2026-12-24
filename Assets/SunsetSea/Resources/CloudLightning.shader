Shader "Hidden/CloudStudy/Lightning"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+15" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest LEqual
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Energy;
            CBUFFER_END
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float2 band : TEXCOORD0;
            };
            Varyings Vert(float3 center:POSITION,float3 tangent:NORMAL,float2 band:TEXCOORD0)
            {
                Varyings o;
                float3 across=cross(tangent,center-GetCameraPositionWS());
                across*=rsqrt(max(.000001,dot(across,across)));
                // World-space core with a minimum width for distant filaments.
                float z=abs(TransformWorldToView(center).z);
                float pixel=2*z/(_ScaledScreenParams.y*abs(UNITY_MATRIX_P._m11));
                float radius=(.55+.88*sqrt(band.y))*max(.76,3.7*pixel);
                o.clip=TransformWorldToHClip(center+across*(band.x*radius));
                o.band=band;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float x=abs(i.band.x);
                float core=1-smoothstep(.015,.18,x);
                float halo=exp2(-x*6.4)*(1-x);
                float3 emission=core*float3(3.9,4.8,5.8)+halo*float3(.43,.60,1.45);
                return half4(emission*i.band.y*_Energy,0);
            }
            ENDHLSL
        }
    }
}
