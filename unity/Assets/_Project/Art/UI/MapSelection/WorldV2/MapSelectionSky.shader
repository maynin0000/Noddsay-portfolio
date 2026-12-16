Shader "Noddsay/MapSelection/World Sky"
{
    Properties { _Horizon("Horizon",Color)=(.62,.87,.91,1) _Zenith("Zenith",Color)=(.10,.52,.76,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Opaque" }
        Pass
        {
            Cull Front ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A {float4 positionOS:POSITION;};
            struct V {float4 positionCS:SV_POSITION;float3 direction:TEXCOORD0;};
            CBUFFER_START(UnityPerMaterial)
            half4 _Horizon, _Zenith;
            CBUFFER_END
            V vert(A i){V o;o.positionCS=TransformObjectToHClip(i.positionOS.xyz);o.direction=i.positionOS.xyz;return o;}
            half4 frag(V i):SV_Target
            {
                float3 d=normalize(i.direction);
                float h=saturate(d.y*1.4);
                half3 c=lerp(_Horizon.rgb,_Zenith.rgb,pow(h,.65));
                float sun=saturate(dot(d,normalize(float3(-.55,.6,-.5))));
                c+=half3(1,.70,.30)*pow(sun,100)*.35;
                c+=half3(1,.85,.52)*pow(sun,900)*.55;
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
