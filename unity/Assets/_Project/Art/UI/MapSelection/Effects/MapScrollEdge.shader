Shader "Noddsay/UI/Map Scroll Edge"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _Color("Tint", Color) = (1,1,1,1)
        _EdgeRange("Viewport bottom, top, feather, radius", Vector) = (0,1,0,0)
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

            struct Attributes { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 screen : TEXCOORD1;
                half4 mask : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            sampler2D _MainTex;
            fixed4 _Color, _TextureSampleAdd;
            float4 _ClipRect, _EdgeRange;
            float _UIMaskSoftnessX, _UIMaskSoftnessY;

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.screen = ComputeScreenPos(o.vertex);
                o.color = v.color * _Color;
                o.uv = v.uv;
                float2 pixelSize = o.vertex.w;
                pixelSize /= abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 clipRect = clamp(_ClipRect, -2e10, 2e10);
                o.mask = half4(v.vertex.xy * 2 - clipRect.xy - clipRect.zw,
                    .25 / (.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return o;
            }

            fixed4 frag(Varyings i) : SV_Target
            {
                float screenY = i.screen.y / i.screen.w;
                float edgeDistance = min(screenY - _EdgeRange.x, _EdgeRange.y - screenY);
                float weight = _EdgeRange.z > 0 ? 1 - smoothstep(0, _EdgeRange.z, edgeDistance) : 0;
                float radius = weight * _EdgeRange.w;
                // Derivatives keep the blur in screen pixels even when a thumbnail is scaled or sliced.
                float2 dx = ddx(i.uv) * radius;
                float2 dy = ddy(i.uv) * radius;
                half4 color = tex2D(_MainTex, i.uv) * .25;
                color += (tex2D(_MainTex, i.uv + dx) + tex2D(_MainTex, i.uv - dx)
                    + tex2D(_MainTex, i.uv + dy) + tex2D(_MainTex, i.uv - dy)) * .125;
                color += (tex2D(_MainTex, i.uv + dx + dy) + tex2D(_MainTex, i.uv + dx - dy)
                    + tex2D(_MainTex, i.uv - dx + dy) + tex2D(_MainTex, i.uv - dx - dy)) * .0625;
                color = (color + _TextureSampleAdd) * i.color;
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
