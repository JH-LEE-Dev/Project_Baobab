Shader "Custom/VFX/NGPlusLumiSpark"
{
    // 새 게임+ 루미 타격 - 요정 화살이 나무에 꽂히는 순간의 별빛 섬광. 금빛 한 계열로만 칠한다.
    // 8프레임 픽셀 애니메이션(_Duration초):
    //  0: 흰 마름모 + 짧고 굵은 십자
    //  1: 마름모가 줄고 십자 빛살이 가장 길게 뻗는다(가로가 길고 세로는 짧다), 대각 빛살 등장
    //  2 ~ 4: 빛살이 줄어드는 사이 금가루 8알이 십자 별 모양으로 퍼져 나간다
    //  5 ~ 7: 가루가 한 픽셀로 식으며 살짝 떨어지고(체커), 둘레에 작은 별 두 개가 반짝 튀었다 사라진다
    // 월드 32PPU 격자에 찍는다(중심은 C#이 1/32 격자에 둔다). 출력은 불투명 + 발광 배율.
    // 쿼드: SpriteRenderer(1유닛 정사각 FullRect)를 정사각으로 늘려 맞은 자리 한가운데 둔다.
    // SpriteRenderer.color: r = 진행(0 → 1), g = 무늬 씨앗.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorWhite ("White", Color) = (1, 0.98, 0.9, 1)
        _ColorLight ("Light", Color) = (1, 0.9, 0.62, 1)
        _ColorMid ("Mid", Color) = (1, 0.72, 0.36, 1)
        _ColorDark ("Dark", Color) = (0.9, 0.45, 0.25, 1)
        _GlowMin ("Glow Min", Float) = 1.0
        _GlowMax ("Glow Max", Float) = 3.0
        _Frames ("Frames", Float) = 8
        _Ppu ("Pixels Per Unit", Float) = 32
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            half4 _ColorWhite;
            half4 _ColorLight;
            half4 _ColorMid;
            half4 _ColorDark;
            float _GlowMin;
            float _GlowMax;
            float _Frames;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        half4 Output(half4 _color, float _glow)
        {
            float glow = lerp(_GlowMin, _GlowMax, saturate(_glow));
            return half4((half3)(_color.rgb * glow), 1.0h);
        }

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            float2 axisU, axisV;
            NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
            float ppu = _Ppu;
            float2 cpx = NGPlusCenterPx(input.uv, input.worldPos, axisU, axisV, ppu);
            float2 rel = floor(input.worldPos * ppu) - cpx; // 가운데 픽셀이 (0, 0)
            float2 a = abs(rel);
            bool bChecker = NGPlusChecker(rel);

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float f = min(floor(saturate(prm.r) * _Frames), _Frames - 1.0);
            float seed = prm.g * 53.0 + 1.0;

            // 프레임별 크기 표(가로 빛살, 세로 빛살, 대각 빛살, 가운데 마름모 반지름)
            float rayH = f < 1 ? 7 : (f < 2 ? 12 : (f < 3 ? 9 : (f < 4 ? 6 : (f < 5 ? 3 : 0))));
            float rayV = f < 1 ? 5 : (f < 2 ? 8 : (f < 3 ? 6 : (f < 4 ? 4 : (f < 5 ? 2 : 0))));
            float rayD = f < 1 ? 0 : (f < 2 ? 3 : (f < 3 ? 4 : (f < 4 ? 2 : 0)));
            float core = f < 1 ? 3 : (f < 2 ? 2 : (f < 4 ? 1 : (f < 6 ? 0 : -1)));

            // ── 금가루 8알(맨 위): 2프레임부터 바깥으로 퍼진다. 앞쪽은 십자 별, 뒤쪽은 1픽셀로 식으며 떨어진다.
            if (f >= 2)
            {
                float k = f - 2.0;                                   // 0 ~ 5
                float rad = k < 1 ? 5 : (k < 2 ? 8 : (k < 3 ? 10 : (k < 4 ? 11.5 : (k < 5 ? 12.5 : 13))));
                float fall = k < 4 ? 0 : (k < 5 ? 1 : 2);
                [unroll] for (int i = 0; i < 8; i++)
                {
                    float ang = (i + (NGPlusHash(seed + i * 1.3) - 0.5) * 0.5) * 0.785398;
                    float r = rad * (0.85 + 0.3 * NGPlusHash(seed * 2.1 + i));
                    float2 p = round(float2(cos(ang) * r, sin(ang) * r * 0.75)) - float2(0.0, fall);
                    float2 d = abs(rel - p);
                    float dm = d.x + d.y;
                    if (k < 2)
                    {
                        if (dm < 0.5) return Output(k < 1 ? _ColorWhite : _ColorLight, k < 1 ? 1.0 : 0.6);
                        if (dm < 1.5) return Output(k < 1 ? _ColorLight : _ColorMid, k < 1 ? 0.4 : 0.1);
                    }
                    else if (k < 3)
                    {
                        if (dm < 0.5) return Output(_ColorLight, 0.45);
                        // 안쪽으로 한 칸 꼬리
                        float2 q = round(float2(cos(ang) * (r - 2.0), sin(ang) * (r - 2.0) * 0.75));
                        float2 dq = abs(rel - q);
                        if (dq.x + dq.y < 0.5) return Output(_ColorMid, 0.0);
                    }
                    else if (dm < 0.5)
                    {
                        if (k < 4) return Output(_ColorMid, 0.1);
                        if (bChecker) return Output(_ColorDark, 0.0);
                    }
                }
            }

            // ── 둘레에 반짝 튀는 작은 별 두 개(5 ~ 7프레임)
            if (f >= 5)
            {
                [unroll] for (int j = 0; j < 2; j++)
                {
                    float ang = NGPlusHash(seed * 3.7 + j * 5.1) * 6.2831853;
                    float r = 6.0 + 4.0 * NGPlusHash(seed * 1.9 + j * 2.3);
                    float2 p = round(float2(cos(ang) * r, sin(ang) * r * 0.75 + 2.0));
                    float2 d = abs(rel - p);
                    bool bBig = (f < 6.0) == (j == 0);
                    if (d.x + d.y < 0.5) return Output(_ColorWhite, 0.9);
                    if (bBig && ((d.x < 0.5 && d.y < 1.5) || (d.y < 0.5 && d.x < 1.5))) return Output(_ColorLight, 0.4);
                }
            }

            // ── 가운데 마름모
            if (core >= 0.0 && a.x + a.y <= core) return Output(_ColorWhite, 1.0);

            // ── 십자 빛살(화면 격자 가로·세로): 가운데부터 흰 → 밝은 금 → 금. 0프레임은 2픽셀 굵기.
            bool bThick = f < 1;
            if (rayH > 0.0 && (a.y < 0.5 || (bThick && a.y < 1.5 && a.x <= 3.0)) && a.x <= rayH)
            {
                float k = a.x / rayH;
                return Output(k < 0.35 ? _ColorWhite : (k < 0.7 ? _ColorLight : _ColorMid), k < 0.35 ? 0.9 : (k < 0.7 ? 0.45 : 0.1));
            }
            if (rayV > 0.0 && (a.x < 0.5 || (bThick && a.x < 1.5 && a.y <= 2.0)) && a.y <= rayV)
            {
                float k = a.y / rayV;
                return Output(k < 0.35 ? _ColorWhite : (k < 0.7 ? _ColorLight : _ColorMid), k < 0.35 ? 0.9 : (k < 0.7 ? 0.45 : 0.1));
            }

            // ── 대각 빛살
            if (rayD > 0.0 && a.x == a.y && a.x >= 1.0 && a.x <= rayD)
            {
                return Output(a.x <= 1.0 ? _ColorWhite : _ColorLight, a.x <= 1.0 ? 0.8 : 0.35);
            }

            // ── 잔광: 6프레임에 가운데 한 픽셀이 금빛으로 식는다
            if (f >= 6 && f < 7 && a.x + a.y < 0.5) return Output(_ColorMid, 0.2);

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusLumiSpark2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusLumiSparkForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
