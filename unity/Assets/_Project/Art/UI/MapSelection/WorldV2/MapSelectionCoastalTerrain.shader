Shader "Noddsay/MapSelection/Coastal Terrain"
{
    Properties
    {
        _LowColor("Sand colour", Color) = (.65,.55,.36,1)
        _HighColor("Upper terrain colour", Color) = (.12,.28,.055,1)
        _CoastRadius("Island radius XZ", Vector) = (13,12,0,0)
        _WetLevel("Local water height", Float) = -.22
        _WetFade("Wet sand fade height", Float) = .65
        _WetDarkening("Damp sand darkening", Range(0,1)) = .23
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct A { float4 positionOS:POSITION; float3 normalOS:NORMAL; float4 color:COLOR; };
            struct V
            {
                float4 positionCS:SV_POSITION;
                float3 world:TEXCOORD0;
                float3 normal:TEXCOORD1;
                float3 local:TEXCOORD2;
                float blend:TEXCOORD3;
            };
            CBUFFER_START(UnityPerMaterial)
                half4 _LowColor, _HighColor;
                float4 _CoastRadius;
                float _WetLevel, _WetFade, _WetDarkening;
            CBUFFER_END
            V vert(A i)
            {
                V o;
                o.world=TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(i.normalOS);
                o.local=i.positionOS.xyz;
                o.blend=i.color.r;
                return o;
            }
            half4 frag(V i):SV_Target
            {
                float3 normal=normalize(i.normal);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 color=lerp(_LowColor.rgb,_HighColor.rgb,saturate(i.blend));
                float coast=smoothstep(.65,.87,length(i.local.xz/max(_CoastRadius.xy,float2(.001,.001))));
                float wetness=(1-smoothstep(_WetLevel,_WetLevel+max(_WetFade,.001),i.local.y))*coast;
                // Retain the original sand/grass blend with a broad, continuous damp transition.
                color*=1-wetness*_WetDarkening;
                float grain=frac(sin(dot(floor(i.world.xz*20),float2(127.1,311.7)))*43758.5453);
                color*=.985+grain*.025;
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                half3 ambient=max(SampleSH(normal),half3(.13,.16,.17))*ao.indirectAmbientOcclusion;
                half3 light=ambient+sun.color*saturate(dot(normal,sun.direction))*sun.shadowAttenuation*ao.directAmbientOcclusion;
                return half4(color*light,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
