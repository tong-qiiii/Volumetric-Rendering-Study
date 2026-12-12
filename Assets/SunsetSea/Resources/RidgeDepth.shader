Shader "Hidden/CloudStudy/RidgeDepth"
{
    SubShader
    {
        Pass
        {
            // Positive depth points towards the sun. Keep the sun-facing
            // intersection, including backfaces of open or irregular meshes.
            Cull Off ZTest Always ZWrite Off
            Blend One One
            BlendOp Max
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4x4 _WorldToRidge;
            struct Varyings { float4 position : SV_POSITION; float depth : TEXCOORD0; };
            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                float3 uvw=mul(_WorldToRidge,float4(TransformObjectToWorld(positionOS),1)).xyz;
                float2 clip=uvw.xy*2-1;
                #if UNITY_UV_STARTS_AT_TOP
                clip.y=-clip.y;
                #endif
                o.position=float4(clip,.5,1);
                o.depth=uvw.z;
                return o;
            }
            float Frag(Varyings i) : SV_Target { return i.depth; }
            ENDHLSL
        }
    }
}
