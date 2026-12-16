Shader "Noddsay/MapSelection/Mystery Fog"
{
    Properties { _BaseColor("Mist",Color)=(.98,1.04,1.12,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest Always Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            struct A {float4 positionOS:POSITION;};
            struct V {float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;};
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            CBUFFER_END
            V vert(A i)
            {
                V o;o.positionWS=TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.positionWS);return o;
            }
            float hash(float3 p)
            {
                p=frac(p*.1031);p+=dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }
            float noise(float3 p)
            {
                float3 cell=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(lerp(hash(cell),hash(cell+float3(1,0,0)),f.x),
                    lerp(hash(cell+float3(0,1,0)),hash(cell+float3(1,1,0)),f.x),f.y),
                    lerp(lerp(hash(cell+float3(0,0,1)),hash(cell+float3(1,0,1)),f.x),
                    lerp(hash(cell+float3(0,1,1)),hash(cell+float3(1,1,1)),f.x),f.y),f.z);
            }
            float density(float3 p)
            {
                // Broad overlapping masses define the irregular mist boundary; noise erodes it.
                float body=min(length((p-float3(-.18,-.05,-.05))/float3(.29,.30,.32)),
                    length((p-float3(.12,.04,.04))/float3(.32,.37,.35)));
                body=min(body,length((p-float3(.32,-.15,-.06))/float3(.16,.18,.27)));
                float3 drift=float3(_Time.y*.012,0,_Time.y*.006);
                float n=noise(p*9+drift)*.7+noise(p*23-drift)*.3;
                float cloud=saturate((1-body)*3.6-(1-n)*1.45);
                float boundary=saturate((.5-max(max(abs(p.x),abs(p.y)),abs(p.z)))*24);
                return cloud*boundary;
            }
            half4 frag(V i):SV_Target
            {
                float3 origin=TransformWorldToObject(GetCameraPositionWS());
                float3 direction=normalize(TransformWorldToObject(i.positionWS)-origin);
                float3 reciprocal=rcp(lerp(-1,1,step(0,direction))*max(abs(direction),.00001));
                float3 a=(-.5-origin)*reciprocal,b=(.5-origin)*reciprocal;
                float3 nearFace=min(a,b),farFace=max(a,b);
                float enter=max(0,max(max(nearFace.x,nearFace.y),nearFace.z));
                float leave=min(min(farFace.x,farFace.y),farFace.z);
                float2 uv=GetNormalizedScreenSpaceUV(i.positionCS);
                float depth=SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float3 opaqueWS=ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP);
                leave=min(leave,length(TransformWorldToObject(opaqueWS)-origin));
                if(leave<=enter) return 0;
                const int steps=40;
                float stepSize=(leave-enter)/steps;
                float3 colour=0;
                float opacity=0;
                [loop] for(int k=0;k<steps;k++)
                {
                    float3 p=origin+direction*(enter+(k+.5)*stepSize);
                    float d=density(p);
                    if(d>.002)
                    {
                        float3 sunStep=float3(-.025,.065,-.045);
                        float overhead=density(p+sunStep)+density(p+sunStep*2)+density(p+sunStep*3);
                        float light=exp(-overhead*1.8);
                        float3 shade=lerp(float3(.48,.61,.76),float3(1,1,1),light);
                        float alpha=1-exp(-d*stepSize*16*_BaseColor.a);
                        colour+=(1-opacity)*alpha*_BaseColor.rgb*shade;
                        opacity+=(1-opacity)*alpha;
                        if(opacity>.985) break;
                    }
                }
                return half4(colour,opacity);
            }
            ENDHLSL
        }
    }
}
