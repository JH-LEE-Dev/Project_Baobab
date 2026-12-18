Shader "Custom/VFX/NGPlusBlastDebris"
{
    // 새 게임+ 충격파+ 소형 폭발의 바닥 효과 층. 폭발 그림(ShockWaveExplosion 시트) 둘레에 겹쳐 그린다.
    // 1) 바닥 고리: 1픽셀 등각 고리가 빠르게 퍼지며 흰 → 밝은 색 → 점선 → 체커로 식는다.
    // 2) 흙덩이: 흰 섬광이 걷힌 뒤 폭발 가장자리에서 2픽셀 흙덩이가 바깥으로 튀어 올랐다 떨어지며 한 번 튄다(본편 충격파 흙덩이와 같은 흙색).
    // 3) 불티: 작은 불티가 위로 솟구쳐 감속하며 흩어지고, '+' → '.'로 작아지며 체커로 사라진다. 과열이면 불티가 늘고 끝이 라일락으로 식는다.
    // 월드 32PPU 격자에 찍고(중심은 C#이 1/32 격자에 둔다) 출력은 불투명 + 발광 배율.
    // 쿼드: SpriteRenderer(1유닛 정사각 FullRect)를 정사각으로 늘려 폭발 자리에 둔다.
    // SpriteRenderer.color: r = 진행(0 → 1, _Duration초), g = 무늬 씨앗.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorWhite ("White", Color) = (1, 1, 1, 1)
        _ColorLight ("Light", Color) = (1, 0.9255, 0.698, 1)
        _ColorMid ("Mid", Color) = (1, 0.7608, 0.3216, 1)
        _ColorDark ("Dark", Color) = (0.8392, 0.4706, 0.1569, 1)
        _ColorAccent ("Accent (과열 불티 끝)", Color) = (0.8392, 0.4706, 0.1569, 1)
        _Pebble ("Pebble", Color) = (0.46, 0.34, 0.22, 1)
        _PebbleDark ("Pebble Dark", Color) = (0.30, 0.22, 0.15, 1)
        _GlowMin ("Glow Min", Float) = 1.0
        _GlowMax ("Glow Max", Float) = 2.4
        _Overheat ("Overheat (0/1)", Float) = 0
        _Duration ("Duration (sec, C#과 같게)", Float) = 0.46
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
            half4 _ColorAccent;
            half4 _Pebble;
            half4 _PebbleDark;
            float _GlowMin;
            float _GlowMax;
            float _Overheat;
            float _Duration;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        #define PI2 6.2831853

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
            float blastScale = length(axisU) * ppu / 56.0;
            float2 cpx = NGPlusCenterPx(input.uv, input.worldPos, axisU, axisV, ppu);
            float2 rel = floor(input.worldPos * ppu) - cpx;
            float2 pc = rel + 0.5;
            bool bChecker = NGPlusChecker(rel);

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float t = saturate(prm.r) * _Duration;
            float seed = prm.g * 29.0 + 1.0;
            bool bHot = _Overheat > 0.5;

            // ── 3) 불티(맨 위): 위·옆으로 솟구쳐 감속하며 흩어진다.
            int emberCount = bHot ? 10 : 7;
            [loop] for (int i = 0; i < emberCount; i++)
            {
                float h1 = NGPlusHash(i * 3.1 + seed);
                float h2 = NGPlusHash(i * 5.3 + seed * 1.7);
                float h3 = NGPlusHash(i * 7.7 + seed * 2.3);
                float start = 0.02 + 0.06 * h3;
                float a = t - start;
                float life = 0.22 + 0.16 * h2;
                if (a < 0.0 || a > life) continue;
                float ang = (0.12 + 0.76 * h1) * 3.14159265; // 위쪽 반원(옆으로 퍼짐 포함)
                float2 dirE = float2(cos(ang), sin(ang));
                float speed = 60.0 + 60.0 * h2;
                float dist = speed * (1.0 - exp(-6.0 * a)) / 6.0;
                float2 p = floor((dirE * dist * float2(1.0, 0.8) + float2(0.0, 3.0 + 6.0 * a)) * blastScale);
                float2 d = abs(rel - p);
                float u = a / life;
                if (u < 0.3 && h3 > 0.4)
                {
                    if (d.x + d.y < 0.5) return Output(_ColorWhite, 0.9);
                    if (d.x + d.y < 1.5) return Output(_ColorLight, 0.35);
                }
                else if (d.x + d.y < 0.5)
                {
                    if (u < 0.55) return Output(_ColorLight, 0.35);
                    if (u < 0.8) return Output(_ColorMid, 0.0);
                    if (bChecker) return Output(bHot ? _ColorAccent : _ColorDark, 0.0);
                }
            }

            // ── 2) 흙덩이: 바깥으로 튀어 올랐다 떨어지고 한 번 더 작게 튄다.
            [loop] for (int j = 0; j < 6; j++)
            {
                float h1 = NGPlusHash(j * 2.7 + seed * 3.1);
                float h2 = NGPlusHash(j * 4.9 + seed * 1.3);
                float life = 0.32 + 0.1 * h2;
                float a = t - 0.05; // 흰 섬광이 걷힌 뒤 그림 가장자리에서 튀어나온다
                if (a < 0.0 || a > life) continue;
                float ang = (j + 0.7 * h1) / 6.0 * PI2;
                float2 outD = normalize(float2(cos(ang), sin(ang) * 0.5));
                float speed = 38.0 + 26.0 * h2;
                float up = 60.0 + 30.0 * h1;
                // 첫 포물선(높이 0이 되는 시각 T1) 뒤에는 높이 30%로 한 번 더 튄다.
                float T1 = up / 352.0;
                float height = a < T1 ? up * a - 176.0 * a * a : max(0.0, 0.3 * up * (a - T1) - 176.0 * (a - T1) * (a - T1));
                float2 p = floor((outD * (6.0 + speed * min(a, 0.3)) + float2(0.0, height)) * blastScale);
                float2 d = rel - p;
                if (d.x < 0.0 || d.y < 0.0 || d.x > 1.0 || d.y > 1.0) continue;
                float u = a / life;
                if (u > 0.8 && !bChecker) continue;
                return Output(d.x + d.y < 0.5 ? _Pebble : _PebbleDark, 0.0);
            }

            // ── 1) 바닥 고리: 1픽셀 등각 타원(바깥 픽셀 중 안쪽 이웃이 고리 안에 드는 것)
            if (t < 0.22)
            {
                float u = saturate(t / 0.12);
                float ringR = (4.0 + 12.0 * (1.0 - (1.0 - u) * (1.0 - u))) * blastScale;
                float2 g = float2(pc.x, pc.y * 2.0);
                float rho = length(g);
                bool bStepX = abs(g.x) >= abs(g.y * 2.0);
                float2 inner = bStepX ? float2(pc.x - sign(pc.x), pc.y) : float2(pc.x, pc.y - sign(pc.y));
                float rhoIn = length(float2(inner.x, inner.y * 2.0));
                if (rho >= ringR && rhoIn < ringR)
                {
                    if (t < 0.05) return Output(_ColorWhite, 0.85);
                    if (t < 0.1) return Output(_ColorLight, 0.35);
                    float seg = floor((atan2(g.y, g.x) / PI2 + 0.5) * 18.0);
                    if (t < 0.16 && NGPlusHash(seg + seed) > 0.3) return Output(_ColorMid, 0.0);
                    if (t >= 0.16 && bChecker) return Output(_ColorDark, 0.0);
                }
            }

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusBlastDebris2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusBlastDebrisForward"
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
