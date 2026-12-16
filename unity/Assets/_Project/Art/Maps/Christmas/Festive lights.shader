Shader "Noddsay/MapSelection/Festive Lights"
{
    Properties
    {
        [HDR] _Gold ("Golden bulbs", Color) = (2.8, 1.35, .28, 1)
        [HDR] _Red ("Berry bulbs", Color) = (1.9, .19, .085, 1)
        _Speed ("Twinkle speed", Range(.1, 4)) = 1.8
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Gold, _Red;
                float _Speed;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; float phase : TEXCOORD0; };
            Varyings vert(float3 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.phase = dot(positionOS, float3(1.8, 2.7, 1.1));
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float pulse = .76 + .24 * sin(_Time.y * _Speed + i.phase);
                half3 bulb = lerp(_Gold.rgb, _Red.rgb, smoothstep(.3, .8, sin(i.phase)));
                return half4(bulb * pulse, 1);
            }
            ENDHLSL
        }
    }
}
