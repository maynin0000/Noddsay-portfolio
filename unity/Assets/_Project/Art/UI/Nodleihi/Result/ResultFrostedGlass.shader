Shader "Nodleihi/UI/Result Frosted Glass"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _Color("Tint", Color) = (1,1,1,1)
        _SceneTex("Backdrop", 2D) = "white" {}
        _TintTop("Top pigment (sRGB)", Vector) = (1,.76,.32,1)
        _TintBottom("Bottom pigment (sRGB)", Vector) = (1,.93,.70,1)
        _BaseGamma("Backdrop base (sRGB)", Vector) = (.94,.97,1,1)
        _EdgeColor("Edge reflection (sRGB)", Vector) = (1,.97,.78,1)
        _SceneOpacity("Backdrop opacity", Float) = .82
        _Frost("Frost pigment", Range(0,1)) = .44
        _BlurPixels("Blur radius", Float) = 12
        _Radius("Corner radius in canvas units", Float) = 18
        _Kind("Surface 0, rim 1, paper 2", Float) = 0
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
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float4 uv : TEXCOORD0;
                half4 mask : TEXCOORD1;
                float4 screen : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            sampler2D _MainTex, _SceneTex;
            float4 _MainTex_ST, _ClipRect, _TintTop, _TintBottom, _BaseGamma, _EdgeColor;
            float _SceneOpacity, _Frost, _BlurPixels, _Radius, _Kind;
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
                o.uv = v.uv;
                o.screen = ComputeScreenPos(o.vertex);
                float2 pixelSize = o.vertex.w;
                pixelSize /= abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 clipRect = clamp(_ClipRect, -2e10, 2e10);
                o.mask = half4(v.vertex.xy * 2 - clipRect.xy - clipRect.zw,
                    .25 / (.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return o;
            }

            fixed4 frag(Varyings i) : SV_Target
            {
                float2 size = max(i.uv.zw, float2(1,1));
                float2 localPos = (i.uv.xy - .5) * size;
                float radius = min(_Radius, min(size.x,size.y) * .5);
                float2 q = abs(localPos) - size * .5 + radius;
                float distance = length(max(q,0)) + min(max(q.x,q.y),0) - radius;
                float aa = max(fwidth(distance), .35);
                float inside = 1 - smoothstep(-aa, aa, distance);
                float2 normal = q.x > q.y ? float2(sign(localPos.x),0) : float2(0,sign(localPos.y));
                if(q.x > 0 && q.y > 0) normal = normalize(max(q, .001)) * sign(localPos);
                float reflection = pow(saturate(dot(normal, normalize(float2(-.65,1)))), 5);
                float rim = exp(-abs(distance + .65) * 1.65);
                float innerRim = exp(-abs(distance + 2.35) * .80) * .35;
                half3 gamma;
                half alpha;
                if (_Kind > .5 && _Kind < 1.5)
                {
                    float glow = exp(-max(distance,0) * .40) * step(0,distance) * .22;
                    gamma = lerp(_EdgeColor.rgb, half3(1,1,.99), reflection);
                    alpha = saturate((rim + innerRim + glow) * i.color.a * 1.8);
                }
                else
                {
                    float2 uv = i.screen.xy / i.screen.w;
                    float2 blur = _BlurPixels / _ScreenParams.xy;
                    half3 backdrop = tex2D(_SceneTex, uv).rgb * 4;
                    backdrop += (tex2D(_SceneTex, uv + float2(blur.x,0)).rgb + tex2D(_SceneTex, uv - float2(blur.x,0)).rgb + tex2D(_SceneTex, uv + float2(0,blur.y)).rgb + tex2D(_SceneTex, uv - float2(0,blur.y)).rgb) * 2;
                    backdrop += tex2D(_SceneTex, uv + blur).rgb + tex2D(_SceneTex, uv - blur).rgb + tex2D(_SceneTex, uv + float2(blur.x,-blur.y)).rgb + tex2D(_SceneTex, uv + float2(-blur.x,blur.y)).rgb;
                    backdrop /= 16;
                    #ifndef UNITY_COLORSPACE_GAMMA
                    backdrop = LinearToGammaSpace(backdrop);
                    #endif
                    backdrop = lerp(_BaseGamma.rgb, backdrop, _SceneOpacity);
                    half fogLuma = dot(backdrop, half3(.2126,.7152,.0722));
                    backdrop = lerp(fogLuma.xxx, backdrop, .28);
                    half3 pigment = lerp(_TintBottom.rgb, _TintTop.rgb, saturate(i.uv.y));
                    gamma = _Kind > 1.5 ? pigment : lerp(backdrop, pigment, _Frost);
                    float sheen = exp(-abs(distance + 3.0) * .34) * (.05 + reflection * .20);
                    gamma = lerp(gamma, half3(1,.99,.91), sheen);
                    alpha = inside * i.color.a;
                    float2 shifted = localPos - float2(1.2,-2.8);
                    float2 sq = abs(shifted) - size * .5 + radius;
                    float shadowD = length(max(sq,0)) + min(max(sq.x,sq.y),0) - radius;
                    float shadow = exp(-max(shadowD,0) * .36) * (1 - inside) * .14 * i.color.a;
                    if(alpha < .001) gamma = half3(.19,.13,.07);
                    alpha = max(alpha,shadow);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                gamma = GammaToLinearSpace(saturate(gamma));
                #endif
                half4 color = half4(gamma, alpha);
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
