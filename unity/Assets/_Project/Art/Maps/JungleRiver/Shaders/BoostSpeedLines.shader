Shader "Noddsay/Gameplay/Boost Speed Lines"
{
    Properties
    {
        _LineColor ("Line colour", Color) = (.78,.92,1,1)
        _Brightness ("Brightness", Range(0,3)) = .65
        _LineCount ("Angular line count", Range(12,240)) = 112
        _LineWidth ("Line width", Range(.002,.25)) = .045
        _LineLength ("Line length", Range(.02,.8)) = .16
        _TravelSpeed ("Outward travel speed", Range(.1,5)) = 1.5
        _ClearRadius ("Clear centre radius", Range(.05,.7)) = .22
        _EdgeFade ("Centre fade", Range(.01,.5)) = .2
        _Focus ("Focus UV", Vector) = (.5,.52,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _LineColor, _Focus;
                float _Brightness, _LineCount, _LineWidth, _LineLength, _TravelSpeed, _ClearRadius, _EdgeFade;
            CBUFFER_END
            float _BoostIntensity, _ViewAspect, _BoostClock;
            float Hash(float n) { return frac(sin(n * 127.1 + 311.7) * 43758.5453); }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 source = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord);
                float2 p = input.texcoord - _Focus.xy;
                p.x *= _ViewAspect;
                float radius = length(p);
                float angular = (atan2(p.y, p.x) / TWO_PI + .5) * _LineCount;
                float sector = floor(angular);
                float seed = Hash(sector);
                float centre = .2 + .6 * seed;
                float width = _LineWidth * lerp(.55, 1.5, Hash(sector + 2));
                float lineMask = 1 - smoothstep(width, width + max(fwidth(angular), .001), abs(frac(angular) - centre));
                float travel = frac(radius * .85 - _BoostClock * _TravelSpeed * lerp(.7, 1.3, seed) + seed);
                float streak = smoothstep(0, .025, travel) * (1 - smoothstep(_LineLength * .35, _LineLength, travel));
                float aperture = smoothstep(_ClearRadius, _ClearRadius + _EdgeFade, radius);
                float luminance = lineMask * streak * aperture * _BoostIntensity * _Brightness;
                source.rgb += _LineColor.rgb * luminance;
                return source;
            }
            ENDHLSL
        }
    }
}
