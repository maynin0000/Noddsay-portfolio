Shader "Nodleihi/UI/Character Backdrop"
{
    Properties
    {
        [PerRendererData] _MainTex("Background", 2D) = "white" {}
        _SharpTex("Unblurred world", 2D) = "white" {}
        _MapReveal("Map reveal", Range(0,1)) = 0
        _Color("Tint", Color) = (1,1,1,1)
        _Blue("Left aura", Color) = (.04,.38,.85,1)
        _Red("Right aura", Color) = (.85,.12,.16,1)
        _SceneBrightness("Scene brightness", Range(.1,1)) = .82
        _AuraStrength("Edge aura strength", Range(0,1)) = .40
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
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct v2f { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; float2 local:TEXCOORD1; fixed4 color:COLOR; };
            sampler2D _MainTex, _SharpTex;
            float4 _MainTex_TexelSize;
            float4 _ClipRect;
            fixed4 _Color, _Blue, _Red;
            float _SceneBrightness, _AuraStrength, _MapReveal;
            v2f vert(appdata v) { v2f o; o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.local=v.vertex.xy;o.color=v.color*_Color;return o; }
            float segmentDistance(float2 p, float2 a, float2 b)
            {
                float2 ab=b-a;
                return length(p-a-ab*saturate(dot(p-a,ab)/dot(ab,ab)));
            }
            float spark(float2 p, float2 origin, float2 velocity, float phase)
            {
                float age=frac(_Time.y*.65+phase);
                float2 tip=origin+velocity*age+float2(0,-.025*age*age);
                float d=segmentDistance(p,tip,tip-velocity*.06);
                return exp(-d*330)*(1-age)*.7;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float imageAspect=_MainTex_TexelSize.z/_MainTex_TexelSize.w;
                float screenAspect=_ScreenParams.x/_ScreenParams.y;
                float2 coverScale=float2(min(1,screenAspect/imageAspect),min(1,imageAspect/screenAspect));
                float2 sceneUV=.5+(i.uv-.5)*coverScale;
                float3 scene=tex2D(_MainTex,sceneUV).rgb;
                float luma=dot(scene,float3(.2126,.7152,.0722));
                scene=lerp(luma.xxx,scene,.80)*_SceneBrightness;
                // Team colour fades completely before the shared central roster.
                float left=1-smoothstep(0,.43,i.uv.x);
                float right=smoothstep(.57,1,i.uv.x);
                scene=lerp(scene,scene*float3(.25,.40,.90)+_Blue.rgb*.45,left*_AuraStrength);
                scene=lerp(scene,scene*float3(1,.35,.45)+_Red.rgb*.45,right*_AuraStrength);
                // Lower local contrast behind the figures, leaving the surrounding river visible.
                float figureBand=exp(-pow((i.uv.y-.44)*2.3,2));
                float sides=max(1-smoothstep(.24,.40,i.uv.x),smoothstep(.60,.76,i.uv.x));
                scene*=1-.22*figureBand*sides;
                // Connected diagonal segments form a single bolt without clipped horizontal breaks.
                float2 p=i.uv*float2(1.77778,1);
                float d=segmentDistance(p,float2(1.035,1.08),float2(.96,.94));
                d=min(d,segmentDistance(p,float2(.96,.94),float2(1,.95)));
                d=min(d,segmentDistance(p,float2(1,.95),float2(.9,.79)));
                d=min(d,segmentDistance(p,float2(.9,.79),float2(.96,.8)));
                d=min(d,segmentDistance(p,float2(.96,.8),float2(.79,.34)));
                d=min(d,segmentDistance(p,float2(.79,.34),float2(.85,.37)));
                d=min(d,segmentDistance(p,float2(.85,.37),float2(.76,.09)));
                d=min(d,segmentDistance(p,float2(.76,.09),float2(.8,.11)));
                d=min(d,segmentDistance(p,float2(.8,.11),float2(.68,-.08)));
                float glow=exp(-d*42)*.32;
                float core=1-smoothstep(.004,.010,d);
                float edge=1-smoothstep(.008,.017,d);
                scene+=float3(1,.62,.16)*glow;
                scene=lerp(scene,float3(1,.78,.34),edge*.65);
                scene=lerp(scene,float3(1,.99,.91),core*.98);
                float sparks=spark(p,float2(1.015,.93),float2(-.055,.035),.05);
                sparks+=spark(p,float2(1.015,.93),float2(.065,-.045),.4);
                sparks+=spark(p,float2(.72,.015),float2(-.065,.06),.2);
                sparks+=spark(p,float2(.74,.065),float2(.06,-.035),.65);
                scene+=float3(1,.68,.20)*sparks;
                // Fade the treatment and its downsampled image into the very same full-resolution camera target.
                // At one this is pixel-identical to the map viewport, with no tint or lightning left behind.
                scene=lerp(scene,tex2D(_SharpTex,i.uv).rgb,_MapReveal);
                fixed4 colour=fixed4(scene,1)*i.color;
                #ifdef UNITY_UI_CLIP_RECT
                colour.a*=UnityGet2DClipping(i.local,_ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(colour.a-.001);
                #endif
                return colour;
            }
            ENDCG
        }
    }
}
