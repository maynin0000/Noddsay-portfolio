Shader "Noddsay/StartScreen/Tropical Sky"
{
    Properties
    {
        _TopColor ("Azure zenith", Color) = (0.025, 0.38, 0.91, 1)
        _HorizonColor ("Warm horizon", Color) = (0.76, 0.9, 0.97, 1)
        _CloudColor ("Cloud ivory", Color) = (1, 0.96, 0.86, 1)
        _SunColor ("Sunlight", Color) = (1, 0.88, 0.58, 1)
        _SunDirection ("Direction toward sun", Vector) = (-0.45, 0.55, 0.65, 0)
        _CloudAmount ("Cloud coverage", Range(0, 1)) = 0.42
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor, _HorizonColor, _CloudColor, _SunColor;
                float4 _SunDirection;
                float _CloudAmount;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                    lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            float CloudNoise(float2 p)
            {
                return Noise(p) * 0.58 + Noise(p * 2.07 + 13.7) * 0.28 + Noise(p * 4.13 + 5.1) * 0.14;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float altitude = saturate(direction.y);
                half3 color = lerp(_HorizonColor.rgb, _TopColor.rgb, pow(saturate(altitude * 2.3), 0.62));
                float3 sunDirection = normalize(_SunDirection.xyz + float3(0, 0.00001, 0));
                float sunDot = saturate(dot(direction, sunDirection));
                float sunDisc = smoothstep(0.9994, 0.99975, sunDot);
                float sunGlow = pow(sunDot, 26.0) * 0.12 + pow(sunDot, 180.0) * 0.2;
                color += _SunColor.rgb * (sunDisc * 1.25 + sunGlow);

                // A horizontal cloud layer avoids UV seams and keeps the horizon spacious.
                float2 cloudUV = direction.xz / max(direction.y + 0.22, 0.12) * float2(1.05, 1.45);
                cloudUV += float2(_Time.y * 0.0025, _Time.y * 0.0007);
                float noise = CloudNoise(cloudUV);
                float coverage = 0.67 - _CloudAmount * 0.26;
                float cloud = smoothstep(coverage, coverage + 0.10, noise);
                cloud *= smoothstep(0.005, 0.07, direction.y) * (1.0 - smoothstep(0.64, 0.91, altitude));
                half3 cloudShade = lerp(half3(0.72, 0.83, 0.94), _CloudColor.rgb,
                    saturate(0.28 + noise * 0.95 + sunGlow));
                color = lerp(color, cloudShade, cloud * 0.92);
                color = lerp(half3(0.35, 0.58, 0.6), color, smoothstep(-0.15, 0.02, direction.y));
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
