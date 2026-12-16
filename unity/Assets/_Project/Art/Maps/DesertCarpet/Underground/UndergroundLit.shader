Shader "Noddsay/Desert/Underground Lit"
{
    Properties
    {
        _BaseMap("Texture",2D)="white"{}
        _BaseColor("Color",Color)=(0.5,0.35,0.2,1)
        _EmissionColor("Glow",Color)=(0,0,0,1)
        _Ambient("Room ambient",Range(0,0.2))=0.035
        _Smoothness("Shine",Range(0,1))=0.4
        _Pattern("Stone tiles",Float)=0
        _Cull("Cull",Float)=2
        _Cutoff("Cutoff",Float)=0.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _EmissionColor;
                half _Ambient, _Smoothness, _Pattern, _Cull, _Cutoff;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float2 uv:TEXCOORD2; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world=TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normalOS);
                o.uv=TRANSFORM_TEX(v.uv,_BaseMap);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                half3 albedo=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_BaseColor.rgb;
                if(_Pattern>0.5)
                {
                    float2 tile=frac(i.uv);
                    float mortar=min(min(tile.x,1-tile.x),min(tile.y,1-tile.y));
                    albedo*=lerp(0.48,1,smoothstep(0.012,0.027,mortar));
                }
                half3 n=normalize(i.normal);
                half3 view=GetWorldSpaceNormalizeViewDir(i.world);
                half3 color=albedo*_Ambient+_EmissionColor.rgb;
                // This underground material receives local lamps only. Outdoor sun and sky stay unchanged.
                uint count=GetAdditionalLightsCount();
                InputData inputData=(InputData)0;
                inputData.positionWS=i.world;
                inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
                LIGHT_LOOP_BEGIN(count)
                    Light light=GetAdditionalLight(lightIndex,i.world);
                    half diffuse=saturate(dot(n,light.direction));
                    half shine=pow(saturate(dot(n,normalize(light.direction+view))),lerp(12,96,_Smoothness));
                    color+=(albedo*diffuse+lerp(half3(0.2,0.2,0.2),albedo,0.65)*shine*_Smoothness)
                        *light.color*light.distanceAttenuation*light.shadowAttenuation;
                LIGHT_LOOP_END
                return half4(color,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
