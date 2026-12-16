Shader "Noddsay/MapSelection/Quiet Sea"
{
    Properties
    {
        _Deep("Deep ocean", Color) = (.025,.255,.42,1)
        _Shallow("Coastal turquoise", Color) = (.035,.55,.59,1)
        _Horizon("Distant blue", Color) = (.13,.34,.51,1)
        [NoScaleOffset] _CloudsTex("Sky clouds", Cube) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; float2 local : TEXCOORD1; float3 normal : TEXCOORD2; };
            TEXTURECUBE(_CloudsTex); SAMPLER(sampler_CloudsTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Deep, _Shallow, _Horizon;
            CBUFFER_END
            Varyings vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                output.local = input.positionOS.xz;
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 a=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(hash(a),hash(a+float2(1,0)),f.x),lerp(hash(a+float2(0,1)),hash(a+1),f.x),f.y);
            }
            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.local;
                float distanceToCamera = distance(input.world, _WorldSpaceCameraPos);
                float time = _Time.y * .32;
                float broad = noise(uv * .043);
                // Shallow water surrounds the islands; the distant ocean stays blue.
                float riverCoast = length((uv-float2(-9,1))/float2(14,13));
                float desertCoast = length((uv-float2(18,15))/float2(17,14));
                float coastal = 1-smoothstep(.82,1.5,min(riverCoast,desertCoast)+broad*.12);
                half3 color = lerp(_Deep.rgb, _Shallow.rgb, coastal*.72 + broad*.07);

                // Small crossed swells move reflections, without painted white sine lines.
                float phaseA = dot(uv,float2(.85,.37)) + time;
                float phaseB = dot(uv,float2(-.42,1.35)) - time*.73 + broad*2;
                float phaseC = dot(uv,float2(1.9,-.7)) + time*.42;
                float rippleFade = 1-smoothstep(90,380,distanceToCamera);
                float2 slope = (float2(.85,.37)*cos(phaseA)*.028 + float2(-.42,1.35)*cos(phaseB)*.018
                    + float2(1.9,-.7)*cos(phaseC)*.008) * rippleFade;
                float3 normal = normalize(input.normal + float3(-slope.x,0,-slope.y)*.5);
                float3 view = normalize(_WorldSpaceCameraPos-input.world);
                float fresnel = pow(1-saturate(dot(normal,view)),4);
                float3 reflected = reflect(-view,normal);
                float angle = radians(15);
                reflected.xz = mul(float2x2(cos(angle),-sin(angle),sin(angle),cos(angle)),reflected.xz);
                reflected.y += .17;
                half cloud = SAMPLE_TEXTURECUBE_LOD(_CloudsTex,sampler_CloudsTex,reflected,3).r;
                half3 reflection = lerp(half3(.18,.43,.60),half3(.54,.66,.70),cloud*.18);
                color = lerp(color,reflection,fresnel*.12);
                float3 halfVector = normalize(view+normalize(float3(-.4,.8,-.25)));
                float glint = pow(saturate(dot(normal,halfVector)),180);
                color += half3(.34,.37,.31)*glint*.22*rippleFade;
                color += (normal.x+normal.z)*half3(.13,.19,.21)*rippleFade;
                color = lerp(color,_Horizon.rgb,smoothstep(80,500,distanceToCamera));
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
