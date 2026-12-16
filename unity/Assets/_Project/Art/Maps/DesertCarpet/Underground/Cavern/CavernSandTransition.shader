Shader "Noddsay/Desert/Cavern Sand Transition"
{
 Properties {
  _BaseMap("Exterior sand",2D)="white"{}
  _BaseColor("Exterior tint",Color)=(1,.89,.63,1)
  _RoomColor("Interior sand",Color)=(.42,.34,.24,1)
  _Ambient("Interior ambient",Float)=.09
  _Smoothness("Smoothness",Float)=.08
 }
 SubShader {
 Tags{"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass {
 Tags{"LightMode"="UniversalForward"}
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
 #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
 #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
 #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
 #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
 #pragma multi_compile_fog
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
 CBUFFER_START(UnityPerMaterial)
 float4 _BaseMap_ST;
 half4 _BaseColor,_RoomColor;
 half _Ambient,_Smoothness;
 CBUFFER_END
 struct Attributes{float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 trackUV:TEXCOORD1;float2 route:TEXCOORD2;};
 struct Varyings{float4 positionCS:SV_POSITION;float3 world:TEXCOORD0;half3 normal:TEXCOORD1;float2 uv:TEXCOORD2;float2 route:TEXCOORD3;half fog:TEXCOORD4;};
 Varyings Vert(Attributes v){Varyings o;o.world=TransformObjectToWorld(v.positionOS.xyz);o.positionCS=TransformWorldToHClip(o.world);o.normal=TransformObjectToWorldNormal(v.normalOS);o.uv=TRANSFORM_TEX(v.trackUV,_BaseMap);o.route=v.route;o.fog=ComputeFogFactor(o.positionCS.z);return o;}
 half4 Frag(Varyings i):SV_Target {
 half3 textureColor=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
 half3 n=normalize(i.normal);half3 view=GetWorldSpaceNormalizeViewDir(i.world);
 InputData inputData=(InputData)0;
 inputData.positionWS=i.world;inputData.normalWS=n;inputData.viewDirectionWS=view;
 inputData.shadowCoord=TransformWorldToShadowCoord(i.world);
 inputData.bakedGI=SampleSH(n);inputData.shadowMask=half4(1,1,1,1);
 inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
 SurfaceData surface=(SurfaceData)0;
 half shoulder=smoothstep(.98,1.06,abs(i.route.y));
 half3 terrain=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.world.xz/6).rgb*.94;
 surface.albedo=lerp(textureColor*_BaseColor.rgb,terrain,shoulder);surface.specular=half3(.2,.2,.2);
 surface.metallic=0;surface.smoothness=_Smoothness;surface.occlusion=1;surface.alpha=1;surface.normalTS=half3(0,0,1);
 half3 outside=UniversalFragmentPBR(inputData,surface).rgb;
 // At the mouth the UV, tint and outdoor lighting match the road exactly.
 float depth=min(i.route.x-45,265-i.route.x);
 float variation=sin(i.world.x*.55+sin(i.world.z*.37))*1.1;
 float fade=smoothstep(0,20,max(0,depth)+variation*saturate(depth/4));
 half3 insideAlbedo=_RoomColor.rgb*lerp(half3(1,1,1),textureColor,.36);
 half3 inside=insideAlbedo*_Ambient;
 uint count=GetAdditionalLightsCount();
 LIGHT_LOOP_BEGIN(count)
 Light light=GetAdditionalLight(lightIndex,i.world);
 half diffuse=saturate(dot(n,light.direction));
 half shine=pow(saturate(dot(n,normalize(light.direction+view))),lerp(12,96,_Smoothness));
 inside+=(insideAlbedo*diffuse+lerp(half3(.2,.2,.2),insideAlbedo,.65)*shine*_Smoothness)*light.color*light.distanceAttenuation*light.shadowAttenuation;
 LIGHT_LOOP_END
 return half4(MixFog(lerp(outside,inside,fade),i.fog),1);
 }
 ENDHLSL
 }
 }
}
