Shader "Custom/UI/UITraitFrameFlow"
{
    // 희귀 노드 프레임 재착색(시안 5의 F1 발광 숨쉬기 + F4 색 흐름). CPU 갱신 0, 시간은 셰이더에서 30fps로 끊는다.
    // 입력
    //   정점 rgb = 청록 고정색 (88,215,242)(Image.color로 구워 둔다. UI 색이 선형으로 들어온다), 정점 알파 = CanvasGroup 흐림(비용 필터)
    //   텍스처 A = 프레임 모양(Ability_Base와 같다), 텍스처 R = 노드마다 다른 위상(0~1 -> 0~2pi, 스프라이트 12종)
    //   uv * 32 = 프레임 픽셀 좌표(lx, ly). 위쪽 줄이 ly = 0이 되도록 v를 뒤집는다(시안 좌표).
    // 식(시안 frameColorAt / drawFrameFx)
    //   u = frac((lx + ly) / 64 + Tq / 6), k = u x 3, 팔레트 [청록, 민트, 보라, 청록]을 smoothstep으로 섞는다(선형 공간)
    //   bq = 0.5 + 0.5 sin(2pi Tq / 2.6 + 위상), 밝기 = 0.75 + 0.25 bq
    //   최종 = 색 / max채널 x 밝기. 흰색을 섞지 않고 1.0을 넘기지 않는다(넘기면 색이 사라진다).
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColMint ("F4 민트 (선형)", Vector) = (0.156, 1.0, 0.456, 0)
        _ColViolet ("F4 보라 (선형)", Vector) = (0.305, 0.216, 1.0, 0)
        _FixedTime ("검수용 고정 시간(초, 음수면 _Time.y)", Float) = -1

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
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "False"
        }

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
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "UITraitFrameFlow"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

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
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _ClipRect;
            float4 _ColMint;
            float4 _ColViolet;
            float _FixedTime;
            float _UIVertexColorAlwaysGammaSpace;

            static const float TWO_PI = 6.2831853;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);

                if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
                {
                    v.color.rgb = UIGammaToLinear(v.color.rgb);
                }

                OUT.color = v.color;
                return OUT;
            }

            half4 frag(v2f IN) : SV_Target
            {
                float4 tex = tex2D(_MainTex, IN.texcoord);
                float alpha = tex.a * IN.color.a;

                #ifdef UNITY_UI_CLIP_RECT
                alpha *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(alpha - 0.001);
                #endif

                if (alpha < 0.002) discard;

                float time = _FixedTime >= 0.0 ? _FixedTime : _Time.y;
                float tq = floor(time * 30.0) / 30.0;
                float ph = tex.r * TWO_PI;

                float2 px = min(floor(IN.texcoord * 32.0), 31.0);
                float lx = px.x;
                float ly = 31.0 - px.y;

                float u = frac((lx + ly) / 64.0 + tq / 6.0);
                float k = u * 3.0;
                float seg = floor(k);
                float f = k - seg;
                float sm = f * f * (3.0 - 2.0 * f);

                float3 fc = IN.color.rgb;
                float3 a = seg < 0.5 ? fc : (seg < 1.5 ? _ColMint.rgb : _ColViolet.rgb);
                float3 b = seg < 0.5 ? _ColMint.rgb : (seg < 1.5 ? _ColViolet.rgb : fc);
                float3 c = lerp(a, b, sm);

                float bq = 0.5 + 0.5 * sin(TWO_PI * tq / 2.6 + ph);
                float lvl = 0.75 + 0.25 * bq;
                float m = max(max(c.r, c.g), c.b);
                c = c / max(m, 1e-4) * lvl;

                return half4(c, alpha);
            }
            ENDCG
        }
    }
}
