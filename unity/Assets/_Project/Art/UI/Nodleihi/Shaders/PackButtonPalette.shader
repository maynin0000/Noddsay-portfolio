Shader "Nodleihi/UI/Pack Button Palette"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _Color("Tint", Color) = (1,1,1,1)
        _ShadowColor("Bevel Shadow", Color) = (.72,.64,.47,1)
        _FaceColor("Button Face", Color) = (1,.96,.86,1)
        _HighlightColor("Bevel Highlight", Color) = (1,.99,.95,1)
        _LuminanceRange("Source Luminance Min, Max", Vector) = (.35,.85,0,0)
        _StencilComp("Stencil Comparison", Float) = 8
        _Stencil("Stencil ID", Float) = 0
        _StencilOp("Stencil Operation", Float) = 0
        _StencilWriteMask("Stencil Write Mask", Float) = 255
        _StencilReadMask("Stencil Read Mask", Float) = 255
        _ColorMask("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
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

            struct Attributes
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                half4 mask : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            sampler2D _MainTex;
            float4 _MainTex_ST, _ClipRect, _LuminanceRange;
            fixed4 _Color, _TextureSampleAdd;
            half4 _ShadowColor, _FaceColor, _HighlightColor;
            float _UIMaskSoftnessX, _UIMaskSoftnessY;

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.color = v.color * _Color;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                float2 pixelSize = o.vertex.w;
                pixelSize /= abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 clipRect = clamp(_ClipRect, -2e10, 2e10);
                o.mask = half4(v.vertex.xy * 2 - clipRect.xy - clipRect.zw,
                    .25 / (.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return o;
            }

            fixed4 frag(Varyings i) : SV_Target
            {
                half4 source = tex2D(_MainTex, i.uv) + _TextureSampleAdd;
                half3 sourceRgb = source.rgb;
                // Measure the source artwork in sRGB in both project colour spaces. The palette
                // remains in the render colour space, so material colours keep their usual meaning.
                #ifndef UNITY_COLORSPACE_GAMMA
                sourceRgb = LinearToGammaSpace(sourceRgb);
                #endif
                half luminance = dot(sourceRgb, half3(.2126,.7152,.0722));
                half tone = saturate((luminance - _LuminanceRange.x)
                    / max(_LuminanceRange.y - _LuminanceRange.x, .001));
                // The original sprite supplies the bevel and highlights; no silhouette is redrawn.
                half3 palette = lerp(_ShadowColor.rgb, _FaceColor.rgb, saturate(tone / .65));
                palette = lerp(palette, _HighlightColor.rgb, saturate((tone - .65) / .35));
                half4 color = half4(palette, source.a) * i.color;
                #ifdef UNITY_UI_CLIP_RECT
                half2 softMask = saturate((_ClipRect.zw - _ClipRect.xy - abs(i.mask.xy)) * i.mask.zw);
                color.a *= softMask.x * softMask.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - .001);
                #endif
                return color;
            }
            ENDCG
        }
    }
}
