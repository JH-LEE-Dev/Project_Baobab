Shader "Custom/VFX/NGPlusShockPulse"
{
    // 새 게임+ 벌목 로봇+ "감전 파동". 투사체에 맞은 나무 밑동에서 바닥으로 번개 균열이 갈라져 나간다.
    // 1) 밑동 섬광(흰 타원 → 작은 밝은 점)
    // 2) 번개 균열: 밑동에서 사방으로 지그재그 줄기가 판정 반지름까지 빠르게 뻗고(끝에 곁가지), 30프레임마다 꺾임이 다시 떨린다.
    //    지나간 자리는 흰빛 → 밝은 색 → 중간 → 짙은 색(체커)으로 안쪽부터 식는다.
    // 3) 판정 반지름을 알리는 1픽셀 등각 고리: 균열 끝과 같이 퍼지고, 퍼진 뒤에는 끊긴 점선으로 떨리다 체커로 사라진다.
    // 4) 균열 끝이 반지름에 닿는 순간 위로 짧게 튀는 방전 기둥, 균열이 지나간 자리에서 튀어 올랐다 떨어지는 불꽃 픽셀.
    // 과열(_Overheat = 1)이면 줄기·불꽃이 늘고, 고리 뒤로 라일락 잔향 고리가 한 겹 따라오며, 불꽃은 라일락으로 식는다.
    // 본편 충격파 효과와 같은 문법: 월드 32PPU 격자, 불투명 출력(색 x 발광 배율), 사라질 때는 크기 줄이기·체커.
    // 쿼드: SpriteRenderer(1유닛 정사각 FullRect)를 (반지름 x 2 x _QuadPad, 반지름 x _QuadPad + 여유)로 늘리고 중심을 1/32 격자에 둔다.
    // SpriteRenderer.color: r = 진행(0 → 1, _Duration초), g = 무늬 씨앗(0 ~ 1). 렌더러 색이라 SRP Batcher 묶음이 깨지지 않는다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorWhite ("White", Color) = (1, 1, 0.92, 1)
        _ColorLight ("Light", Color) = (1, 0.96, 0.55, 1)
        _ColorMid ("Mid", Color) = (1, 0.84, 0.18, 1)
        _ColorDark ("Dark", Color) = (0.86, 0.52, 0.08, 1)
        _ColorAccent ("Accent (과열 잔향·불꽃 끝)", Color) = (0.86, 0.52, 0.08, 1)
        _GlowMin ("Glow Min", Float) = 1.0
        _GlowMax ("Glow Max", Float) = 2.6
        _Overheat ("Overheat (0/1)", Float) = 0
        _Duration ("Duration (sec, C#과 같게)", Float) = 0.36
        _QuadPad ("Quad Pad (쿼드 가로 = 반지름 x 2 x 이 값)", Float) = 1.25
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
            float _GlowMin;
            float _GlowMax;
            float _Overheat;
            float _Duration;
            float _QuadPad;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        #define PI2 6.2831853

        static const float TIP_TIME = 0.10;   // 균열 끝이 반지름에 닿는 시간
        static const float SPARK_GRAVITY = 420.0; // 불꽃 중력(픽셀/초²)
        #define ARM_SEGS 6.0

        half4 Output(half4 _color, float _glow)
        {
            float glow = lerp(_GlowMin, _GlowMax, saturate(_glow));
            return half4((half3)(_color.rgb * glow), 1.0h);
        }

        // 반지름 비율 _x(0 ~ 1)까지 균열이 닿는 시각. 뻗는 거리 = R x (1 - (1 - t/TIP)²)의 역함수.
        float ArriveTime(float _x)
        {
            return TIP_TIME * (1.0 - sqrt(saturate(1.0 - _x)));
        }

        float AngleGap(float _a, float _b)
        {
            float d = frac((_a - _b) / PI2 + 0.5) - 0.5;
            return abs(d) * PI2;
        }

        // 지나간 뒤 경과 시간에 따른 균열 색 단계. 0 = 그리지 않음.
        // 반환: x = 단계(1 흰, 2 밝음, 3 중간, 4 짙음), 체커는 호출하는 쪽에서.
        float HeatStage(float _age)
        {
            if (_age < 0.0) return 0.0;
            if (_age < 0.035) return 1.0;
            if (_age < 0.08) return 2.0;
            if (_age < 0.13) return 3.0;
            if (_age < 0.19) return 4.0;
            return 0.0;
        }

        // 균열 줄기 i의 꼭짓점 k(0 ~ ARM_SEGS) - 화면 픽셀 좌표로 돌려준다.
        // 줄기 방향은 거의 곧고, 꼭짓점마다 옆으로 번갈아 튀는 지그재그(번개 꺾임)를 준다. 꺾임 일부는 30프레임마다 다시 굴려 떨린다.
        float2 ArmPoint(float _i, float _k, float _a0, float _R, float _seed, float _tick)
        {
            if (_k < 0.5) return float2(0.0, 0.0);
            bool bTip = _k > ARM_SEGS - 0.5;
            float r = bTip ? _R * (0.9 + 0.1 * NGPlusHash(_i * 3.7 + _seed * 11.0)) : _R * _k / ARM_SEGS;
            float bend = (NGPlusHash(_i * 2.9 + _seed * 13.0) - 0.5) * 0.35 * (_k / ARM_SEGS); // 줄기 전체가 살짝 휜다
            float a = _a0 + bend;
            float2 dirG = float2(cos(a), sin(a));
            float2 sideG = float2(-dirG.y, dirG.x);
            float alt = fmod(_k, 2.0) < 0.5 ? 1.0 : -1.0;
            float amp = bTip ? 0.0 : (1.5 + 3.0 * NGPlusHash(_i * 7.1 + _k * 2.3 + _seed * 17.0))
                      * (0.6 + 0.4 * NGPlusHash(_i * 5.3 + _k * 9.7 + _tick * 1.31 + _seed * 3.0));
            float2 pg = dirG * r + sideG * (alt * amp);
            return float2(pg.x, pg.y * 0.5);
        }

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            float2 axisU, axisV;
            NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
            float ppu = _Ppu;
            float2 cpx = NGPlusCenterPx(input.uv, input.worldPos, axisU, axisV, ppu);
            float R = length(axisU) * ppu / (2.0 * _QuadPad); // 판정 반지름(픽셀, 가로)

            float2 rel = floor(input.worldPos * ppu) - cpx;  // 이 픽셀(정수, 중심 기준)
            float2 pc = rel + 0.5;                            // 픽셀 중심
            float2 g = float2(pc.x, pc.y * 2.0);              // 바닥 좌표(등각 보정)
            float rho = length(g);
            bool bChecker = NGPlusChecker(rel);

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float t = saturate(prm.r) * _Duration;
            float seed = prm.g * 37.0 + 1.0;
            float tick = floor(t * 30.0);
            bool bHot = _Overheat > 0.5;

            // 모든 요소가 닿는 가장 먼 거리(불꽃이 반지름 밖으로 조금 튄다) 밖이면 버린다.
            if (rho > R + 34.0) discard;

            // ── 4b) 불꽃 픽셀(맨 위): 균열이 지나간 자리에서 바깥·위로 튀었다 떨어진다.
            {
                int sparkCount = bHot ? 16 : 10;
                [loop] for (int j = 0; j < sparkCount; j++)
                {
                    float h1 = NGPlusHash(j * 3.1 + seed * 5.0);
                    float h2 = NGPlusHash(j * 5.7 + seed * 7.0 + 2.0);
                    float h3 = NGPlusHash(j * 7.9 + seed * 3.0 + 4.0);
                    float r0 = R * (0.25 + 0.7 * h2);
                    float ts = ArriveTime(r0 / R) + 0.01 * h3;
                    float a = t - ts;
                    float life = 0.15 + 0.09 * h3;
                    if (a < 0.0 || a > life) continue;
                    float phi = h1 * PI2;
                    float2 dirG = float2(cos(phi), sin(phi));
                    float2 start = float2(dirG.x * r0, dirG.y * r0 * 0.5);
                    // 출발점에서 너무 멀면 건너뛴다(가장 멀리 날아도 약 25픽셀).
                    float2 far = pc - start;
                    if (dot(far, far) > 900.0) continue;
                    float2 dirP = normalize(float2(dirG.x, dirG.y * 0.5));
                    float speed = 70.0 + 70.0 * h2;
                    float up = 80.0 + 60.0 * h1;
                    float u = a / life;
                    float2 p = start + dirP * (speed * (1.0 - exp(-7.0 * a)) / 7.0) + float2(0.0, max(0.0, up * a - SPARK_GRAVITY * a * a));
                    float2 d = rel - floor(p);
                    float2 ad = abs(d);
                    if (u < 0.28)
                    {
                        // 갓 튄 불꽃: 흰 심지 + 십자 날개
                        if (ad.x + ad.y < 0.5) return Output(_ColorWhite, 1.0);
                        if (ad.x + ad.y < 1.5) return Output(_ColorLight, 0.45);
                    }
                    else
                    {
                        if (ad.x + ad.y < 0.5)
                        {
                            if (u < 0.6) return Output(_ColorLight, 0.35);
                            if (u < 0.8) return Output(_ColorMid, 0.0);
                            if (bChecker) return Output(bHot ? _ColorAccent : _ColorDark, 0.0);
                        }
                        // 꼬리: 조금 전 자리에 한 픽셀
                        if (u < 0.55)
                        {
                            float a2 = max(a - 0.018, 0.0);
                            float2 p2 = start + dirP * (speed * (1.0 - exp(-7.0 * a2)) / 7.0) + float2(0.0, max(0.0, up * a2 - SPARK_GRAVITY * a2 * a2));
                            float2 d2 = abs(rel - floor(p2));
                            if (d2.x + d2.y < 0.5) return Output(_ColorMid, 0.0);
                        }
                    }
                }
            }

            // ── 4a) 방전 기둥: 균열 끝이 반지름에 닿는 순간 끝에서 위로 짧게 튄다.
            int armCount = bHot ? 8 : 6;
            float phiG = atan2(g.y, g.x);
            float tipAge = t - TIP_TIME;
            if (tipAge >= 0.0 && tipAge < 0.06)
            {
                [loop] for (int i = 0; i < armCount; i++)
                {
                    float a0 = (i + 0.6 * NGPlusHash(i * 1.7 + seed)) / armCount * PI2 + seed;
                    if (AngleGap(phiG, a0) > 0.9) continue;
                    float2 tip = floor(ArmPoint(i, ARM_SEGS, a0, R, seed, tick));
                    float height = 3.0 + floor(3.0 * NGPlusHash(i * 2.9 + seed + tick));
                    float dy = rel.y - tip.y;
                    if (dy < 1.0 || dy > height) continue;
                    // 한 번 꺾이는 기둥(중간부터 한 칸 옆)
                    float kink = dy > height * 0.5 ? (NGPlusHash(i + tick * 0.7 + seed) > 0.5 ? 1.0 : -1.0) : 0.0;
                    if (rel.x != tip.x + kink) continue;
                    return Output(tipAge < 0.025 ? _ColorWhite : _ColorLight, tipAge < 0.025 ? 1.0 : 0.5);
                }
            }

            // ── 2) 번개 균열
            float reach = R * (1.0 - (1.0 - saturate(t / TIP_TIME)) * (1.0 - saturate(t / TIP_TIME)));
            if (rho <= reach + 1.0 && rho > 1.5)
            {
                float stage = HeatStage(t - ArriveTime(rho / R));
                if (stage > 0.0)
                {
                    [loop] for (int n = 0; n < armCount; n++)
                    {
                        float a0 = (n + 0.6 * NGPlusHash(n * 1.7 + seed)) / armCount * PI2 + seed;
                        if (rho > 5.0 && AngleGap(phiG, a0) > 1.05) continue;
                        float halfThick = (stage < 1.5 && rho < R * 0.4) ? 1.0 : 0.5;
                        bool bHit = false;
                        float2 prev = ArmPoint(n, 0.0, a0, R, seed, tick);
                        float2 p2 = prev;
                        [unroll] for (int k = 1; k <= 6; k++)
                        {
                            float2 next = ArmPoint(n, k, a0, R, seed, tick);
                            if (NGPlusLinePx(pc, prev, next, halfThick) >= 0.0) bHit = true;
                            if (k == 3) p2 = next;
                            prev = next;
                        }
                        // 곁가지: 가운데 꼭짓점에서 비스듬히 짧게
                        if (!bHit && NGPlusHash(n * 4.3 + seed * 2.0) > 0.35)
                        {
                            float side = NGPlusHash(n * 6.1 + seed) > 0.5 ? 0.62 : -0.62;
                            float ba = a0 + side + (NGPlusHash(n * 8.3 + tick + seed) - 0.5) * 0.3;
                            float bl = R * (0.22 + 0.12 * NGPlusHash(n * 9.1 + seed));
                            float2 bEnd = p2 + float2(cos(ba) * bl, sin(ba) * bl * 0.5);
                            if (NGPlusLinePx(pc, p2, bEnd, 0.5) >= 0.0) bHit = true;
                        }
                        if (!bHit) continue;
                        if (stage < 1.5) return Output(_ColorWhite, 0.9);
                        if (stage < 2.5) return Output(_ColorLight, 0.45);
                        if (stage < 3.5) return Output(_ColorMid, 0.1);
                        if (bChecker) return Output(_ColorDark, 0.0);
                    }
                }
            }

            // ── 2b) 바닥 지직임: 균열이 반지름에 닿는 동안 고리 안 바닥에 흰·밝은 픽셀이 드문드문 튀며 깜빡인다(전기가 바닥을 기는 느낌).
            if (t > 0.08 && t < 0.15 && rho < R - 1.0)
            {
                float hs = NGPlusHash2(rel * 0.731 + float2(tick * 3.17, seed));
                if (hs > 0.965) return Output(hs > 0.99 ? _ColorWhite : _ColorLight, hs > 0.99 ? 0.8 : 0.3);
            }

            // ── 3) 판정 반지름 고리: 1픽셀 등각 타원. 바깥 픽셀 중 안쪽 이웃이 고리 안에 드는 것만 켠다.
            if (t > 0.015 && t < 0.22)
            {
                float ringR = max(reach, 3.0);
                // 주축 방향 이웃(바닥 좌표 기울기 (g.x, 4 g.y/2) 중 큰 쪽)
                bool bStepX = abs(g.x) >= abs(g.y * 2.0);
                float2 inner = bStepX ? float2(pc.x - sign(pc.x), pc.y) : float2(pc.x, pc.y - sign(pc.y));
                float rhoIn = length(float2(inner.x, inner.y * 2.0));
                if (rho >= ringR && rhoIn < ringR)
                {
                    float seg = floor((phiG / PI2 + 0.5) * 28.0);
                    bool bGap = NGPlusHash(seg * 1.9 + tick * 3.1 + seed) < 0.3;
                    if (t < 0.05) return Output(_ColorWhite, 0.85);
                    if (t < 0.11 && !bGap) return Output(_ColorLight, 0.4);
                    if (t < 0.16 && !bGap) return Output(_ColorMid, 0.05);
                    if (t >= 0.16 && bChecker && !bGap) return Output(_ColorDark, 0.0);
                }

                // 과열: 0.04초 늦게 따라오는 라일락 잔향 고리(점선)
                if (bHot && t > 0.05)
                {
                    float t2 = t - 0.04;
                    float echoR = max(R * (1.0 - (1.0 - saturate(t2 / TIP_TIME)) * (1.0 - saturate(t2 / TIP_TIME))) - 3.0, 2.0);
                    if (rho >= echoR && rhoIn < echoR && bChecker) return Output(_ColorAccent, 0.2);
                }
            }

            // ── 1) 밑동 섬광
            if (t < 0.04)
            {
                if (rho < 3.5) return Output(_ColorWhite, 1.0);
                if (rho < 6.5) return Output(t < 0.02 ? _ColorWhite : _ColorLight, 0.7);
            }
            else if (t < 0.08)
            {
                if (rho < 2.5) return Output(_ColorLight, 0.6);
            }

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusShockPulse2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusShockPulseForward"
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
