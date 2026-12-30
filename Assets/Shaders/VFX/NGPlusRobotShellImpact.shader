Shader "Custom/VFX/NGPlusRobotShellImpact"
{
    // 새 게임+ 벌목 로봇+ 포탄이 나무 한 그루를 꿰뚫는 순간. 쿼드의 가로 축이 포탄 진행 방향이다.
    //  1) 맞은 자리의 백열 섬광  2) 옆으로 찢어지며 벌어지는 충격 조각  3) 앞뒤로 터지는 불길(뚫고 나가는 쪽이 길다)  4) 남는 연기
    // SpriteRenderer.color: r = 진행(0 → 1), g = 씨앗. 뚫은 자리는 쿼드 가로의 _PivotU 지점, 세로 가운데.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorWhite ("White (백열, a = 발광)", Color) = (1, 1, 0.9, 1)
        _ColorHot ("Hot (a = 발광)", Color) = (1, 0.88, 0.3, 0.5)
        _ColorFire ("Fire (a = 발광)", Color) = (1, 0.5, 0.1, 0.35)
        _ColorEmber ("Ember (a = 발광)", Color) = (0.75, 0.2, 0.08, 0.1)
        _ColorSmoke ("Smoke", Color) = (0.84, 0.81, 0.75, 0)
        _SmokeAlpha ("Smoke Alpha (연기가 가장 짙은 곳)", Range(0, 1)) = 0.72
        _GlowMax ("Glow Max", Float) = 2.6
        _PivotU ("Pivot U (C# ImpactPivotU와 같게)", Float) = 0.3
        _Duration ("Duration (sec, C# ImpactDuration과 같게)", Float) = 0.42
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
            float _GlowMax;
            float _SmokeAlpha;
            float _PivotU;
            float _Duration;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        static const float RING_TIME = 0.17;
        static const float SMOKE_FPS = 24.0;   // 연기 뭉치는 도트 애니처럼 끊어 움직인다
        static const float RING_SQUASH = 0.36; // 진행 방향으로 눌린 비율(옆에서 본 고리)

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
            float2 originPx = (input.worldPos - axisU * (input.uv.x - _PivotU) - axisV * (input.uv.y - 0.5)) * _Ppu;
            float2 pix = floor(input.worldPos * _Ppu);
            float2 v = pix + 0.5 - originPx;
            float2 p = float2(dot(v, dir), dot(v, nrm));

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float t = saturate(prm.r) * _Duration;
            float seed = floor(prm.g * 61.0 + 1.0);

            float dither = NGPlusBayer4(pix) - 0.5;

            // 섬광: 옆으로 긴 네 갈래 별. 심지만 희고 가장자리는 노란 디더로 풀린다.
            float flash = 1.0 - saturate(t / 0.07);
            float star = sqrt(abs(p.x) / (22.0 * flash + 5.0)) + sqrt(abs(p.y) / (32.0 * flash + 4.0));
            if (flash > 0.0 && star < 1.0) return Lit(star + dither * 0.2 < 0.78 ? _ColorWhite : _ColorHot);

            // 충격 조각: 고리의 굵은 데만 서너 토막으로 남아 벌어지다 얇은 데부터 사라진다.
            float rt = saturate(t / RING_TIME);
            if (rt < 1.0)
            {
                float ease = 1.0 - pow(1.0 - rt, 3.0);
                float2 e = float2((p.x - 3.0 - 16.0 * ease) / RING_SQUASH, p.y);
                float r = lerp(6.0, 33.0, ease);
                float l = length(e);
                float grad = length(float2(e.x / RING_SQUASH, e.y)) / max(l, 0.01); // 눌린 축에서도 두께를 픽셀로 고르게
                float dist = abs(l - r) / max(grad, 1.0);
                float2 around = e / max(l, 0.01);
                float thick = lerp(4.0, 3.0, rt) * saturate((NGPlusNoise2(around * 1.9 + seed * 3.1) - lerp(0.36, 0.72, rt)) * 4.5);
                if (thick > 0.45 && dist < thick) return Heat(0.1 + rt * 0.72 + dist / thick * 0.2);
            }

            // 뚫고 나가는 불길
            if (t < 0.2)
            {
                float grow = 1.0 - pow(1.0 - saturate(t / 0.06), 2.0);
                float jet = NGPlusBlast(p - float2(2.0, 0.0), lerp(54.0, 74.0, NGPlusHash(seed * 1.9)) * grow, 12.0, saturate((t - 0.035) / 0.165), seed);
                if (jet >= 0.0) return Heat(jet + dither * 0.14);

                // 들어온 쪽으로 짧게 되튀는 불길 두 갈래
                float back = saturate((t - 0.02) / 0.09);
                [loop] for (int j = 0; j < 2; j++)
                {
                    float h = NGPlusHash(j * 5.1 + seed * 1.7);
                    float a = 2.35 + h * 0.35;
                    float2 way = float2(cos(a), sin(a) * (j == 0 ? 1.0 : -1.0));
                    float spray = NGPlusBlast(float2(dot(p, way), p.y * way.x - p.x * way.y), lerp(20.0, 30.0, h) * grow * (1.0 - back * 0.6), 5.0, back, seed + j * 3.0);
                    if (spray >= 0.0 && back < 1.0) return Heat(spray + 0.12 + dither * 0.14);
                }
            }

            // 연기: 뚫고 나간 쪽으로 밀려 나가며 한 덩어리로 부푼다.
            if (t > 0.03)
            {
                float st = NGPlusStepTime(t, SMOKE_FPS);
                float push = 1.0 - exp(-st * 11.0);
                float2 up = float2(dir.y, dir.x); // 화면 위쪽을 진행 축으로 옮긴 값
                float density = 0.0;
                float lit = 0.0;
                [loop] for (int m = 0; m < 6; m++)
                {
                    float2 h = float2(NGPlusHash(m * 2.7 + seed), NGPlusHash(m * 4.3 + seed * 1.3));
                    float ang = (m - 2.5) * 0.23 + (h.y - 0.5) * 0.2;
                    float r = lerp(5.0, 19.0, push) * lerp(0.65, 1.05, h.y);
                    float2 d = p - float2(cos(ang), sin(ang)) * lerp(8.0, 50.0, h.x) * push - up * 14.0 * st;
                    float w = NGPlusPuff(d, r);
                    density += w;
                    lit += w * dot(d, up) / r;
                }
                half4 smoke = NGPlusSmoke(density, lit * 2.2 / max(density, 1e-3), (v - dir * 30.0 * push) / 7.0 + seed, st / _Duration, st, _ColorFire.rgb, _ColorSmoke.rgb, pix);
                if (smoke.a > 0.0h) return half4(smoke.rgb, (half)(smoke.a * _SmokeAlpha));
            }

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotShellImpact2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotShellImpactForward"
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
