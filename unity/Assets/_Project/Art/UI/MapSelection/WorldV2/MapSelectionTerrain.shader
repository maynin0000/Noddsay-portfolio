Shader "Noddsay/MapSelection/Sculpted Terrain"
{
    Properties { _LowColor("Low colour",Color)=(.65,.55,.36,1) _HighColor("High colour",Color)=(.12,.28,.055,1) }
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
            struct A{float4 p:POSITION;float3 n:NORMAL;float4 color:COLOR;};
            struct V{float4 p:SV_POSITION;float3 world:TEXCOORD0;float3 normal:TEXCOORD1;float blend:TEXCOORD2;};
            CBUFFER_START(UnityPerMaterial)
            half4 _LowColor,_HighColor;
            CBUFFER_END
            V vert(A i){V o;o.world=TransformObjectToWorld(i.p.xyz);o.p=TransformWorldToHClip(o.world);o.normal=TransformObjectToWorldNormal(i.n);o.blend=i.color.r;return o;}
            half4 frag(V i):SV_Target
            {
                float3 n=normalize(i.normal);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 color=lerp(_LowColor.rgb,_HighColor.rgb,saturate(i.blend));
                float grain=frac(sin(dot(floor(i.world.xz*20),float2(127.1,311.7)))*43758.5453);
                color*=.985+grain*.025;
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.p));
                half3 ambient=max(SampleSH(n),half3(.13,.16,.17))*ao.indirectAmbientOcclusion;
                half3 light=ambient+sun.color*saturate(dot(n,sun.direction))*sun.shadowAttenuation*ao.directAmbientOcclusion;
                return half4(color*light,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
