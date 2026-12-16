Shader "Noddsay/Items/Outward Glyph"
{
    Properties
    {
        _BaseColor("Gold", Color) = (1,0.67,0.035,1)
        [HDR] _EmissionColor("Glow", Color) = (0,0,0,1)
        _Metallic("Metallic", Range(0,1)) = .68
        _Smoothness("Smoothness", Range(0,1)) = .88
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _EmissionColor;
                half _Metallic, _Smoothness;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; half4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; half3 faceWS:TEXCOORD2; half fog:TEXCOORD3; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p=GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS=p.positionCS; o.positionWS=p.positionWS;
                o.normalWS=TransformObjectToWorldNormal(v.normalOS);
                o.faceWS=TransformObjectToWorldDir(v.color.rgb*2-1);
                o.fog=ComputeFogFactor(p.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                half3 view=GetWorldSpaceNormalizeViewDir(i.positionWS);
                // Hide the rear of far-face marks instead of hiding the clear box interior.
                clip(dot(normalize(i.faceWS),view)-.025);
                half3 n=normalize(i.normalWS);
                Light key=GetMainLight();
                half diffuse=saturate(dot(n,key.direction));
                half spec=pow(saturate(dot(n,normalize(view+key.direction))),lerp(16,160,_Smoothness));
                half3 env=GlossyEnvironmentReflection(reflect(-view,n),1-_Smoothness,1.0h);
                half3 color=_BaseColor.rgb*(SampleSH(n)+key.color*diffuse)*(1-_Metallic*.65);
                color+=env*lerp(.06h,_BaseColor.rgb,_Metallic)+key.color*spec*.5;
                color+=_EmissionColor.rgb;
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
    }
}
