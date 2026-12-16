Shader "Noddsay/Jungle/Cave Water"
{
    Properties
    {
        _Shallow_Color ("Shallow water", Color) = (0.035, 0.20, 0.23, 1)
        _Deep_Color ("Deep water", Color) = (0.012, 0.055, 0.095, 1)
        _Shore_Color ("Luminous shore", Color) = (0.035, 0.7, 0.8, 1)
        _Noise_Texture ("Ripple breakup", 2D) = "gray" {}
        _Depth_Density ("Depth absorption", Range(0.05, 3)) = 0.6
        _Water_Emission ("Low light readability", Range(0, 1)) = 0.45
        _Wave_Scale ("Ripple frequency", Range(0.2, 4)) = 1.6
        _Wave_Speed ("Ripple speed", Range(0, 3)) = 0.65
        _Normal_Intensity ("Ripple slope", Range(0, 1)) = 0.22
        _Smoothness ("Reflection smoothness", Range(0, 1)) = 0.84
        _Ripple_Glow ("Scattered ripple glints", Range(0, 1)) = 0.13
        _Shore_Width ("Shore glow width", Range(0.02, 1)) = 0.18
        _Shore_Glow ("Shore glow intensity", Range(0, 3)) = 0.9
        _Refraction ("Refraction distortion", Range(0, 0.03)) = 0.006
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "CaveWaterForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            // Refraction composites the opaque scene explicitly, so do not blend it twice.
            Blend One Zero
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #define _SURFACE_TYPE_TRANSPARENT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Shallow_Color, _Deep_Color, _Shore_Color;
                float _Depth_Density, _Water_Emission, _Wave_Scale, _Wave_Speed;
                float _Normal_Intensity, _Smoothness, _Ripple_Glow, _Shore_Width, _Shore_Glow, _Refraction;
            CBUFFER_END
            TEXTURE2D(_Noise_Texture);
            SAMPLER(sampler_Noise_Texture);

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float cameraDistance = distance(_WorldSpaceCameraPos, input.positionWS);
                float fineFade = 1.0 - smoothstep(22.0, 65.0, cameraDistance);
                float t = _Time.y * _Wave_Speed;
                float2 p = input.positionWS.xz * _Wave_Scale;
                // The source noise contains fine detail. A low world scale and softened mip
                // yield irregular metre-sized patches, without glitter or repeating bands.
                float n1 = sqrt(saturate(SAMPLE_TEXTURE2D_LOD(_Noise_Texture, sampler_Noise_Texture,
                    p * 0.006 + float2(t * 0.0008, -t * 0.0011), 1.5).r));
                float n2 = sqrt(saturate(SAMPLE_TEXTURE2D_LOD(_Noise_Texture, sampler_Noise_Texture,
                    p * 0.011 + float2(0.37 - t * 0.0006, 0.19 + t * 0.0009), 1.5).r));
                float warp = (n1 - 0.5) * 4.0 + (n2 - 0.5) * 1.4;
                float a = dot(p, float2(0.8, 0.6)) * 3.1 + warp * 1.3 + t;
                float b = dot(p, float2(-0.53, 0.85)) * 5.7 + (n2 - 0.5) * 5.0 - t * 1.37;
                float c = dot(p, float2(0.94, -0.34)) * 10.3 + warp * 2.0 + t * 1.9;
                float2 slope = (cos(a) * float2(0.8, 0.6)
                    + cos(b) * float2(-0.53, 0.85) * 0.6
                    + cos(c) * float2(0.94, -0.34) * 0.25 * fineFade) * _Normal_Intensity;
                half3 normal = normalize(half3(-slope.x, 1, -slope.y));

                float eyeDepth = -TransformWorldToView(input.positionWS).z;
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float thickness = max(0, sceneDepth - eyeDepth);
                // Convert ray distance to approximate vertical depth for consistent bank widths.
                float depth = min(20.0, thickness * max(0.12, abs(view.y)));
                float2 refractedUV = uv + normal.xz * _Refraction * saturate(depth);
                float refractedDepth = LinearEyeDepth(SampleSceneDepth(refractedUV), _ZBufferParams);
                // Never pull a foreground paddle or bank into the water.
                refractedUV = lerp(uv, refractedUV, step(eyeDepth + 0.05, refractedDepth));
                half3 scene = SampleSceneColor(refractedUV);
                half transmission = exp(-depth * _Depth_Density);
                half3 waterTint = lerp(_Deep_Color.rgb, _Shallow_Color.rgb, exp(-depth * 0.65));

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.normalWS = normal;
                lighting.viewDirectionWS = view;
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lighting.bakedGI = SampleSH(normal);
                lighting.normalizedScreenSpaceUV = uv;
                lighting.shadowMask = half4(1, 1, 1, 1);
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = waterTint;
                surface.metallic = 0;
                surface.smoothness = _Smoothness;
                surface.normalTS = half3(0, 0, 1);
                surface.occlusion = 1;
                surface.alpha = 1;
                half3 lit = UniversalFragmentPBR(lighting, surface).rgb;
                // Keep intense flora lights as rippled glints instead of large white discs.
                lit /= 1.0h + max(lit.r, max(lit.g, lit.b)) * 0.45h;

                half fresnel = pow(1.0h - saturate(dot(normal, view)), 4.0h);
                half3 color = scene * transmission * half3(0.70, 0.88, 0.94);
                color += waterTint * _Water_Emission * (1.0h - transmission) * (0.8h + fresnel * 0.4h);
                color += lit;
                // Intersections of two irregular wave trains form short glints, not lines.
                float crest = pow(saturate(sin(a + sin(b) * 0.45)), 18.0)
                    * pow(saturate(sin(b * 0.73 + n1 * 4.0)), 3.0);
                float breaks = smoothstep(0.38, 0.65, n2) * smoothstep(0.32, 0.62, n1);
                color += _Shore_Color.rgb * crest * breaks * _Ripple_Glow * fineFade;
                float edge = 1.0 - smoothstep(0.02, _Shore_Width, depth);
                float edgeBreaks = 0.45 + 0.55 * saturate(sin(a * 0.6 + b * 0.4));
                color += _Shore_Color.rgb * edge * edgeBreaks * _Shore_Glow;
                return half4(MixFog(color, input.fogFactor), 1);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
