Shader "Hidden/CloudStudy/AerialPerspectiveComposite"
{
    Properties
    {
        [HideInInspector] _SkyViewTex ("Sky view", 2D) = "black" {}
        [HideInInspector] _SkyViewBlend ("Sky mix", Float) = 0
        [HideInInspector] _AerialHorizon ("Horizon", Color) = (0.72,0.38,0.22,1)
        [HideInInspector] _AerialZenith ("Zenith", Color) = (0.16,0.18,0.38,1)
        [HideInInspector] _AerialSunColor ("Sun", Color) = (2.5,1.3,0.55,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "AerialPerspective.hlsl"
            float _AerialDensity, _AerialStart, _AerialScaleHeight;
            float4 _AerialExtinctionRGB, _AerialHorizon, _AerialZenith, _AerialSunDirection, _AerialSunColor;
            half4 Frag(Varyings input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv);
                float depth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    if (depth <= 1e-6) return color;
                #else
                    if (depth >= 0.999999) return color;
                    depth = lerp(UNITY_NEAR_CLIP_VALUE,1.0,depth);
                #endif
                float3 world = ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP);
                float3 offset = world-GetCameraPositionWS();
                float distance = length(offset);
                float3 direction = offset/max(distance,1e-5);
                color.rgb = ApplyAerialPerspective(color.rgb,1.0,distance,direction,GetCameraPositionWS().y,
                    _AerialDensity,_AerialExtinctionRGB.rgb,_AerialStart,_AerialScaleHeight,
                    _AerialHorizon.rgb,_AerialZenith.rgb,_AerialSunDirection.xyz,_AerialSunColor.rgb);
                return color;
            }
            ENDHLSL
        }
    }
}
