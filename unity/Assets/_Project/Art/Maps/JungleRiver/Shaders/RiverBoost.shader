Shader "Noddsay/Gameplay/River Boost Field"
{
    Properties
    {
        _Direction ("Direction: green +1, red -1", Float) = 1
        _Clock ("Animation clock", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+30" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Direction, _Clock;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 flow : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half fog : TEXCOORD1; float2 flow : TEXCOORD2; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.flow = input.flow;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }
            // Premultiplied layers preserve the hue of the filled arrows while the glow
            // remains translucent over the river. Large HDR multipliers wash out gradients.
            void Layer(inout float3 rgb, inout float alpha, float3 color, float coverage)
            {
                coverage = saturate(coverage);
                rgb = color * coverage + rgb * (1 - coverage);
                alpha = coverage + alpha * (1 - coverage);
            }

            float ChamferBox(float2 p, float halfWidth, float cut)
            {
                float2 a = abs(p);
                return max(max(a.x, a.y) - halfWidth, (a.x + a.y - 2 * halfWidth + cut) * .70710678);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2 - 1;
                float2 a = abs(p);
                // These dimensions come directly from the approved preview: 218px frame
                // half-width, 20px chamfer, 154px arrow half-span and 110.88px arrow spacing.
                const float unit = .94 / 218;
                const float span = 154 * unit;
                const float spacing = 110.88 * unit;
                const float first = -164.3488 * unit;
                float reverse = step(_Direction, 0);
                // Forward (downstream) is green, reverse (upstream) is red.
                float3 warm = SRGBToLinear(lerp(float3(.30,.88,.36), float3(1,.12,.12), reverse));
                float3 edgeColor = SRGBToLinear(lerp(float3(.88,1,.88), float3(1,.88,.88), reverse));
                float3 gradientTop = SRGBToLinear(lerp(float3(.80,1,.78), float3(1,.72,.70), reverse));
                float3 gradientMid = SRGBToLinear(lerp(float3(.45,.92,.40), float3(1,.32,.30), reverse));
                float3 gradientBottom = SRGBToLinear(lerp(float3(.12,.70,.22), float3(.88,.06,.06), reverse));
                float sd = ChamferBox(p, .94, 20 * unit);
                float aa = max(fwidth(sd), .001);
                float inside = 1 - smoothstep(-aa, aa, sd);
                float3 rgb = 0;
                float alpha = 0;
                // Transparent warm tint, thin double trace and brighter corner brackets.
                Layer(rgb, alpha, warm, inside * .09);
                Layer(rgb, alpha, warm * 1.1, exp(-sd * sd / .0018) * .18);
                float innerSd = ChamferBox(p, 209 * unit, 17 * unit);
                float inner = 1 - smoothstep(.5 * unit, .5 * unit + aa, abs(innerSd));
                Layer(rgb, alpha, edgeColor, inner * .22);
                float border = 1 - smoothstep(1.2 * unit, 1.2 * unit + aa, abs(sd));
                Layer(rgb, alpha, edgeColor * 1.03, border * .86);
                float corners = (1 - smoothstep(2.5 * unit, 2.5 * unit + aa, abs(sd)))
                    * smoothstep(171 * unit, 173 * unit, min(a.x, a.y));
                Layer(rgb, alpha, edgeColor * 1.08, corners);

                float2 flow = input.flow * 2 - 1;
                float arrowX = abs(flow.x);
                float oriented = flow.y * _Direction;
                // The original preview's gradient runs across each chevron's arms.
                float crossGradient = saturate((flow.x * _Direction / span + 1) * .5);
                float3 fill = crossGradient < .36
                    ? lerp(gradientTop, gradientMid, crossGradient / .36)
                    : lerp(gradientMid, gradientBottom, (crossGradient - .36) / .64);
                [unroll]
                for (int i = 0; i < 3; i++)
                {
                    float start = first + i * spacing;
                    // Filled six-vertex chevron, including its flat end caps, rather than a thin V stroke.
                    float band = (abs(oriented - start + arrowX * .448 - 87.9648 * unit) - 18.9728 * unit) / 1.09527;
                    float d = max(band, arrowX - span);
                    float edgeAA = max(fwidth(d), .001);
                    float shape = (1 - smoothstep(-edgeAA, edgeAA, d)) * inside;
                    float beat = pow(saturate(1 - abs(frac(_Clock * 1.1 - i * .24) - .48) * 2), 2);
                    float sigma = (.035 + beat * .018);
                    float outside = max(d, 0);
                    Layer(rgb, alpha, warm * 1.15, exp(-outside * outside / (2 * sigma * sigma)) * (.25 + beat * .12));
                    // A soft colored highlight travels downstream (upstream on the red tile).
                    // The base light-to-deep green / pink-to-red gradient remains visible beneath it.
                    float sweepPosition = lerp(-1.05, 1.05, frac(_Clock * .65));
                    float sweep = exp(-pow((oriented - sweepPosition) / .19, 2));
                    float3 movingFill = lerp(fill, gradientTop, sweep * .22);
                    movingFill = lerp(movingFill, edgeColor, beat * .28);
                    Layer(rgb, alpha, movingFill, shape * (.84 + beat * .16));
                    float outline = 1 - smoothstep(1.2 * unit, 1.2 * unit + edgeAA, abs(d));
                    Layer(rgb, alpha, edgeColor * 1.05, outline);
                }
                // Fade premultiplied color into fog without introducing an opaque fog rectangle.
                rgb = MixFog(rgb / max(alpha, .0001), input.fog) * alpha;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
