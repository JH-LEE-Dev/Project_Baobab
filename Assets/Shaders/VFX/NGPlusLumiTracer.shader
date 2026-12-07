Shader "Custom/VFX/NGPlusLumiTracer"
{
    // 새 게임+ 루미 타격 - 루미에서 나무까지 쏜살같이 날아가는 요정 화살.
    // 1) 머리: 흰 심지 + 십자 날개의 작은 별(날아가는 동안만)
    // 2) 꼬리: 머리 뒤 1픽셀 선이 흰빛 → 밝은 금 → 금 → 짙은 금(체커)으로 단계 띠를 이루고, 꽂힌 뒤 머리 쪽으로 빠르게 빨려 든다.
    // 3) 요정 가루: 머리가 지나간 자리에 금가루가 드문드문 남아 반짝이며 천천히 떨어진다(일부는 십자 별). 꼬리가 사라진 뒤에도 잠깐 남는다.
    // 월드 32PPU 격자에 찍고(쿼드가 비스듬해도 픽셀은 화면 격자와 나란하다), 출력은 불투명 + 발광 배율. 사라질 때는 크기·체커로.
    // 쿼드: SpriteRenderer(1유닛 정사각 FullRect)를 (길이, 폭)으로 늘려 출발점 ~ 도착점 사이에 놓는다.
    // SpriteRenderer.color: r = 머리 위치(0 → 1, 길이 비율), g = 도착 뒤 경과(0 → 1, _FadeTime초), b = 무늬 씨앗.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorWhite ("White", Color) = (1, 0.98, 0.9, 1)
        _ColorLight ("Light", Color) = (1, 0.9, 0.62, 1)
        _ColorMid ("Mid", Color) = (1, 0.72, 0.36, 1)
        _ColorDark ("Dark", Color) = (0.9, 0.45, 0.25, 1)
        _GlowMin ("Glow Min", Float) = 1.0
        _GlowMax ("Glow Max", Float) = 2.8
        _FlightTime ("Flight Time (sec, C# TracerFlightTime과 같게)", Float) = 0.07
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
            float _FlightTime;
            float _FadeTime;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        static const float DUST_SPACING = 5.0;  // 가루 후보 간격(픽셀)
        static const float DUST_FALL = 16.0;    // 가루가 떨어지는 속도(픽셀/초)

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
            float lenPx = length(axisU) * ppu;
            float2 dir = axisU / max(length(axisU), 1e-5);
            float2 nrm = float2(-dir.y, dir.x);
            float major = max(abs(dir.x), abs(dir.y));

            float2 originPx = (input.worldPos - axisU * input.uv.x - axisV * (input.uv.y - 0.5)) * ppu;
            float2 pix = floor(input.worldPos * ppu);
            float2 v = pix + 0.5 - originPx;
            float along = dot(v, dir);
            float perp = dot(v, nrm);
            float minor = abs(perp) / major;

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float head01 = saturate(prm.r);
            float head = head01 * lenPx;
            float fade = saturate(prm.g);
            float seed = prm.b * 43.0 + 1.0;
            float now = head01 * _FlightTime + fade * _FadeTime; // 쏜 뒤 경과 시간
            bool bChecker = NGPlusChecker(pix);

            // ── 3) 요정 가루(맨 위)
            {
                float k0 = floor(along / DUST_SPACING);
                [unroll] for (int dk = -1; dk <= 1; dk++)
                {
                    float k = k0 + dk;
                    float h1 = NGPlusHash(k * 1.91 + seed);
                    if (h1 < 0.4) continue; // 절반쯤만 남긴다
                    float alongK = (k + NGPlusHash(k * 2.37 + seed)) * DUST_SPACING;
                    if (alongK < 3.0 || alongK > lenPx - 2.0) continue;
                    float born = alongK / lenPx * _FlightTime;
                    float a = now - born;
                    float life = 0.14 + 0.10 * NGPlusHash(k * 3.13 + seed);
                    if (a < 0.0 || a > life) continue;
                    float u = a / life;
                    float side = (NGPlusHash(k * 4.7 + seed) - 0.5) * 6.0;
                    float2 mp = floor(originPx + dir * alongK + nrm * side + float2(0.0, -DUST_FALL * a));
                    float2 d = abs(pix - mp);
                    float dm = d.x + d.y;
                    bool bStar = h1 > 0.78;
                    // 반짝임: 뒤쪽 절반은 30프레임마다 켜졌다 꺼진다
                    float tick = floor(now * 30.0);
                    if (u > 0.45 && NGPlusHash(k * 5.3 + tick * 1.7 + seed) < 0.35) continue;
                    if (bStar && u < 0.5)
                    {
                        if (dm < 0.5) return Output(_ColorWhite, 0.9);
                        if (dm < 1.5) return Output(_ColorLight, 0.35);
                    }
                    else if (dm < 0.5)
                    {
                        if (u < 0.35) return Output(_ColorLight, 0.5);
                        if (u < 0.7) return Output(_ColorMid, 0.1);
                        if (bChecker) return Output(_ColorDark, 0.0);
                    }
                }
            }

            // ── 1) 머리: 날아가는 동안만, 화면 격자 기준 작은 십자 별
            if (fade <= 0.0)
            {
                float2 hp = floor(originPx + dir * head);
                float2 d = abs(pix - hp);
                if (d.x + d.y < 0.5) return Output(_ColorWhite, 1.0);
                if ((d.x < 0.5 && d.y < 2.5) || (d.y < 0.5 && d.x < 2.5)) return Output(d.x + d.y < 1.5 ? _ColorWhite : _ColorLight, 0.7);
            }

            // ── 2) 꼬리: 꽂힌 뒤에는 머리 쪽으로 빨려 든다.
            float bp = head - along;
            float trail = min(lenPx, 40.0) * saturate(1.0 - fade * 3.0);
            if (minor < 0.5 && bp >= 0.0 && bp < trail && along >= 0.0)
            {
                float k = bp / max(trail, 1e-3);
                if (bp < 3.0 || k < 0.2) return Output(_ColorWhite, 0.85);
                if (k < 0.45) return Output(_ColorLight, 0.45);
                if (k < 0.75) return Output(_ColorMid, 0.1);
                if (bChecker) return Output(_ColorDark, 0.0);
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
