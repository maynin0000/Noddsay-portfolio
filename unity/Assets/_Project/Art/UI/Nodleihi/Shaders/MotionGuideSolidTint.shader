Shader "Nodleihi/UI/Motion Guide Solid Tint"
{
    // Recolours the baked white/grey motion-guide mannequins with the vertex colour (RawImage.color) and undoes
    // the ~86 % alpha baked into the atlas pages, so the figure reads as a solid, opaque colour over the race.
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _AlphaBoost ("Alpha boost (baked body alpha 219/255 -> opaque)", Range(1, 3)) = 1.17
        _ShadeFloor ("Darkest shade (grey figure / shadows)", Range(0, 1)) = .35
        _Gain ("Brightness gain (white figure -> full tint)", Range(1, 2)) = 1.8
        _Gloss ("Highlight strength", Range(0, 1)) = .3
        _OutlineColor ("Outline colour", Color) = (.16, 0, .12, 1)
        _OutlineTexels ("Outline width (atlas texels, keep within the 2-texel cell padding)", Range(0, 2)) = 2
        _StencilComp ("Stencil comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil operation", Float) = 0
        _StencilWriteMask ("Stencil write mask", Float) = 255
        _StencilReadMask ("Stencil read mask", Float) = 255
        _ColorMask ("Colour mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Alpha clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="False" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 local : TEXCOORD1; };
            sampler2D _MainTex;
            float4 _MainTex_ST, _MainTex_TexelSize, _ClipRect, _OutlineColor;
            float _AlphaBoost, _ShadeFloor, _Gain, _Gloss, _OutlineTexels;
            v2f vert(appdata v)
            {
                v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.local = v.vertex.xy; o.color = v.color; return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float4 tex = tex2D(_MainTex, i.uv);
                // Keep the mannequin's 3D shading as brightness only; the hue comes entirely from the tint.
                float lum = saturate(Luminance(tex.rgb));
                float shade = lerp(_ShadeFloor, 1, saturate(lum * _Gain));
                float3 rgb = lerp(i.color.rgb * shade, 1, pow(lum, 16) * _Gloss);
                float body = saturate(tex.a * _AlphaBoost);
                // Text-like outline: the silhouette grown by a few texels, drawn in a dark colour behind the body.
                float2 d = _MainTex_TexelSize.xy * _OutlineTexels;
                float ring = 0;
                ring = max(ring, tex2D(_MainTex, i.uv + float2( d.x, 0)).a);
                ring = max(ring, tex2D(_MainTex, i.uv + float2(-d.x, 0)).a);
                ring = max(ring, tex2D(_MainTex, i.uv + float2(0,  d.y)).a);
                ring = max(ring, tex2D(_MainTex, i.uv + float2(0, -d.y)).a);
                ring = max(ring, tex2D(_MainTex, i.uv + d * .7071).a);
                ring = max(ring, tex2D(_MainTex, i.uv - d * .7071).a);
                ring = max(ring, tex2D(_MainTex, i.uv + float2(d.x, -d.y) * .7071).a);
                ring = max(ring, tex2D(_MainTex, i.uv + float2(-d.x, d.y) * .7071).a);
                ring = saturate(ring * _AlphaBoost) * _OutlineColor.a;
                float alpha = max(body, ring);
                rgb = lerp(_OutlineColor.rgb, rgb, alpha > 0 ? body / alpha : 0);
                float4 col = float4(rgb, alpha * i.color.a);
                #ifdef UNITY_UI_CLIP_RECT
                    col.a *= UnityGet2DClipping(i.local, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(col.a - .001);
                #endif
                return col;
            }
            ENDCG
        }
    }
}
