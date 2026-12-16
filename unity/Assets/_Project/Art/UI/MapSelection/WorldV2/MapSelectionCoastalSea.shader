Shader "Noddsay/MapSelection/Coastal Sea"
{
    Properties
    {
        _LightTint("Selection lighting", Color) = (1,1,1,1)
        _Deep("Deep ocean", Color) = (.055,.42,.57,1)
        _Shallow("Clear coastal water", Color) = (.10,.70,.67,1)
        _Horizon("Distant sea haze", Color) = (.30,.58,.71,1)
        _WetSand("Sand beneath shallow water", Color) = (.43,.61,.49,1)
        [NoScaleOffset] _CoastMap("Baked coastline distance", 2D) = "white" {}
        _CoastBounds("Coast minimum XZ and inverse size", Vector) = (-70,-55,.00625,.00555556)
        _CoastDistance("Distance map range", Float) = 14
        [NoScaleOffset] _SkyCube("Local sky reflection", Cube) = "black" {}
        _SkyRotation("Sky rotation", Float) = 0
        _SkyHorizonLift("Sky horizon alignment", Float) = .24
        _SkyReflection("Sky reflection enabled", Range(0,1)) = 0
        _FoamAmount("Sparse coastal wash", Range(0,1)) = .12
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
            struct A { float4 positionOS:POSITION; float3 normalOS:NORMAL; };
            struct V { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; float2 local:TEXCOORD1; float3 normal:TEXCOORD2; };
            TEXTURE2D(_CoastMap); SAMPLER(sampler_CoastMap);
            TEXTURECUBE(_SkyCube); SAMPLER(sampler_SkyCube);
            CBUFFER_START(UnityPerMaterial)
                half4 _Deep, _Shallow, _Horizon, _WetSand, _LightTint;
                float4 _CoastBounds;
                float _CoastDistance, _SkyRotation, _SkyReflection, _FoamAmount, _SkyHorizonLift;
            CBUFFER_END
            V vert(A i)
            {
                V o; o.world=TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.world); o.local=i.positionOS.xz;
                o.normal=TransformObjectToWorldNormal(i.normalOS); return o;
            }
            float hash21(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p)
            {
                float2 q=floor(p),f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(hash21(q),hash21(q+float2(1,0)),f.x),
                    lerp(hash21(q+float2(0,1)),hash21(q+1),f.x),f.y);
            }
            half4 frag(V i):SV_Target
            {
                float2 uv=i.local;
                float cameraDistance=distance(i.world,_WorldSpaceCameraPos);
                float2 coastUV=(uv-_CoastBounds.xy)*_CoastBounds.zw;
                float inside=step(0,coastUV.x)*step(coastUV.x,1)*step(0,coastUV.y)*step(coastUV.y,1);
                half4 coast=SAMPLE_TEXTURE2D(_CoastMap,sampler_CoastMap,saturate(coastUV));
                float shoreDistance=lerp(_CoastDistance,coast.r*_CoastDistance,inside);
                float time=_Time.y*.24;
                float broad=noise(uv*.075);
                float shoreline=1-smoothstep(.15,8.5,shoreDistance);
                half3 color=lerp(_Deep.rgb,_Shallow.rgb,shoreline*.86);
                // The seabed shows only in the first metre of water, rather than an opaque turquoise ring.
                float seabed=exp(-shoreDistance*1.5)*inside;
                color=lerp(color,_WetSand.rgb,seabed*.28);
                color*=.98+broad*.035;

                float waveFade=1-smoothstep(100,440,cameraDistance);
                // A moving noise gradient avoids repeating rings and parallel grooves across the sea.
                float2 waveUV=uv*.48+float2(time*.17,-time*.12);
                float2 slope=float2(noise(waveUV+float2(.3,0))-noise(waveUV-float2(.3,0)),
                    noise(waveUV+float2(0,.3))-noise(waveUV-float2(0,.3)))*.035*waveFade;
                float3 normal=normalize(i.normal+float3(-slope.x,0,-slope.y));
                float3 view=normalize(_WorldSpaceCameraPos-i.world);
                float fresnel=pow(1-saturate(dot(normal,view)),4);
                float3 reflected=reflect(-view,normal);
                reflected.y+=_SkyHorizonLift;
                float angle=radians(_SkyRotation);
                reflected.xz=mul(float2x2(cos(angle),-sin(angle),sin(angle),cos(angle)),reflected.xz);
                half3 sky=SAMPLE_TEXTURECUBE_LOD(_SkyCube,sampler_SkyCube,reflected,6).rgb;
                sky=min(sky,half3(1.25,1.25,1.25));
                color=lerp(color,sky,(.01+fresnel*.045)*_SkyReflection);
                float3 halfVector=normalize(view+normalize(float3(-.45,.71,-.54)));
                float glint=pow(saturate(dot(normal,halfVector)),220)*waveFade;
                color+=half3(.74,.77,.65)*glint*.045;
                color+=(normal.x+normal.z)*half3(.10,.16,.18)*waveFade;

                // Sparse moving wash, not a continuous outline around each island.
                float broken=smoothstep(.64,.82,noise(uv*1.7+float2(time*.15,-time*.13)));
                float wash=exp(-pow((shoreDistance-.24-.09*sin(time+noise(uv*.5)*6))/.19,2));
                color=lerp(color,half3(.69,.84,.77),wash*broken*_FoamAmount*waveFade*inside);
                float haze=smoothstep(110,760,cameraDistance);
                color=lerp(color,_Horizon.rgb,haze*.82);
                return half4(color * _LightTint.rgb,1);
            }
            ENDHLSL
        }
    }
}
