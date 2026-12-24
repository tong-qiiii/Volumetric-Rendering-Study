Shader "Hidden/CloudStudy/RainVeil"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite Off ZTest Always Cull Off
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../../Shaders/CloudPrecipitation.hlsl"
            TEXTURE3D(_NubisNoiseTex);
            SAMPLER(sampler_NubisNoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Weather; // time, amount, sky brightness, top of storm bounds
                float4 _Strike;  // source, energy
                float3 _Contact;
                float4 _RainRect;
            CBUFFER_END

            float4 Vert(uint id:SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(id);
            }

            // Resolve broad, wind-sheared pockets in world space. At this
            // distance individual drops only contribute to optical depth.
            float RainMist(float3 p, float fall)
            {
                float3 q=p-float3(1.65,-5.8,.72)*_Weather.x;
                q.xz+=q.y*float2(.20,.08);
                float3 n=SAMPLE_TEXTURE3D_LOD(_NubisNoiseTex,sampler_NubisNoiseTex,
                    q*float3(.007,.0028,.0035),0).rgb;
                float core=smoothstep(.60,.785,n.r+dot(n.gb-.48,float2(.22,.11)));
                // Tenuous fringes dissipate on the way down. Keep the
                // stronger cores visible all the way to the terrain.
                float fringe=1-smoothstep(6,46,fall);
                return lerp(.035+.16*fringe,1,core*core);
            }

            half4 Frag(float4 pixel:SV_POSITION) : SV_Target
            {
                float2 uv=GetNormalizedScreenSpaceUV(pixel);
                float3 eye=GetCameraPositionWS();
                float3 dir=normalize(ComputeWorldSpacePosition(uv,UNITY_RAW_FAR_CLIP_VALUE,UNITY_MATRIX_I_VP)-eye);
                float dist=LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams)/max(.05,dot(dir,-UNITY_MATRIX_V[2].xyz));

                // Integrate only below cloudy columns up to opaque geometry.
                // Approximate view extinction through the parent cloud so a
                // high observer cannot see rain through a solid cloud deck.
                float a=0;
                float3 color=0;
                [branch] if (_Weather.y>0)
                {
                    float2 inv=rcp(lerp(-1,1,step(0,dir.xz))*max(abs(dir.xz),.0001));
                    float2 t0=(_RainRect.xy-eye.xz)*inv;
                    float2 t1=t0+inv/_RainRect.zw;
                    float2 lo=min(t0,t1),hi=max(t0,t1);
                    float start=max(0,max(lo.x,lo.y));
                    float end=min(min(hi.x,hi.y),min(dist,640));
                    if(dir.y>0)end=min(end,max(0,_Weather.w-eye.y)/max(.001,dir.y));
                    float stepSize=(end-start)/28;
                    // Filter the cloud base across each sample's vertical interval.
                    float halfSpan=.65*abs(dir.y)*max(0,stepSize);
                    float sum=0,skyLight=0,visibility=1;
                    [branch] if(stepSize>0)
                    {
                        [loop] for(int j=0;j<28;j++)
                        {
                            float t=start+(j+.5)*stepSize;
                            float3 p=eye+dir*t;
                            float4 m=RainColumn(p,_RainRect);
                            float fall=m.y-p.y;
                            float wet=m.x*smoothstep(-halfSpan,7+halfSpan,fall)*visibility;
                            [branch] if(wet>.001)
                            {
                                float mass=wet*RainMist(p,fall);
                                sum+=mass;
                                // Dark under the tower, more exposed to
                                // skylight at the fringes and near the ground.
                                float shade=smoothstep(.5,5,m.w)*(1-smoothstep(6,42,fall));
                                skyLight+=mass*(1-.82*shade);
                            }
                            float inside=smoothstep(-2-halfSpan,2+halfSpan,p.y-m.y)
                                *(1-smoothstep(-2-halfSpan,2+halfSpan,p.y-m.z));
                            visibility*=exp(-inside*m.x*m.w*stepSize/max(4,m.z-m.y));
                            if(visibility<.02)break;
                        }
                    }
                    [branch] if(sum>.001)
                    {
                        float depth=sum*stepSize;
                        a=1-exp(-.021*depth*_Weather.y);
                        color=a*_Weather.z*(skyLight/sum)*float3(.172,.22,.26);
                    }
                }
                [branch] if (_Strike.w>0)
                {
                    float3 p=_Strike.xyz-eye;
                    float alignment=saturate(dot(dir,normalize(p)));
                    float along=saturate(dist/max(1,length(p)));
                    float3 toGround=eye+dir*min(2000,dist)-_Contact;
                    float splash=exp2(-dot(toGround,toGround)*.0014);
                    float halo=pow(alignment,48)*.19+pow(alignment,390)*.42;
                    color+=_Strike.w*float3(.47,.62,1.0)*(.033+along*halo+.42*splash);
                }
                return half4(color,saturate(a));
            }
            ENDHLSL
        }
    }
}
