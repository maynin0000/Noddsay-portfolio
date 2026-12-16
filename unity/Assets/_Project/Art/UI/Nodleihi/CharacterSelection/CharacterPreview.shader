Shader "Nodleihi/UI/Character Preview"
{
    Properties
    {
        [PerRendererData] _MainTex("Character render", 2D) = "white" {}
        _Color("Tint", Color) = (1,1,1,1)
        _RimColor("Soft silhouette light", Color) = (1,.97,.85,.22)
        _ShadowColor("Cast shadow", Color) = (.025,.045,.075,.52)
        _ShadowTex("Blurred silhouette", 2D) = "black" {}
        _ShadowReady("Shadow source ready", Float) = 0
        _StencilComp("Stencil Comparison", Float) = 8
        _Stencil("Stencil ID", Float) = 0
        _StencilOp("Stencil Operation", Float) = 0
        _StencilWriteMask("Stencil Write Mask", Float) = 255
        _StencilReadMask("Stencil Read Mask", Float) = 255
        _ColorMask("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct v2f { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; float2 local:TEXCOORD1; fixed4 color:COLOR; };
            sampler2D _MainTex, _ShadowTex;
            float4 _MainTex_TexelSize, _ClipRect;
            fixed4 _Color, _RimColor, _ShadowColor;
            half _ShadowReady;
            v2f vert(appdata v) { v2f o; o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.local=v.vertex.xy;o.color=v.color*_Color;return o; }
            half alphaAt(float2 uv) { return tex2D(_MainTex,uv).a; }
            half softAlpha(float2 uv,float2 radius)
            {
                half a=alphaAt(uv)*.2;
                a+=(alphaAt(uv+float2(radius.x,0))+alphaAt(uv-float2(radius.x,0))
                  +alphaAt(uv+float2(0,radius.y))+alphaAt(uv-float2(0,radius.y)))*.12;
                a+=(alphaAt(uv+radius)+alphaAt(uv-radius)
                  +alphaAt(uv+radius*float2(1,-1))+alphaAt(uv+radius*float2(-1,1)))*.08;
                return a;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float2 pixel=_MainTex_TexelSize.xy;
                half4 model=tex2D(_MainTex,i.uv);
                half shadow=tex2D(_ShadowTex,i.uv-float2(16,-20)*pixel).a*_ShadowColor.a*_ShadowReady;
                half edge=softAlpha(i.uv,pixel*4)*_RimColor.a;
                // Compose behind the actual alpha silhouette, preserving the transparent background.
                half a=edge+shadow*(1-edge);
                half3 rgb=_RimColor.rgb*edge+_ShadowColor.rgb*shadow*(1-edge);
                rgb=model.rgb*model.a+rgb*(1-model.a);
                a=model.a+a*(1-model.a);
                fixed4 colour=fixed4(rgb/max(a,.0001),a)*i.color;
                #ifdef UNITY_UI_CLIP_RECT
                colour.a*=UnityGet2DClipping(i.local,_ClipRect);
                #endif
                return colour;
            }
            ENDCG
        }
    }
}
