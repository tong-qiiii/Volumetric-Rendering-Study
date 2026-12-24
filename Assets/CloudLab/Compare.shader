Shader "CloudLab/Compare"
{
    Properties { _MainTex ("A", 2D)="black" {} _Other ("B", 2D)="black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Other, _Indirect;
            float _Split, _Mode, _Gain, _PathScale;
            float4 frag(v2f_img i):SV_Target
            {
                float3 a = max(0,tex2D(_MainTex,i.uv).rgb);
                if (_Mode > 3.5)
                {
                    float2 paths=tex2D(_Indirect,i.uv).rg;
                    float energy=_Mode<4.5 ? paths.x+paths.y : (_Mode<5.5 ? paths.x*2 : paths.y*2);
                    float3 sum=a+energy*_PathScale;
                    return float4(sum/(1+sum),1);
                }
                float3 b = max(0,tex2D(_Other,i.uv).rgb);
                if (_Mode > 2.5)
                {
                    // Absolute difference in linear RGB, before the display curve.
                    float3 d = abs(a-b);
                    float t = saturate(max(d.r,max(d.g,d.b))*_Gain);
                    float3 c = lerp(float3(.004,.009,.018),float3(.01,.22,.93),saturate(t*4));
                    c = lerp(c,float3(.02,.85,.65),saturate(t*4-1));
                    c = lerp(c,float3(1,.67,.04),saturate(t*4-2));
                    return float4(lerp(c,float3(1,.045,.016),saturate(t*4-3)),1);
                }
                float3 rgb = _Mode < .5 ? a : (_Mode < 1.5 ? b : (i.uv.x<_Split ? a : b));
                return float4(rgb/(1+rgb),1);
            }
            ENDHLSL
        }
    }
}
