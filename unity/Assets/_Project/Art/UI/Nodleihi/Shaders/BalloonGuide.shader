Shader "Nodleihi/UI/Soft Balloon Guide"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _BodyColor ("Balloon colour", Color) = (.76,.78,.81,1)
        _StencilComp ("Stencil comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil operation", Float) = 0
        _StencilWriteMask ("Stencil write mask", Float) = 255
        _StencilReadMask ("Stencil read mask", Float) = 255
        _ColorMask ("Colour mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Alpha clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="False" }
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
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 local : TEXCOORD1; };
            float4 _BodyColor, _ClipRect;
            float4 _Head, _Neck, _Hip, _ShoulderL, _ShoulderR, _ElbowL, _ElbowR, _HandL, _HandR;
            float _Complete;
            v2f vert(appdata v)
            {
                v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv;
                o.local = v.vertex.xy; o.color = v.color; return o;
            }
            float smoothJoin(float a, float b, float k)
            {
                float h = saturate(.5 + .5 * (b - a) / k);
                return lerp(b, a, h) - k * h * (1 - h);
            }
            float capsule(float3 p, float3 a, float3 b, float radius)
            {
                float3 pa = p - a, ba = b - a;
                return length(pa - ba * saturate(dot(pa, ba) / max(dot(ba, ba), .00001))) - radius;
            }
            float figure(float3 p)
            {
                // Smooth joins remove beads/seams at the neck, shoulders and elbows.
                float d = length(p - _Head.xyz) - .105;
                d = smoothJoin(d, capsule(p, _Neck.xyz, _Head.xyz - float3(0,.065,0), .052), .045);
                d = smoothJoin(d, capsule(p, _Hip.xyz, _Neck.xyz - float3(0,.065,0), .109), .065);
                d = smoothJoin(d, capsule(p, float3(-.069,.39,0), float3(-.079,.115,0), .058), .035);
                d = smoothJoin(d, capsule(p, float3(.069,.39,0), float3(.079,.115,0), .058), .035);
                float left = capsule(p, _ShoulderL.xyz, _ElbowL.xyz, .047);
                left = smoothJoin(left, capsule(p, _ElbowL.xyz, _HandL.xyz, .047), .028);
                float right = capsule(p, _ShoulderR.xyz, _ElbowR.xyz, .047);
                right = smoothJoin(right, capsule(p, _ElbowR.xyz, _HandR.xyz, .047), .028);
                d = smoothJoin(d, left, .035);
                return smoothJoin(d, right, .035);
            }
            float3 surfaceNormal(float3 p)
            {
                const float2 e = float2(.001, -.001);
                return normalize(e.xyy * figure(p + e.xyy) + e.yyx * figure(p + e.yyx)
                    + e.yxy * figure(p + e.yxy) + e.xxx * figure(p + e.xxx));
            }
            float4 frag(v2f i) : SV_Target
            {
                float2 xy = float2((i.uv.x - .5) * .95, i.uv.y);
                float3 p = float3(xy, .45);
                float distanceToSurface = 1;
                // Bounded UI volume, independent of the scene camera and render textures.
                [loop] for (int step = 0; step < 48; step++)
                {
                    distanceToSurface = figure(p);
                    if (distanceToSurface < .001 || p.z < -.22) break;
                    p.z -= max(distanceToSurface * .85, .0005);
                }
                float4 col;
                if (distanceToSurface < .001)
                {
                    float3 n = surfaceNormal(p);
                    float diffuse = .66 + .30 * saturate(dot(n, normalize(float3(-.45,.65,1))));
                    float pearl = .17 * pow(saturate(dot(n, normalize(float3(-.25,.4,1)))), 20);
                    float rim = .075 * pow(1 - saturate(n.z), 2);
                    col = float4(_BodyColor.rgb * diffuse + pearl + rim, _BodyColor.a);
                }
                else
                {
                    float2 shadow = (xy - float2(0,.045)) / float2(.19,.022);
                    float alpha = exp(-dot(shadow, shadow) * 2) * .26;
                    col = float4(lerp(float3(.01,.035,.055), _BodyColor.rgb * .6, _Complete), alpha);
                }
                col.a *= i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                    col.a *= UnityGet2DClipping(i.local, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(col.a - .001);
                #endif
                return col;
            }
            ENDCG
        }
    }
}
