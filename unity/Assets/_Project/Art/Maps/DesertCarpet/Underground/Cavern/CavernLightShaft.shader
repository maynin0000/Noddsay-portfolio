Shader "Noddsay/Desert/Cavern Light Shaft"
{
    Properties
    {
        _Color("Color",Color)=(1,0.86,0.62,0.22)
        _Fade("Edge softness",Range(0.5,6))=2.2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Fade;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float2 uv:TEXCOORD2; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world=TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normalOS);
                o.uv=v.uv;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                // Soft beam: bright where the surface faces the viewer, fading at the roof crack and toward the floor.
                half3 view=GetWorldSpaceNormalizeViewDir(i.world);
                half facing=pow(saturate(abs(dot(normalize(i.normal),view))),_Fade);
                half along=smoothstep(0,0.15,i.uv.y)*(1-smoothstep(0.6,1,i.uv.y));
                return half4(_Color.rgb*_Color.a*facing*along,1);
            }
            ENDHLSL
        }
    }
}
