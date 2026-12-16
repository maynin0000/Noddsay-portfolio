Shader "Hidden/Noddsay/MapSelection/NavigationBlur"
{
    Properties { _MainTex("Source", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Direction;
            half4 frag(v2f_img i) : SV_Target
            {
                // Nine-tap Gaussian folded into five bilinear texture reads.
                float2 nearOffset = _Direction.xy * 1.3846153846;
                float2 farOffset = _Direction.xy * 3.2307692308;
                half4 color = tex2D(_MainTex, i.uv) * .2270270270;
                color += tex2D(_MainTex, i.uv + nearOffset) * .3162162162;
                color += tex2D(_MainTex, i.uv - nearOffset) * .3162162162;
                color += tex2D(_MainTex, i.uv + farOffset) * .0702702703;
                color += tex2D(_MainTex, i.uv - farOffset) * .0702702703;
                return color;
            }
            ENDCG
        }
    }
}
