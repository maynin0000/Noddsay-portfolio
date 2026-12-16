Shader "Noddsay/MapSelection/Glacier Stream"
{
    Properties
    {
        _Deep ("Deep channel", Color) = (.075, .40, .54, 1)
        _Shoal ("Glacial shallows", Color) = (.28, .77, .82, 1)
        _Foam ("Whitewater", Color) = (.79, .94, 1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Deep, _Shoal, _Foam;
            CBUFFER_END
            struct Input { float3 p:POSITION; float2 uv:TEXCOORD0; half4 flow:COLOR; };
            struct Pixel { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 p:TEXCOORD1; half3 flow:TEXCOORD2; };
            Pixel vert(Input v){ Pixel o; o.pos=TransformObjectToHClip(v.p); o.p=v.p; o.uv=v.uv; o.flow=v.flow.rgb; return o; }
            half4 frag(Pixel i):SV_Target
            {
                float t=_Time.y;
                float2 p=i.p.xz;
                float wave=sin(p.y*3.9+p.x*1.5+t*2+sin(p.x*3.2))+ .55*sin(p.x*5.6-p.y*6.8-t*1.3);
                float shore=pow(abs(i.uv.x*2-1),1.6);
                half3 col=lerp(_Deep.rgb,_Shoal.rgb,saturate(.22+.58*shore+.061*wave+i.flow.g*.55));
                float threads=.5+.5*sin(i.uv.x*107+3*sin(i.uv.x*43)+sin(i.uv.y*1.7+t*3)*.9);
                float lace=smoothstep(.67,.99,threads)*(.42+.21*sin(i.uv.y*7+t*6+i.uv.x*24));
                float ripple=smoothstep(1.39,1.54,wave)*(.07+.17*shore);
                float eddy=smoothstep(.25,.85,i.flow.b)*smoothstep(.3,1.45,wave);
                float foam=saturate(i.flow.g*(.18+lace)+eddy*.64+ripple+.29*smoothstep(.94,1,shore));
                return half4(lerp(col,_Foam.rgb,foam),1);
            }
            ENDHLSL
        }
    }
}
