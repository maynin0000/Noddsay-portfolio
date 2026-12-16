Shader "noddsay/UI/Race Rank Text"
{
    Properties
    {
        _MainTex ("Font Atlas", 2D) = "white" {}
        _FaceColor ("Face Colour", Color) = (1,1,1,1)
        _FaceDilate ("Face Dilate", Range(-1,1)) = 0
        _OutlineColor ("Outline Colour", Color) = (.08,.055,.025,1)
        _OutlinePixels ("Outline Width (screen pixels)", Range(0,6)) = 2
        _BevelPixels ("Inner Bevel Width (screen pixels)", Range(0,4)) = 1.25
        _BevelStrength ("Inner Bevel Strength", Range(0,1)) = .42
        _BevelHighlight ("Bevel Highlight Colour", Color) = (1,1,1,1)
        _BevelShadow ("Bevel Shadow Tint", Color) = (.35,.35,.35,1)
        _LightDirection ("Bevel Light Direction", Vector) = (-.4,.8,0,0)
        _ShadowColor ("Depth Colour", Color) = (.08,.045,.015,.8)
        _ShadowOffset ("Depth Offset (screen pixels)", Vector) = (.6,-1.2,0,0)

        // TMP uses these properties to identify an SDF material and reserve atlas padding.
        [HideInInspector] _OutlineWidth ("Atlas Padding", Float) = 0
        [HideInInspector] _OutlineSoftness ("Softness", Float) = 0
        [HideInInspector] _WeightNormal ("Normal Weight", Float) = 0
        [HideInInspector] _WeightBold ("Bold Weight", Float) = .5
        [HideInInspector] _ShaderFlags ("Flags", Float) = 0
        [HideInInspector] _ScaleRatioA ("Scale Ratio A", Float) = 1
        [HideInInspector] _ScaleRatioB ("Scale Ratio B", Float) = 1
        [HideInInspector] _ScaleRatioC ("Scale Ratio C", Float) = 1
        [HideInInspector] _GradientScale ("Gradient Scale", Float) = 5
        [HideInInspector] _TextureWidth ("Atlas Width", Float) = 512
        [HideInInspector] _TextureHeight ("Atlas Height", Float) = 512
        [HideInInspector] _VertexOffsetX ("Vertex Offset X", Float) = 0
        [HideInInspector] _VertexOffsetY ("Vertex Offset Y", Float) = 0
        [HideInInspector] _ClipRect ("Clip Rect", Vector) = (-32767,-32767,32767,32767)
        [HideInInspector] _MaskSoftnessX ("Mask Softness X", Float) = 0
        [HideInInspector] _MaskSoftnessY ("Mask Softness Y", Float) = 0
        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _CullMode ("Cull Mode", Float) = 0
        [HideInInspector] _ColorMask ("Colour Mask", Float) = 15
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull [_CullMode]
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize, _FaceColor, _OutlineColor, _ShadowColor, _ShadowOffset, _LightDirection, _ClipRect, _BevelHighlight, _BevelShadow;
            float _FaceDilate, _WeightNormal, _WeightBold, _ScaleRatioA;
            float _OutlinePixels, _BevelPixels, _BevelStrength, _VertexOffsetX, _VertexOffsetY;
            float _MaskSoftnessX, _MaskSoftnessY, _UIMaskSoftnessX, _UIMaskSoftnessY;
            int _UIVertexColorAlwaysGammaSpace;

            struct AppData
            {
                float4 vertex : POSITION;
                fixed4 colour : COLOR;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 vertex : SV_POSITION;
                fixed4 colour : COLOR;
                float2 uv : TEXCOORD0;
                float4 mask : TEXCOORD1;
                float weight : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(AppData input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                input.vertex.xy += float2(_VertexOffsetX, _VertexOffsetY);
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv.xy;
                output.colour = input.colour;
                if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace()) output.colour.rgb = UIGammaToLinear(output.colour.rgb);
                float bold = step(input.uv.w, 0);
                output.weight = (lerp(_WeightNormal, _WeightBold, bold) / 4 + _FaceDilate) * _ScaleRatioA * .5;
                float2 pixelSize = output.vertex.w / abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 clipRect = clamp(_ClipRect, -2e10, 2e10);
                float2 softness = max(float2(_UIMaskSoftnessX, _UIMaskSoftnessY), float2(_MaskSoftnessX, _MaskSoftnessY));
                output.mask = float4(input.vertex.xy * 2 - clipRect.xy - clipRect.zw, .25 / (.25 * softness + abs(pixelSize)));
                return output;
            }

            // Convert atlas SDF distance into screen pixels. Font/suffix size cancels out here.
            float PixelDistance(float sdf, float weight)
            {
                float2 gradient = float2(ddx(sdf), ddy(sdf));
                return (sdf - .5 + weight) / max(length(gradient), .0001);
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float sdf = tex2D(_MainTex, input.uv).a;
                float distance = PixelDistance(sdf, input.weight);
                float face = saturate(distance + .5);
                float edge = saturate(distance + _OutlinePixels + .5);
                float2 texel = _MainTex_TexelSize.xy;
                float2 normal = -float2(
                    tex2D(_MainTex, input.uv + float2(texel.x, 0)).a - tex2D(_MainTex, input.uv - float2(texel.x, 0)).a,
                    tex2D(_MainTex, input.uv + float2(0, texel.y)).a - tex2D(_MainTex, input.uv - float2(0, texel.y)).a);
                normal /= max(length(normal), .0001);
                float light = dot(normal, _LightDirection.xy / max(length(_LightDirection.xy), .0001));
                float bevel = (1 - smoothstep(0, max(_BevelPixels, .0001), max(distance, 0))) * _BevelStrength;
                fixed4 fill = input.colour * _FaceColor;
                fill.rgb = lerp(fill.rgb, light > 0 ? _BevelHighlight.rgb : fill.rgb * _BevelShadow.rgb, abs(light) * bevel);
                fixed4 colour = lerp(fixed4(_OutlineColor.rgb, _OutlineColor.a * fill.a), fill, face);
                colour.a *= edge;
                colour.rgb *= colour.a;

                float2 uvPerPixel = float2(length(ddx(input.uv)), length(ddy(input.uv)));
                float shadowSdf = tex2D(_MainTex, input.uv - _ShadowOffset.xy * uvPerPixel).a;
                float shadow = saturate(PixelDistance(shadowSdf, input.weight) + _OutlinePixels + .5) * _ShadowColor.a * fill.a;
                colour += fixed4(_ShadowColor.rgb * shadow, shadow) * (1 - colour.a);
                #ifdef UNITY_UI_CLIP_RECT
                    float2 mask = saturate((_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
                    colour *= mask.x * mask.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(colour.a - .001);
                #endif
                return colour;
            }
            ENDCG
        }
    }
}
