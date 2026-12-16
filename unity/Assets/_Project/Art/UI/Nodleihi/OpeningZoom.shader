Shader "Noddsay/Nodleihi/OpeningZoom"
{
    Properties
    {
        [PerRendererData] _MainTex ("Video", 2D) = "white" {}
        _Progress ("White spread", Range(0,1)) = 0
        _Origin ("Origin and aspect", Vector) = (.05,.08,1.7778,0)
        _Mode ("Video surface", Float) = 0
        _EraseLogo ("Lift baked logo", Float) = 0
        _LogoRect ("Original logo bounds", Vector) = (.85,.104,.991,.243)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="False" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Progress;
            float4 _Origin;
            float _Mode, _EraseLogo;
            float4 _LogoRect;
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(cell), hash(cell + float2(1,0)), f.x),
                    lerp(hash(cell + float2(0,1)), hash(cell + 1), f.x), f.y);
            }
            v2f vert(appdata v)
            {
                v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                if (_Mode > .5)
                {
                    fixed4 movie = tex2D(_MainTex, i.uv);
                    if (_EraseLogo < .5) return movie * i.color;
                    float2 inside = min(i.uv - _LogoRect.xy, _LogoRect.zw - i.uv);
                    float mask = smoothstep(0, .009, min(inside.x, inside.y));
                    if (mask <= 0) return movie * i.color;
                    // Continue unobstructed river at the same depth, preserving the scale of its ripples.
                    fixed4 water = tex2D(_MainTex, float2(i.uv.x - .79, i.uv.y));
                    return lerp(movie, water, mask) * i.color;
                }
                float2 aspect = float2(_Origin.z, 1);
                float2 p = i.uv * aspect;
                float2 origin = _Origin.xy * aspect;
                float2 farCorner = max(_Origin.xy, 1 - _Origin.xy) * aspect;
                float reach = (length(farCorner) + .85) * _Progress;
                float2 cell = floor(p / .30);
                float alpha = 0, density = 0;
                // Overlapping rounded puffs grow in a wave from the Skip button, with soft volume at the rim.
                [unroll] for (int y = -1; y <= 1; y++)
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    float2 id = cell + float2(x,y);
                    float random = hash(id);
                    float2 centre = (id + .5 + float2(hash(id + 7.1) - .5, random - .5) * .45) * .30;
                    centre += float2(.018, .03) * sin(_Progress * 3 + random * 6);
                    float grow = smoothstep(0, .46, reach - length(centre - origin));
                    float radius = (.245 + random * .075) * grow;
                    float distance = length(p - centre);
                    float puff = smoothstep(.035, -.025, distance - radius) * grow;
                    alpha = max(alpha, puff);
                    density += exp(-distance * distance / max(.001, radius * radius * .65)) * grow;
                }
                float shade = lerp(.93, 1, smoothstep(.2, .85, density));
                float finish = smoothstep(.90, 1, _Progress);
                alpha = lerp(alpha, 1, finish); shade = lerp(shade, 1, finish);
                return fixed4(shade, shade, min(1, shade + .014), alpha * i.color.a);
            }
            ENDCG
        }
    }
}
