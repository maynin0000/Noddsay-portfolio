Shader "Noddsay/StartScreen/River Water"
{
    Properties
    {
        _ShallowColor ("Shallow turquoise", Color) = (0.025, 0.72, 0.75, 1)
        _DeepColor ("Deep blue", Color) = (0.012, 0.22, 0.38, 1)
        _FoamColor ("Sunlit foam", Color) = (0.81, 1, 0.99, 1)
        _WaveAmplitude ("Wave height (metres)", Range(0, 0.5)) = 0.18
        _WaveSpeed ("Wave speed", Range(0, 3)) = 0.7
        _WaveScale ("Wave frequency", Range(0.05, 2)) = 0.48
        _FoamAmount ("Caustic / foam strength", Range(0, 1)) = 0.24
        _Smoothness ("Sun gloss", Range(0, 1)) = 0.8
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "RiverForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _FoamColor;
                float _WaveAmplitude, _WaveSpeed, _WaveScale, _FoamAmount, _Smoothness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

            float2 CellHash(float2 p)
            {
                float2 q = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(q) * 43758.5453);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = CellHash(i).x;
                float b = CellHash(i + float2(1, 0)).x;
                float c = CellHash(i + float2(0, 1)).x;
                float d = CellHash(i + 1).x;
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // Used only as faint, heavily warped and interrupted subsurface caustics.
            float CellEdge(float2 p)
            {
                float2 cell = floor(p), local = frac(p);
                float nearest = 8.0, second = 8.0;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 offset = float2(x, y);
                        float2 seed = CellHash(cell + offset);
                        float2 delta = offset + 0.18 + 0.64 * seed - local;
                        float distanceSquared = dot(delta, delta);
                        second = min(second, max(nearest, distanceSquared));
                        nearest = min(nearest, distanceSquared);
                    }
                }
                return second - nearest;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 p = TransformObjectToWorld(input.positionOS.xyz);
                float t = _Time.y * _WaveSpeed;
                float a = dot(p.xz, float2(0.8, 0.6)) * _WaveScale + t;
                float b = dot(p.xz, float2(-0.45, 0.89)) * _WaveScale * 1.83 - t * 1.24;
                float c = dot(p.xz, float2(0.95, -0.32)) * _WaveScale * 3.2 + t * 1.7;
                p.y += _WaveAmplitude * (sin(a) + 0.42 * sin(b) + 0.16 * sin(c));
                float2 slope = _WaveAmplitude * _WaveScale *
                    (cos(a) * float2(0.8, 0.6) + 0.42 * 1.83 * cos(b) * float2(-0.45, 0.89)
                    + 0.16 * 3.2 * cos(c) * float2(0.95, -0.32));
                output.normalWS = normalize(float3(-slope.x, 1, -slope.y));
                output.positionWS = p;
                output.positionCS = TransformWorldToHClip(p);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float time = _Time.y * _WaveSpeed;
                float2 p = input.positionWS.xz;
                float2 drift = float2(time * 0.13, -time * 0.48);
                float2 broadWarp = float2(Noise(p * 0.31 + drift * 0.25),
                    Noise(p * 0.29 - drift * 0.2 + 19.7));
                float depthVariation = Noise(p * float2(0.16, 0.24) + broadWarp * 1.8 + drift * 0.12);
                float brightPatches = Noise(p * float2(0.62, 0.87) + broadWarp * 2.4 - drift * 0.6);
                half3 color = lerp(_DeepColor.rgb, _ShallowColor.rgb,
                    saturate(0.12 + depthVariation * 0.95 + brightPatches * 0.35));

                half3 normal = normalize(input.normalWS);
                // Fine ripples move the highlights without needing a normal-map texture.
                normal = normalize(normal + half3(
                    sin(p.y * 2.9 + broadWarp.x * 7.0 + time * 1.7) * 0.115,
                    0, cos(p.x * 2.2 + broadWarp.y * 8.0 - time * 1.4) * 0.105));
                half3 view = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half ndl = saturate(dot(normal, sun.direction));
                half visibility = lerp(0.55h, 1.0h, sun.shadowAttenuation);
                color *= (0.78h + 0.22h * ndl) * visibility;
                half fresnel = pow(1.0h - saturate(dot(normal, view)), 3.0h);
                half3 reflectedDirection = reflect(-view, normal);
                half3 reflectedSky = lerp(half3(0.66, 0.92, 0.97), half3(0.055, 0.42, 0.76),
                    saturate(reflectedDirection.y * 1.5));
                color = lerp(color, reflectedSky, saturate(0.12h + fresnel * 0.65h));
                half3 halfDirection = SafeNormalize(sun.direction + view);
                half gloss = pow(saturate(dot(normal, halfDirection)), lerp(35.0h, 160.0h, _Smoothness));
                color += sun.color * gloss * sun.shadowAttenuation * 0.95h;

                // Fine overlapping ripples remain curved and open; no continuous polygon grid.
                float2 rippleUV = p * float2(1.45, 1.95) + drift;
                float2 smallWarp = float2(Noise(rippleUV * 0.52), Noise(rippleUV * 0.47 + 17.1));
                float2 waterUV = rippleUV * 1.75 + smallWarp * 2.8 + broadWarp * 2.2;
                float edge = CellEdge(waterUV);
                float edgeWidth = max(0.012, fwidth(edge) * 0.8);
                float caustic = 1.0 - smoothstep(0.008, 0.008 + edgeWidth, edge);
                float causticBreaks = smoothstep(0.52, 0.79, Noise(waterUV * 0.71 + time * 0.2));
                float ripple = sin(rippleUV.x * 2.1 + smallWarp.x * 8.0 + sin(rippleUV.y * 1.6) * 1.5);
                float rippleLine = pow(saturate(1.0 - abs(ripple)), 14.0);
                float crest = sin(dot(p, float2(0.8, 0.6)) * _WaveScale + time) * 0.5 + 0.5;
                float foamBreaks = smoothstep(0.55, 0.82, brightPatches) * smoothstep(0.48, 0.92, crest);
                float cameraDistance = distance(_WorldSpaceCameraPos, input.positionWS);
                float distanceFade = 1.0 - smoothstep(18.0, 75.0, cameraDistance);
                float causticLight = caustic * causticBreaks * _FoamAmount * 0.45 * distanceFade;
                color += half3(0.10, 0.32, 0.24) * causticLight;
                float foam = rippleLine * foamBreaks * _FoamAmount * distanceFade * 1.6;
                color = lerp(color, _FoamColor.rgb, saturate(foam));
                return half4(MixFog(color, input.fogFactor), 1);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
