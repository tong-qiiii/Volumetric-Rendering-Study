Shader "Hidden/CloudStudy/Rain"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite Off ZTest LEqual Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../../Shaders/CloudPrecipitation.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Rain;  // seconds, amount, lightning energy, unused
                float4 _RainRect;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float opacity : TEXCOORD1;
            };

            float4 DropSeed(uint id)
            {
                uint4 x = id * 4u + uint4(1u, 2u, 3u, 4u);
                x = (x ^ (x >> 16)) * 0x7feb352du;
                x = (x ^ (x >> 15)) * 0x846ca68bu;
                return (x >> 8) * (1.0 / 16777216.0);
            }

            Varyings Vert(uint vertex : SV_VertexID)
            {
                static const float2 corners[6] = {
                    float2(-1,-1), float2(1,-1), float2(1,1),
                    float2(-1,-1), float2(1,1), float2(-1,1)
                };
                uint id = vertex / 6;
                float4 seed = DropSeed(id);
                float3 eye = GetCameraPositionWS();
                float speed = lerp(6.4, 10.0, seed.w);
                float3 velocity = float3(1.05 + 1.20 * seed.z, -speed, .32 + .8 * seed.x);

                // Three overlapping volumes give fine distant rain and occasional
                // larger foreground drops. Wrap only outside the visible sphere.
                float span = (id & 7u) == 0u ? 12.0 : (id & 7u) < 4u ? 24.0 : 44.0;
                float3 delta = (frac(seed.xyz + (velocity * _Rain.x - eye) / span) - .5) * span;
                float d = length(delta);
                float fade = smoothstep(1.4, 3.1, d) * (1 - smoothstep(.37, .5, d / span));

                // Extrude along the trajectory, then widen across the sightline.
                // A pixel-sized soft edge keeps subpixel rain stable at a distance.
                float3 across = cross(delta, velocity);
                across *= rsqrt(max(1e-6, dot(across, across)));
                float3 center = eye + delta;
                fade *= RainBelow(RainColumn(center,_RainRect),center.y);
                float pixel = 2 * abs(TransformWorldToView(center).z) /
                    (_ScaledScreenParams.y * abs(UNITY_MATRIX_P._m11));
                float radius = .001 + .0016 * seed.w + .78 * pixel;
                // Bound the closest streaks by angular size, independent of
                // resolution. A quick shutter keeps each moving drop distinct.
                float exposure = min(lerp(.004,.009,seed.y), .015 * d / speed);
                Varyings o;
                o.uv = corners[vertex % 6];
                float3 p = center + velocity * (o.uv.y * exposure) + across * (o.uv.x * radius);
                o.positionCS = TransformWorldToHClip(p);
                o.opacity = fade * (.105 + .225 * seed.w) * (.68 + .32 * _Rain.y) / (1 + .084 * d);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float edge = saturate(1 - abs(i.uv.x));
                float tail = saturate(1 - i.uv.y * i.uv.y);
                float3 color = float3(.37, .50, .65) + _Rain.z * float3(.66, .84, 1.18);
                return half4(color, i.opacity * edge * tail);
            }
            ENDHLSL
        }
    }
}
