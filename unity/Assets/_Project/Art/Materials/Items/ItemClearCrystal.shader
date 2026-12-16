Shader "Noddsay/Items/Clear Crystal"
{
    Properties
    {
        _BaseColor("Glass tint", Color) = (0.025,0.65,0.91,0.1)
        [HDR] _EdgeColor("Crystal rim", Color) = (0.02,0.85,1,1)
        _Reflection("Reflection", Range(0,2)) = 0.4
        _EdgeGlow("Rim glow", Range(0,5)) = 0.32
        _Highlight("Highlight", Range(0,1)) = 0.14
        _Roughness("Reflection roughness", Range(0,1)) = 0.22
        [HideInInspector] _Surface("Surface", Float) = 1
        [HideInInspector] _ZWrite("Depth write", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "Crystal"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _EdgeColor;
                half _Reflection, _EdgeGlow, _Highlight, _Roughness, _Surface, _ZWrite;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; half fog:TEXCOORD2; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS=p.positionCS; o.positionWS=p.positionWS;
                o.normalWS=TransformObjectToWorldNormal(v.normalOS);
                o.fog=ComputeFogFactor(p.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                half3 n=normalize(i.normalWS), view=GetWorldSpaceNormalizeViewDir(i.positionWS);
                half edge=pow(1-saturate(dot(n,view)),3.5);
                half fresnel=.20+.80*edge;
                half3 reflection=GlossyEnvironmentReflection(reflect(-view,n),_Roughness,1.0h);
                Light key=GetMainLight();
                half sparkle=pow(saturate(dot(n,normalize(view+key.direction))),180);
                half alpha=saturate(_BaseColor.a+edge*.36);
                half shapeLight=.64+.36*saturate(dot(n,key.direction));
                half3 rgb=_BaseColor.rgb*alpha*shapeLight+reflection*fresnel*_Reflection;
                rgb+=_EdgeColor.rgb*edge*_EdgeGlow+key.color*sparkle*_Highlight;
                rgb=MixFogColor(rgb,unity_FogColor.rgb*alpha,i.fog);
                return half4(rgb,alpha);
            }
            ENDHLSL
        }
    }
}
