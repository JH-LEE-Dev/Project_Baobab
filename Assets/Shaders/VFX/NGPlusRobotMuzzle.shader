Shader "Custom/VFX/NGPlusRobotMuzzle"
{
    // 새 게임+ 벌목 로봇+의 포구. 쿼드 중심이 포구, 가로 축이 드론이 보는 방향이다.
    //  장전: 포구가 달아오르고 앞쪽의 불씨가 곧게 빨려 든다. 다 차면 짧게 번쩍인다.
    //  발사 뒤: 달아오른 포구가 식고 가는 연기 한 줄기가 위로 풀린다. 포구 화염 자체는 포탄(NGPlusRobotShell)이 그린다.
    // SpriteRenderer.color: r = 장전(0 → 1), g = 발사 뒤 진행(0 = 없음, → 1), b = 씨앗
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorWhite ("White (백열, a = 발광)", Color) = (1, 1, 0.9, 1)
        _ColorHot ("Hot (a = 발광)", Color) = (1, 0.88, 0.3, 0.5)
        _ColorFire ("Fire (a = 발광)", Color) = (1, 0.5, 0.1, 0.35)
        _ColorEmber ("Ember (a = 발광)", Color) = (0.75, 0.2, 0.08, 0.1)
        _ColorSmoke ("Smoke", Color) = (0.84, 0.81, 0.75, 0)
        _SmokeAlpha ("Smoke Alpha (캐릭터 가까이라 옅게)", Range(0, 1)) = 0.42
        _GlowMax ("Glow Max", Float) = 2.6
        _CoolTime ("Cool Time (sec, C# CoolDuration과 같게)", Float) = 0.55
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

        CBUFFER_START(UnityPerMaterial)
            half4 _ColorWhite;
            half4 _ColorHot;
            half4 _ColorFire;
            half4 _ColorEmber;
            half4 _ColorSmoke;
            float _SmokeAlpha;
            float _GlowMax;
            float _CoolTime;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        static const int MOTES = 7;
        static const float MOTE_REACH = 21.0;  // 불씨가 빨려 들기 시작하는 거리(픽셀)
        static const float SMOKE_FPS = 24.0;

        half4 Lit(half4 _color)
        {
            return half4((half3)(_color.rgb * lerp(1.0, _GlowMax, _color.a)), 1.0h);
        }

        half4 Heat(float _cool)
        {
            return Lit(_cool < 0.34 ? _ColorWhite : (_cool < 0.6 ? _ColorHot : (_cool < 0.92 ? _ColorFire : _ColorEmber)));
        }

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            float2 axisU, axisV;
            NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
            float2 dir = axisU / max(length(axisU), 1e-5);
            float2 nrm = float2(-dir.y, dir.x);
            float2 originPx = NGPlusCenterPx(input.uv, input.worldPos, axisU, axisV, _Ppu);
            float2 pix = floor(input.worldPos * _Ppu);
            float2 v = pix - originPx;
            float2 p = float2(dot(v, dir), dot(v, nrm));

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float charge = saturate(prm.r);
            float after = saturate(prm.g);
            float seed = floor(prm.b * 41.0 + 1.0);
            float tick = NGPlusTick30();
            float dither = NGPlusBayer4(pix) - 0.5;

            if (charge > 0.0)
            {
                float flick = NGPlusHash(floor(tick * 0.5) * 1.7 + seed);

                // 다 찬 순간의 짧은 번쩍임
                float full = saturate((charge - 0.82) / 0.18);
                float arm = 5.0 + 6.0 * full * flick;
                if (full > 0.0 && min(abs(v.x), abs(v.y)) < 0.5 && max(abs(v.x), abs(v.y)) < arm) return Lit(_ColorHot);

                // 달아오르는 포구
                float r = lerp(1.6, 5.2, charge) + (flick - 0.5) * 0.9;
                float d = length(p * float2(1.15, 0.9));
                if (d < r) return Heat(1.12 - charge * 0.95 + (d * d) / (r * r) * 0.5 + dither * 0.22);

                // 앞쪽에서 곧게 빨려 드는 불씨
                [loop] for (int i = 0; i < MOTES; i++)
                {
                    float h = NGPlusHash(i * 3.7 + seed);
                    float run = _Time.y * lerp(2.4, 3.6, h) + h * 7.0;
                    float lap = floor(run);
                    float k = run - lap;
                    float h2 = NGPlusHash(lap * 5.3 + i * 1.9 + seed);
                    if (h2 > 0.35 + 0.65 * charge) continue;
                    float ang = (NGPlusHash(lap * 2.1 + i * 4.7) - 0.5) * 3.4;
                    float2 way = dir * cos(ang) + nrm * sin(ang);
                    float dist = lerp(MOTE_REACH * lerp(0.65, 1.0, h), 2.0, k * k);
                    float2 m = floor(way * dist + 0.5);
                    float line2 = NGPlusLinePx(v, m, floor(way * (dist + 1.0 + 3.0 * k) + 0.5), 0.5);
                    if (all(v == m) || line2 >= 0.0) return Lit(k < 0.3 ? _ColorEmber : (k < 0.7 ? _ColorFire : _ColorHot));
                }
            }

            // 둘레의 열기: 두 단계 옅은 불빛, 경계만 디더로 푼다(불씨 뒤에 깔린다).
            if (charge > 0.0)
            {
                float r = 3.0 + 7.5 * charge;
                float halo = NGPlusDitherStep(saturate(1.15 * (1.0 - length(p) / r)) * (0.4 + 0.6 * charge), 2.0, 0.8, pix);
                if (halo > 0.0) return half4(_ColorFire.rgb, (half)(halo * 0.5));
            }

            if (after > 0.0)
            {
                float t = after * _CoolTime;

                // 식어 가는 포구
                float cool = t / 0.4;
                float r = 4.6 * sqrt(saturate(1.0 - cool));
                float d = length(p * float2(1.3, 0.9));
                if (cool < 1.0 && d < r) return Heat(0.15 + cool * 0.95 + (d * d) / (r * r) * 0.3 + dither * 0.25);

                // 위로 풀리는 가는 연기 한 줄기
                float st = NGPlusStepTime(t, SMOKE_FPS);
                float density = 0.0;
                float lit = 0.0;
                [loop] for (int m = 0; m < 4; m++)
                {
                    float born = 0.05 + m * 0.07;
                    float a = st - born;
                    if (a <= 0.0) continue;
                    float h = NGPlusHash(m * 2.7 + seed);
                    float2 c = dir * (3.0 + 7.0 * (1.0 - exp(-a * 8.0))) + float2(sin(a * 9.0 + seed + m) * 2.2, 46.0 * a);
                    float pr = lerp(2.2, 6.0, saturate(a / 0.35)) * lerp(0.8, 1.15, h);
                    float w = NGPlusPuff(v - c, pr) * saturate(1.35 - a / 0.34);
                    density += w;
                    lit += w * (v.y - c.y) / pr;
                }
                half4 smoke = NGPlusSmoke(density, lit * 2.0 / max(density, 1e-3), (v - float2(0.0, 40.0 * st)) / 5.0 + seed, after, st, _ColorFire.rgb, _ColorSmoke.rgb, pix);
                if (smoke.a > 0.0h) return half4(smoke.rgb, (half)(smoke.a * _SmokeAlpha));
            }

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotMuzzle2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotMuzzleForward"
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
