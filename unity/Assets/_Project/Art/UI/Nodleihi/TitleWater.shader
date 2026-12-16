Shader "Noddsay/Nodleihi/TitleWater"
{
    Properties { _MainTex("Texture", 2D) = "white" {} _Surface("River surface", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Surface;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            v2f vert(appdata v) { v2f o; o.vertex=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                if (_Surface < .5) return tex2D(_MainTex, i.uv) * i.color;
                float2 uv = i.uv;
                float t = _Time.y;
                float wave = sin(uv.y * 170 + t * 2.3 + sin(uv.x * 48 + t) * 2.1);
                float crossWave = sin(uv.x * 115 + sin(uv.y * 86 - t * 1.4) * 2.5);
                float foam = smoothstep(.82, .99, wave * crossWave);
                float3 color = lerp(float3(.025, .57, .72), float3(.13, .83, .94), wave * .5 + .5);
                color = lerp(color, float3(.84, 1, 1), foam * .85);
                float edge = 1 - smoothstep(.62, 1, length((uv - .5) * 2));
                return float4(color, edge * .94);
            }
            ENDCG
        }
    }
}
