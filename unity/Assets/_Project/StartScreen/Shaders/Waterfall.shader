Shader "Noddsay/StartScreen/Waterfall"
{
    Properties
    {
        _BaseColor ("Cyan water", Color) = (0.21, 0.79, 0.91, 1)
        _FoamColor ("White streaks", Color) = (0.91, 1, 1, 1)
        _FlowSpeed ("Downward flow", Range(0, 5)) = 1.5
        _Opacity ("Water opacity", Range(0, 1)) = 0.84
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-20" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "WaterfallForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _FoamColor;
                float _FlowSpeed, _Opacity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half fogFactor : TEXCOORD1; };

            float Hash(float n) { return frac(sin(n * 127.1 + 311.7) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n = i.x + i.y * 57.0;
                return lerp(lerp(Hash(n), Hash(n + 1), f.x), lerp(Hash(n + 57), Hash(n + 58), f.x), f.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Mesh UV.y increases upward. Adding time makes the pattern fall downward.
                float2 uv = input.uv;
                float time = _Time.y * _FlowSpeed;
                float waveringX = uv.x + sin(uv.y * 10 + time * 2) * 0.006;
                float ribbons = Noise(float2(waveringX * 44.0, uv.y * 2.6 + time * 2.2));
                float thinStreaks = pow(saturate(sin(waveringX * 190.0 +
                    sin(uv.y * 8.0 + time * 7.0) * 0.8) * 0.5 + 0.5), 6.0);
                float turbulence = Noise(float2(uv.x * 22.0, uv.y * 18.0 + time * 9.0));
                float crown = smoothstep(0.88, 1.0, uv.y);
                float foot = 1.0 - smoothstep(0.01, 0.18, uv.y);
                float foam = saturate(0.26 + ribbons * 0.5 + thinStreaks * 0.4 +
                    foot * (0.32 + turbulence * 0.35) + crown * 0.2);
                half3 color = lerp(_BaseColor.rgb, _FoamColor.rgb, foam);
                Light sun = GetMainLight();
                color *= lerp(half3(0.9, 0.96, 1), max(sun.color, half3(0.8, 0.8, 0.8)), 0.12h);
                float edge = smoothstep(0.0, 0.035, uv.x) * (1.0 - smoothstep(0.965, 1.0, uv.x));
                float alpha = _Opacity * (0.56 + 0.44 * foam) * edge;
                return half4(MixFog(color, input.fogFactor), alpha);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
