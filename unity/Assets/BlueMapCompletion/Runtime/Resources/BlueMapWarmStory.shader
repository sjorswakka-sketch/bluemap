// The "warm story" look: warm highlights, cool shadows, a soft glow on bright spots and darker corners.
// Pass 0 keeps only the bright parts, pass 1 blurs them, pass 2 puts the look over the picture.
Shader "Hidden/BlueMapWarmStory"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "white" {}
        _GlowTex ("Glow", 2D) = "black" {}
        _Strength ("Strength", Range(0, 1)) = 1
        _Direction ("Blur direction", Vector) = (1, 0, 0, 0)
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 frag(v2f_img i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                return fixed4(saturate((c.rgb - 0.62) * 2.2), 1);
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _Direction;
            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 step = _Direction.xy * _MainTex_TexelSize.xy;
                fixed3 sum = tex2D(_MainTex, i.uv).rgb * 0.227;
                sum += (tex2D(_MainTex, i.uv + step * 1.38).rgb + tex2D(_MainTex, i.uv - step * 1.38).rgb) * 0.316;
                sum += (tex2D(_MainTex, i.uv + step * 3.23).rgb + tex2D(_MainTex, i.uv - step * 3.23).rgb) * 0.070;
                return fixed4(sum, 1);
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            sampler2D _GlowTex;
            float _Strength;
            fixed4 frag(v2f_img i) : SV_Target
            {
                fixed4 source = tex2D(_MainTex, i.uv);
                float3 c = source.rgb;
                float luma = (c.r + c.g + c.b) / 3.0;
                c = c * (1.0 + 0.10 * luma) + float3(0.045, 0.015, -0.035) * luma + float3(-0.012, 0.004, 0.03) * (1.0 - luma);
                float3 glow = tex2D(_GlowTex, i.uv).rgb;
                c = 1.0 - (1.0 - saturate(c)) * (1.0 - glow * 0.55);
                float2 d = (i.uv - 0.5) * 2.0;
                c *= 1.0 - 0.45 * pow(saturate(length(d) - 0.55), 1.6);
                return fixed4(lerp(source.rgb, saturate(c), _Strength), source.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
