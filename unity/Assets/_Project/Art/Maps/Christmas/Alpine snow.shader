Shader "Noddsay/MapSelection/Alpine Snow"
{
    Properties
    {
        _Snow ("Moonlit snow", Color) = (.86, .93, 1, 1)
        _Slate ("Exposed granite", Color) = (.28, .34, .49, 1)
        _Ice ("Ice in crevices", Color) = (.40, .65, .77, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Snow, _Slate, _Ice;
            CBUFFER_END
            struct Input { float3 p:POSITION; float3 n:NORMAL; };
            struct Pixel { float4 pos:SV_POSITION; float3 p:TEXCOORD0; half3 normal:TEXCOORD1; float3 local:TEXCOORD2; };
            Pixel vert(Input v)
            {
                Pixel o; o.p=TransformObjectToWorld(v.p); o.pos=TransformWorldToHClip(o.p);
                o.normal=TransformObjectToWorldNormal(v.n); o.local=v.p; return o;
            }
            float hash(float3 p)
            {
                p = frac(p*.1031); p+=dot(p,p.yzx+33.33); return frac((p.x+p.y)*p.z);
            }
            float noise(float3 p)
            {
                float3 i=floor(p), t=frac(p); t=t*t*(3-2*t);
                return lerp(lerp(lerp(hash(i),hash(i+float3(1,0,0)),t.x),lerp(hash(i+float3(0,1,0)),hash(i+float3(1,1,0)),t.x),t.y),
                            lerp(lerp(hash(i+float3(0,0,1)),hash(i+float3(1,0,1)),t.x),lerp(hash(i+float3(0,1,1)),hash(i+1),t.x),t.y),t.z);
            }
            half4 frag(Pixel i):SV_Target
            {
                half3 n=normalize(i.normal);
                half3 face=normalize(cross(ddy(i.p),ddx(i.p)));
                n=normalize(lerp(n,face*(dot(face,n)<0?-1:1),.62));
                float vein=noise(i.p*1.9)+.35*noise(i.p*6.5);
                float drift=noise(i.p*.65);
                half cover=smoothstep(.44,.55,n.y+(drift-.5)*.28+(vein-.65)*.15);
                half stratum=smoothstep(.63,.94,noise(float3(i.p.x*.8,i.p.y*4+i.p.x*.58,i.p.z*.8)));
                half3 stone=lerp(_Slate.rgb*.70,_Ice.rgb, saturate(vein*.30+stratum*.20));
                stone *= .78 + .25 * smoothstep(.32,.7,noise(float3(i.p.x*1.7,i.p.y*8+i.p.z*.7,i.p.z*1.4)));
                half3 snow=_Snow.rgb*(.88+.16*drift+.055*vein);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p));
                half light=saturate(dot(n,sun.direction)) * lerp(.66,1,sun.shadowAttenuation);
                half3 illumination=half3(.39,.50,.72)+light*(half3(.42,.41,.40)+.26*sun.color);
                return half4(lerp(stone,snow,cover)*illumination,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
