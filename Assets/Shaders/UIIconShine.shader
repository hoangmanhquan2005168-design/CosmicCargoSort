// Vệt sáng quét qua icon UI (nút sự kiện Home). Cộng sáng, nhân với alpha của sprite → chỉ sáng trong pixel icon.
// Toạ độ dải tính trong khung sprite (0..1) từ UV và _UVRect (UV ngoài của sprite trong sheet), không phụ thuộc atlas.
// Cấu trúc theo UI/Default (stencil, RectMask2D clip) — chạy trên Android/URP như mọi shader uGUI.
Shader "CosmicCargo/UI/IconShine"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _UVRect ("Sprite UV (xMin, yMin, xMax, yMax)", Vector) = (0,0,1,1)
        _Progress ("Progress", Range(0,1)) = 0
        _Width ("Band Width", Range(0.01,1)) = 0.22
        _Angle ("Angle (deg)", Range(-45,45)) = 20
        _Intensity ("Intensity", Range(0,2)) = 0.55

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha One
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float4 _ClipRect;
            float4 _UVRect;
            float _Progress, _Width, _Angle, _Intensity;

            v2f vert (appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(o.worldPosition);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                half alpha = tex2D(_MainTex, i.texcoord).a;
                float2 size = max(_UVRect.zw - _UVRect.xy, float2(1e-5, 1e-5));
                float2 p = (i.texcoord - _UVRect.xy) / size - 0.5;       // khung sprite, tâm 0
                float r = radians(_Angle);
                float s = p.x * cos(r) + p.y * sin(r);                    // dải nghiêng _Angle so với phương đứng
                float c = lerp(-0.8, 0.8, _Progress);                     // quét trái → phải
                float band = 1 - smoothstep(0, _Width * 0.5, abs(s - c));
                half k = band * band * _Intensity * alpha * i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                k *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(k - 0.001);
                #endif
                return fixed4(i.color.rgb, k);
            }
            ENDCG
        }
    }
}
