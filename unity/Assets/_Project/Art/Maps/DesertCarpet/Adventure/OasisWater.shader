Shader "Noddsay/Desert/Oasis Water"
{
    Properties { _BaseColor("Water", Color) = (0.015,0.48,0.52,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; float2 uv : TEXCOORD1; };
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 p = input.positionOS.xyz;
                p.y += sin(p.x * 1.1 + _Time.y * 1.2) * sin(p.z * 0.9 - _Time.y) * 0.025;
                output.world = TransformObjectToWorld(p);
                output.positionCS = TransformWorldToHClip(output.world);
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.world.xz;
                float wave = sin(p.x * 2 + p.y * 1.4 + _Time.y) * sin(p.y * 2.3 - _Time.y * 0.7);
                float sparkle = pow(saturate(wave), 14);
                float edge = min(min(input.uv.x, 1 - input.uv.x), min(input.uv.y, 1 - input.uv.y));
                float foam = (1 - smoothstep(0.005, 0.07, edge)) * (0.45 + wave * 0.2);
                half3 color = _BaseColor.rgb + wave * 0.055 + sparkle * half3(0.75,0.87,0.7);
                color = lerp(color, half3(0.65,0.94,0.83), foam);
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
