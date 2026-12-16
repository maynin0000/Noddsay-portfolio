Shader "Noddsay/Cave Butterfly Iridescence"
{
    Properties
    {
        _Glow ("Wing luminosity", Range(0,2)) = 0.2
        _Iridescence ("View angle sheen", Range(0,1)) = 0.18
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Butterfly"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Glow;
                float _Iridescence;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; half4 color:COLOR; half fog:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs pos=GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS=pos.positionCS; o.positionWS=pos.positionWS;
                o.normalWS=TransformObjectToWorldNormal(v.normalOS); o.color=v.color;
                o.fog=ComputeFogFactor(pos.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float3 viewDir=GetWorldSpaceNormalizeViewDir(i.positionWS);
                float facing=abs(dot(normalize(i.normalWS),viewDir));
                half3 colour=i.color.rgb;
                // Sheen shifts the already blue wing cells toward teal, while black veins and
                // charcoal margins stay dark. No texture alpha or doubled back-face triangles.
                half blueMask=saturate((colour.b-colour.r)*2.5);
                half3 sheen=half3(.002,.055,.08)*pow(1-facing,2)*_Iridescence*blueMask;
                colour=colour*(.65+_Glow)+sheen;
                return half4(MixFog(colour,i.fog),1);
            }
            ENDHLSL
        }
    }
}
