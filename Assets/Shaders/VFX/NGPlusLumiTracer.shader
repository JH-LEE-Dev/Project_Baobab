Shader "Custom/VFX/NGPlusLumiTracer"
{
    // 새 게임+ 루미 타격 - 루미에서 나무까지 쏜살같이 날아가는 요정 화살.
    // 1) 머리: 흰 심지 + 십자 날개의 작은 별(날아가는 동안만)
    // 2) 꼬리: 머리 뒤 1픽셀 선이 흰빛 → 밝은 금 → 금 → 짙은 금(체커)으로 단계 띠를 이루고, 꽂힌 뒤 머리 쪽으로 빠르게 빨려 든다.
    // 3) 요정 가루: 머리가 지나간 자리에 금가루가 드문드문 남아 반짝이며 천천히 떨어진다(일부는 십자 별). 꼬리가 사라진 뒤에도 잠깐 남는다.
    // 월드 32PPU 격자에 찍고(쿼드가 비스듬해도 픽셀은 화면 격자와 나란하다), 출력은 불투명 + 발광 배율. 사라질 때는 크기·체커로.
    // 쿼드는 출발점 뒤와 도착점 앞에 여백을 둬 휘는 길과 요정 가루를 함께 덮는다.
    // SpriteRenderer.color: r = 비행 시간 비율, g = 착탄 후 경과 비율, b = 궤적·무늬 씨앗, a = 비행 시간(초).
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorWhite ("White", Color) = (1, 0.98, 0.9, 1)
        _ColorLight ("Light", Color) = (1, 0.9, 0.62, 1)
        _ColorMid ("Mid", Color) = (1, 0.72, 0.36, 1)
        _ColorDark ("Dark", Color) = (0.9, 0.45, 0.25, 1)
        _GlowMin ("Glow Min", Float) = 1.0
        _GlowMax ("Glow Max", Float) = 2.8
        _FadeTime ("Fade Time (sec, C# TracerFadeTime과 같게)", Float) = 0.24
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
            float _FadeTime;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        static const float DUST_FALL = 16.0;    // 가루가 떨어지는 속도(픽셀/초)
        static const float CURVE_END = 0.64;
        static const int TRAIL_SEGMENTS = 12;
        static const float ARC_WIDTH_SCALE = 0.56;
        // LumiCompanion의 TracerBackPadding, TracerFrontPadding, TracerSideOffset과 같은 월드 거리.
        static const float BACK_PADDING = 1.65;
        static const float FRONT_PADDING = 0.3;
        static const float SIDE_OFFSET = 0.37;

        // 루미 쪽에서 잠깐 뒤로 빠져 한쪽으로 돌고, 접선 방향을 유지하며 나무로 가속한다.
        float2 FlightPoint(float _time, float2 _target, float2 _turn, float2 _pullback, float2 _approach)
        {
            if (_time >= CURVE_END)
            {
                float u = (_time - CURVE_END) / (1.0 - CURVE_END);
                return lerp(_turn, _target, u * (0.35 + 0.65 * u));
            }

            float t = _time / CURVE_END;
            float s = 1.0 - t;
            return 3.0 * s * s * t * _pullback + 3.0 * s * t * t * _approach + t * t * t * _turn;
        }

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
            float quadLength = length(axisU);
            float2 dir = axisU / max(quadLength, 1e-5);
            float2 nrm = float2(-dir.y, dir.x);
            float distance = max((quadLength - BACK_PADDING - FRONT_PADDING) * ppu, 1.0);
            float2 pix = floor(input.worldPos * ppu);

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float head01 = saturate(prm.r);
            float fade = saturate(prm.g);
            float seed = prm.b * 43.0 + 1.0;
            float sideSign = prm.b < 0.5 ? -1.0 : 1.0;
            float2 originPx = (input.worldPos - axisU * input.uv.x - axisV * (input.uv.y - 0.5)
                + dir * BACK_PADDING - nrm * (sideSign * SIDE_OFFSET)) * ppu;
            float arcSize = clamp(distance * 0.57, 22.0, 50.0) * lerp(0.82, 1.0, frac(prm.b * 2.0));
            float arc = arcSize * sideSign;
            float2 target = float2(distance, 0.0);
            // 뒤로 빠지는 깊이와 착탄 접선을 구한 뒤, 옆 폭만 눌러 더 날카롭게 감는다.
            float2 turn = float2(min(distance * 0.28, 26.0), arc);
            float2 pullback = float2(-arcSize * 1.62, arc * 0.65);
            float2 approach = turn - normalize(target - turn) * (arcSize * 1.22);
            turn.y *= ARC_WIDTH_SCALE;
            pullback.y *= ARC_WIDTH_SCALE;
            approach.y *= ARC_WIDTH_SCALE;
            bool bChecker = NGPlusChecker(pix);

            // 요정 가루는 화살이 실제로 지나간 위치에서 떨어진다.
            [loop] for (int i = 0; i < 10; i++)
            {
                float k = (float)i;
                float h1 = NGPlusHash(k * 1.91 + seed);
                if (h1 < 0.32) continue;
                float born = (k + NGPlusHash(k * 2.37 + seed)) * 0.1;
                if (born > head01) break;
                float age = (head01 - born) * input.color.a + fade * _FadeTime;
                float life = 0.17 + 0.10 * NGPlusHash(k * 3.13 + seed);
                if (age >= life) continue;
                float u = age / life;
                float2 dustPosition = FlightPoint(born, target, turn, pullback, approach);
                float side = (NGPlusHash(k * 4.7 + seed) - 0.5) * 6.0;
                float2 dust = floor(originPx + dir * dustPosition.x + nrm * (dustPosition.y + side) + float2(0.0, -DUST_FALL * age));
                float2 delta = abs(pix - dust);
                float manhattan = delta.x + delta.y;
                if (h1 > 0.78 && u < 0.5)
                {
                    if (manhattan < 0.5) return Output(_ColorWhite, 0.9);
                    if (manhattan < 1.5) return Output(_ColorLight, 0.35);
                }
                else if (manhattan < 0.5)
                {
                    if (u < 0.35) return Output(_ColorLight, 0.5);
                    if (u < 0.7) return Output(_ColorMid, 0.1);
                    if (bChecker && NGPlusHash(k + NGPlusTick30() + seed) > 0.35) return Output(_ColorDark, 0.0);
                }
            }

            float2 head = FlightPoint(head01, target, turn, pullback, approach);
            float2 headPx = floor(originPx + dir * head.x + nrm * head.y);
            if (fade <= 0.0)
            {
                float2 d = abs(pix - headPx);
                if (d.x + d.y < 0.5) return Output(_ColorWhite, 1.0);
                if ((d.x < 0.5 && d.y < 2.5) || (d.y < 0.5 && d.x < 2.5)) return Output(d.x + d.y < 1.5 ? _ColorWhite : _ColorLight, 0.7);
            }

            // 머리에서 시간을 거슬러 가며 연결하면 꼬리도 같은 곡선을 그리고, 꽂히면 머리 쪽으로 줄어든다.
            float trail = min(head01, lerp(0.49, 0.18, saturate((distance - 45.0) / 130.0))) * saturate(1.0 - fade * 3.0);
            float2 previous = headPx;
            [loop] for (int j = 1; j <= TRAIL_SEGMENTS && trail > 0.001; j++)
            {
                float fraction = j / (float)TRAIL_SEGMENTS;
                float2 trailPosition = FlightPoint(head01 - trail * fraction, target, turn, pullback, approach);
                float2 samplePx = floor(originPx + dir * trailPosition.x + nrm * trailPosition.y);
                if (all(previous == samplePx)) continue;
                float segmentProgress = NGPlusLinePx(pix, previous, samplePx, 0.5);
                if (segmentProgress >= 0.0)
                {
                    float k = (j - 1.0 + segmentProgress) / TRAIL_SEGMENTS;
                    if (k < 0.2) return Output(_ColorWhite, 0.85);
                    if (k < 0.45) return Output(_ColorLight, 0.45);
                    if (k < 0.75) return Output(_ColorMid, 0.1);
                    if (bChecker) return Output(_ColorDark, 0.0);
                }
                previous = samplePx;
            }

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusLumiTracer2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusLumiTracerForward"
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
