Shader "Nodleihi/Character Studio"
{
    Properties
    {
        _BaseMap("Character texture", 2D) = "white" {}
        _BaseColor("Character colour", Color) = (1,1,1,1)
        [Normal] _BumpMap("Character surface detail", 2D) = "bump" {}
        _BumpScale("Surface detail strength", Range(0,1)) = .65
        _Cutoff("Alpha cutoff", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float4 tangentOS:TANGENT; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 normalVS:TEXCOORD0; float2 uv:TEXCOORD1; float4 tangentVS:TEXCOORD2; };
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; half4 _BaseColor; half _Cutoff, _BumpScale;
            CBUFFER_END
            Varyings vert(Attributes v)
            {
                Varyings o; o.positionCS=TransformObjectToHClip(v.positionOS.xyz);
                o.normalVS=mul((float3x3)UNITY_MATRIX_V,TransformObjectToWorldNormal(v.normalOS));
                o.tangentVS=float4(mul((float3x3)UNITY_MATRIX_V,TransformObjectToWorldDir(v.tangentOS.xyz)),v.tangentOS.w*GetOddNegativeScale());
                o.uv=TRANSFORM_TEX(v.uv,_BaseMap);return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                half4 base=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv)*_BaseColor;
                clip(base.a-_Cutoff);
                half3 n=normalize(i.normalVS);
                if (_BumpScale>0 && dot(i.tangentVS.xyz,i.tangentVS.xyz)>.01)
                {
                    half3 t=normalize(i.tangentVS.xyz);
                    half3 b=normalize(cross(n,t))*i.tangentVS.w;
                    half3 detail=UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv),_BumpScale);
                    n=normalize(t*detail.x+b*detail.y+n*detail.z);
                }
                half key=saturate(dot(n,normalize(half3(-.55,.7,1))));
                half fill=saturate(dot(n,normalize(half3(.7,.15,1))));
                // Directional contrast and original normal detail restore the sculpted surfaces.
                half light=.36+.69*key+.18*fill+.07*saturate(n.y*.5+.5);
                half highlight=pow(saturate(dot(n,normalize(half3(-.25,.4,1)))),24)*.045;
                half rim=pow(1-saturate(n.z),3)*.10;
                half luma=dot(base.rgb,half3(.2126,.7152,.0722));
                half3 albedo=max(0,lerp(luma.xxx,base.rgb,.97));
                half3 lit=albedo*(light+rim)+half3(1,.97,.90)*highlight;
                // Roll highlights off before the LDR preview target; preserve white fabric detail and hue.
                half peak=max(lit.r,max(lit.g,lit.b));
                half shoulder=.75+.25*(1-exp(-max(0,peak-.75)*2));
                lit*=peak>.75?shoulder/max(peak,.001):1;
                return half4(lit,1);
            }
            ENDHLSL
        }
    }
}
