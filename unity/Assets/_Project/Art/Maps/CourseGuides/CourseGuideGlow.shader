Shader "Noddsay/Environment/Course Guide Glow"
{
    Properties
    {
        [HDR] _BaseColor ("Neon halo color", Color) = (1, .55, .035, 1)
        _Direction ("Chevron direction", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Direction;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half fog : TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }
            float SegmentDistance(float2 p, float2 a, float2 b)
            {
                float2 ab = b - a;
                return length(p - a - ab * saturate(dot(p - a, ab) / dot(ab, ab)));
            }
            half4 Frag(Varyings input) : SV_Target
            {
                // Panel-sized signed-distance glow: visible without changing either camera's Bloom.
                float2 p = (input.uv - .5) * float2(3.6, 1.65);
                p.x *= _Direction;
                float distance = 10;
                [unroll] for (int i = -1; i <= 1; i++)
                {
                    float2 q = p - float2(i * .86, 0);
                    distance = min(distance, SegmentDistance(q, float2(-.19, .31), float2(.19, 0)));
                    distance = min(distance, SegmentDistance(q, float2(.19, 0), float2(-.19, -.31)));
                }
                float aa = max(fwidth(distance), .002);
                float tube = 1 - smoothstep(.055 - aa, .055 + aa, distance);
                float core = 1 - smoothstep(.022 - aa, .022 + aa, distance);
                float outside = max(distance - .055, 0);
                float nearGlow = exp(-outside * 25);
                float halo = exp(-outside * 9);
                // Fade to zero before the quad boundary to avoid a visible rectangular glow cut.
                float edge = min(.5 - abs(input.uv.x - .5), .5 - abs(input.uv.y - .5));
                float fade = smoothstep(0, .065, edge);
                half3 color = _BaseColor.rgb * (halo * .34 + nearGlow * .72 + tube * 1.1)
                            + half3(1.8, 1.65, .85) * core;
                return half4(MixFogColor(color * fade, half3(0, 0, 0), input.fog), 0);
            }
            ENDHLSL
        }
    }
}
