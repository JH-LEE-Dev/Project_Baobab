Shader "Custom/UI/UITraitFxCombined"
{
    // 희귀 노드 장식 공유 층(UI_TraitRareLayer)용 합친 셰이더. 후광 · 부드러운 빛 · 픽셀 입자를 한 머티리얼 한 드로우콜로 그린다.
    // 블렌드는 미리 곱한 알파(One, OneMinusSrcAlpha) 하나다. 모드는 정점마다 고른다.
    //   모드는 uv0.x의 정수 오프셋(모드 x 2)으로 싣는다. 정점 셰이더가 모드 = floor(x / 2 + 0.25), u = x - 2 x 모드로 풀어낸다.
    //   모드 0 픽셀 입자 (UIPixelGlow와 같은 결과): 알파 a = saturate(3 x 정점 알파), 출력 = (정점 rgb x 정점 알파 x _GlowMax x a, a)
    //   모드 1 부드러운 가산 빛 (UIGlow 가산과 같은 결과): 출력 = (정점 rgb x 정점 알파 x _GlowMax x 텍스처 알파, 0)
    //   모드 2 희귀 후광 (UITraitRareHalo와 같은 F4 색 흐름): 정점 rgb.r = 노드 위상(0~1), 정점 알파 = 노드 흐림
    //          출력 = (색 x 세기 x 텍스처 알파 x 정점 알파, 0). 색 = 후광 텍스처 영역 안 가장 가까운 프레임 점의 F4 팔레트 색, 세기 = 0.158 + 0.394 bq
    //          위상을 정점 rgb에 싣는 이유: 공유 층은 노드 밖이라 노드 CanvasGroup(흐림)이 곱해지지 않지만 AbiliyBG 페이드가 정점 알파에 곱해진다.
    // 텍스처 = 빌더가 굽는 아틀라스(후광 + 부드러운 점). 모드 0은 텍스처를 쓰지 않는다. _HaloRect = 아틀라스 안 후광 영역(텍셀 x, y, 폭, 높이)
    Properties
    {
        [PerRendererData] _MainTex ("Atlas", 2D) = "white" {}
        _GlowMax ("Glow Max (정점 알파 1의 발광 배율)", Float) = 2.5
        _ColFrame ("F4 프레임색 청록 (선형)", Vector) = (0.098, 0.680, 0.888, 0)
        _ColCanApply ("찍기 가능 초록 (선형)", Vector) = (0, 1, 0, 0)
        _ColCannot ("비용 부족 빨강 (선형)", Vector) = (0.485, 0.068, 0.054, 0)
        _HaloRect ("후광 아틀라스 영역 (텍셀 x, y, 폭, 높이)", Vector) = (0, 0, 64, 64)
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
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "UITraitFxCombined"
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
                float3 uvm : TEXCOORD0;   // xy = 아틀라스 uv, z = 모드(0 픽셀, 1 부드러운 빛, 2 후광)
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _MainTex_TexelSize;
            float4 _ClipRect;
            float _GlowMax;
            float4 _ColFrame;
            float4 _ColCanApply;
            float4 _ColCannot;
            float4 _HaloRect;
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

                float mode = floor(v.texcoord.x * 0.5 + 0.25);
                OUT.uvm = float3(v.texcoord.x - 2.0 * mode, v.texcoord.y, mode);

                if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
                {
                    v.color.rgb = UIGammaToLinear(v.color.rgb);
                }

                OUT.color = v.color;
                return OUT;
            }

            float4 frag(v2f IN) : SV_Target
            {
                float mode = floor(IN.uvm.z + 0.5);
                float4 tex = tex2D(_MainTex, IN.uvm.xy);

                float clipFactor = 1.0;
                #ifdef UNITY_UI_CLIP_RECT
                clipFactor = UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                // 모드 0: 픽셀 입자. 또렷한 도트라 알파는 saturate(정점 알파 x 3)
                if (mode < 0.5)
                {
                    float alpha = saturate(IN.color.a * 3.0) * clipFactor;
                    if (alpha < 1.0 / 510.0) discard;

                    #ifdef UNITY_UI_ALPHACLIP
                    clip(alpha - 0.001);
                    #endif

                    float3 rgb = IN.color.rgb * (IN.color.a * _GlowMax);
                    return float4(rgb * alpha, alpha);
                }

                // 모드 1: 부드러운 가산 빛
                if (mode < 1.5)
                {
                    float shape = tex.a * clipFactor;
                    if (shape * IN.color.a < 1.0 / 510.0) discard;

                    #ifdef UNITY_UI_ALPHACLIP
                    clip(shape * IN.color.a - 0.001);
                    #endif

                    return float4(IN.color.rgb * (IN.color.a * _GlowMax * shape), 0.0);
                }

                // 모드 2: 희귀 후광(F4 색 흐름). 정점 rgb.r에 감마 인코딩된 위상이 들어 있다(선형 색 공간이면 되돌린다).
                // 후광은 텍스처 한 칸이 아트 픽셀 한 칸이라 점 필터로 읽는다(v1.1의 점 필터 후광과 같은 결과). 아틀라스는 부드러운 점 때문에 쌍선형이다.
                float2 size = _MainTex_TexelSize.zw;
                float2 t = floor(IN.uvm.xy * size);
                float haloAlpha = tex2D(_MainTex, (t + 0.5) / size).a;
                float weight = haloAlpha * IN.color.a * clipFactor;

                #ifdef UNITY_UI_ALPHACLIP
                clip(weight - 0.001);
                #endif

                if (weight < 0.0005) discard;

                float time = _FixedTime >= 0.0 ? _FixedTime : _Time.y;
                float tq = floor(time * 30.0) / 30.0;
                float ph01 = IsGammaSpace() ? IN.color.r : LinearToGammaSpaceExact(IN.color.r);
                float ph = ph01 * TWO_PI;

                float pad = (_HaloRect.z - 32.0) * 0.5;
                float lx = clamp(t.x - _HaloRect.x - pad, 0.0, 31.0);
                float ly = clamp((_HaloRect.y + _HaloRect.w - 1.0 - t.y) - pad, 0.0, 31.0);

                float u = frac((lx + ly) / 64.0 + tq / 6.0);
                // 팔레트 [노드색, 노드색 밝은 톤, 노드색](2026-12-15: 청록 고정 → 노드 상태색). 정점 G = 상태(0 마스터 청록 · 0.5 찍기 가능 · 1 비용 부족)
                float k = u * 2.0;
                float seg = floor(k);
                float f = k - seg;
                float sm = f * f * (3.0 - 2.0 * f);

                float st01 = IsGammaSpace() ? IN.color.g : LinearToGammaSpaceExact(IN.color.g);
                float3 fc = st01 < 0.25 ? _ColFrame.rgb : (st01 < 0.75 ? _ColCanApply.rgb : _ColCannot.rgb);
                float3 ac = GammaToLinearSpace(lerp(LinearToGammaSpace(fc), 1.0, 0.55));
                float3 a = seg < 0.5 ? fc : ac;
                float3 b = seg < 0.5 ? ac : fc;
                float3 c = lerp(a, b, sm);

                float bq = 0.5 + 0.5 * sin(TWO_PI * tq / 2.6 + ph);
                float strength = 0.158 + 0.394 * bq;
                return float4(c * (strength * weight), 0.0);
            }
            ENDCG
        }
    }
}
