Shader "Noddsay/MapSelection/Local Cubemap Sky"
{
    Properties
    {
        [NoScaleOffset] _Tex("AllSky cubemap", Cube) = "grey" {}
        _Tint("Tint", Color) = (.5,.5,.5,1)
        _Exposure("Exposure", Range(0,4)) = 1
        _Stars("Starlight", Range(0,1)) = 0
        _Rotation("Rotation", Range(0,360)) = 0
        _HorizonLift("Match the curved ocean horizon", Range(0,.5)) = .18
        [Header(Second sky, faded in by MapDioramaRig while a destination is selected)]
        [NoScaleOffset] _BlendTex("Fade-in cubemap", Cube) = "grey" {}
        _BlendTint("Fade-in tint", Color) = (.5,.5,.5,1)
        _BlendExposure("Fade-in exposure", Range(0,4)) = 1
        _BlendStars("Fade-in starlight", Range(0,1)) = 0
        _BlendRotation("Fade-in rotation", Range(0,360)) = 0
        _BlendHorizonLift("Fade-in horizon lift", Range(0,.5)) = .18
        _Blend("Fade", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            samplerCUBE _Tex, _BlendTex;
            half4 _Tex_HDR, _BlendTex_HDR, _Tint, _BlendTint;
            half _Exposure, _Stars, _BlendExposure, _BlendStars, _Blend;
            float _Rotation, _HorizonLift, _BlendRotation, _BlendHorizonLift;
            struct V { float4 position:SV_POSITION; float3 direction:TEXCOORD0; };
            V vert(float4 vertex:POSITION)
            {
                V o; o.position=UnityObjectToClipPos(vertex); o.direction=vertex.xyz; return o;
            }
            half3 Sky(samplerCUBE cube, half4 decode, float3 direction, half4 tint, half exposure, half stars, float rotation, float lift)
            {
                direction.y+=lift;
                float angle=radians(rotation);
                direction.xz=mul(float2x2(cos(angle),-sin(angle),sin(angle),cos(angle)),direction.xz);
                half3 sky=DecodeHDR(texCUBE(cube,direction),decode);
                sky *= tint.rgb * unity_ColorSpaceDouble.rgb * exposure;
                if (stars > 0)
                {
                    float3 ray = normalize(direction);
                    float2 cell = float2(atan2(ray.x, ray.z), asin(ray.y)) * 64;
                    float2 id = floor(cell);
                    float seed = frac(sin(dot(id, float2(23.17, 47.13))) * 4375.27);
                    float2 center = .22 + .56 * frac(float2(seed * 73.1, seed * 39.7));
                    float radius = lerp(.035, .085, frac(seed * 137.2));
                    float dist = length(frac(cell) - center);
                    float star = 1 - smoothstep(radius * .25, radius + min(.1, .5 * length(fwidth(cell))), dist);
                    sky += half3(.73, .85, 1) * star * step(.89, seed) * lerp(.28, 1, frac(seed * 137.2)) * stars;
                }
                return sky;
            }
            half4 frag(V i):SV_Target
            {
                float3 direction=normalize(i.direction);
                half3 sky=Sky(_Tex,_Tex_HDR,direction,_Tint,_Exposure,_Stars,_Rotation,_HorizonLift);
                if (_Blend > 0)
                    sky=lerp(sky,Sky(_BlendTex,_BlendTex_HDR,direction,_BlendTint,_BlendExposure,_BlendStars,_BlendRotation,_BlendHorizonLift),_Blend);
                return half4(sky, 1);
            }
            ENDCG
        }
    }
}
