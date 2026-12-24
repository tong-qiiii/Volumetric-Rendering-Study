Shader "CloudLab/Calibration"
{
    Properties { _Probe ("Probe", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _Probe;
            struct V { float4 pos:SV_POSITION; float3 p:TEXCOORD0; float3 n:TEXCOORD1; };
            V vert(float3 positionOS:POSITION, float3 normalOS:NORMAL)
            {
                V o;
                o.pos = TransformObjectToHClip(positionOS);
                o.p = TransformObjectToWorld(positionOS);
                o.n = TransformObjectToWorldNormal(normalOS);
                return o;
            }
            float4 frag(V i):SV_Target
            {
                if (_Probe > .5)
                {
                    float y = i.p.y;
                    float bands = step(.77,frac(y*.2+.38));
                    float3 color = lerp(float3(1.8,.48,.042),float3(.025,.033,.04),bands);
                    if(abs(y)<.65 || abs(y)>22.5) color=2;
                    return float4(color*(.55+.45*dot(i.n,normalize(float3(-1,1,-.7)))),1);
                }
                // Back-plane scale is projected to the middle of the sample.
                float2 p = (i.p.xy-float2(0,2))*(108.0/158.0);
                float2 cell = abs(frac(p/10+.5)-.5)*10;
                float grid = 1-smoothstep(.01,.13,min(cell.x,cell.y));
                float tick = 1-smoothstep(.04,.18,max(cell.x,cell.y));
                float3 bg = lerp(float3(.013,.027,.049),float3(.043,.075,.114),
                                 saturate(1-length(p/float2(76,52))));
                return float4(bg + float3(.035,.057,.077)*(.16*grid+.7*tick),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Unlit/DepthOnly"
        UsePass "Universal Render Pipeline/Unlit/DepthNormalsOnly"
    }
}
