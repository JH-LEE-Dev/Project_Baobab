Shader "Custom/VFX/NGPlusRobotBolt"
{
    // 새 게임+ 벌목 로봇+ 관통 투사체. 화면 끝까지 꿰뚫고 날아가는 전기 레일탄.
    // 1) 총구 섬광: 쏘는 순간 흰 마름모 + 짧은 십자 빛살 → 작은 점
    // 2) 탄두: 흰 심지가 3픽셀 두께로 길쭉한 탄(앞 끝 1픽셀 뾰족)
    // 3) 레일: 탄두가 지나간 자리에 1픽셀 선이 남아 지나간 순서대로 식는다(흰 → 밝은 색 → 중간 → 짙은 색 → 체커).
    //    갓 지나간 구간은 3픽셀 두께로 달아올라 있다.
    // 4) 방전 나선: 탄두 뒤로 두 가닥 전기 줄이 레일을 감고 돌며 뒤로 갈수록 좁아진다.
    // 5) 불꽃: 탄두가 지나가며 일정 간격으로 양옆에 불꽃 픽셀을 흘리고, 불꽃은 감속하며 식는다.
    // 과열(_Overheat = 1)이면 불꽃이 촘촘해지고 한 가닥 나선과 불꽃 끝이 라일락이 된다.
    // 쿼드는 회전해 있어도 픽셀은 월드 32PPU 격자에 찍는다(본편 픽셀 그림과 격자가 어긋나지 않는다). 출력은 불투명 + 발광 배율.
    // 쿼드: SpriteRenderer(1유닛 정사각 FullRect)를 (길이, 폭)으로 늘려 출발점 ~ 화면 끝 사이에 놓는다.
    // SpriteRenderer.color: r = 탄두 위치(0 → 1, 길이 비율), g = 도착 뒤 사라짐(0 → 1), b = 무늬 씨앗.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorWhite ("White", Color) = (1, 1, 0.92, 1)
        _ColorLight ("Light", Color) = (1, 0.96, 0.55, 1)
        _ColorMid ("Mid", Color) = (1, 0.84, 0.18, 1)
        _ColorDark ("Dark", Color) = (0.86, 0.52, 0.08, 1)
        _ColorAccent ("Accent (과열 나선·불꽃 끝)", Color) = (0.86, 0.52, 0.08, 1)
        _GlowMin ("Glow Min", Float) = 1.0
        _GlowMax ("Glow Max", Float) = 2.6
        _Overheat ("Overheat (0/1)", Float) = 0
        _Speed ("Speed (월드/초, NGPlusTuning.RobotBoltSpeed와 같게)", Float) = 48
        _FadeTime ("Fade Time (sec, C# BoltFadeDuration과 같게)", Float) = 0.16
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
            float _Speed;
            float _FadeTime;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        static const float RAIL_LIFE = 0.24;   // 레일 한 점이 완전히 식는 시간
        static const float HELIX_LEN = 72.0;   // 나선이 감기는 길이(픽셀, 탄두 뒤)
        static const float MUZZLE_AHEAD = 6.0; // 총구 섬광 중심(출발점에서 앞으로, 픽셀)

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
            float major = max(abs(dir.x), abs(dir.y)); // 주축 성분 - 선 두께를 주축 방향 픽셀로 잰다

            // 출발점(쿼드 왼쪽 끝 가운데, 픽셀 좌표)과 이 픽셀 중심의 진행·옆 거리
            float2 originPx = (input.worldPos - axisU * input.uv.x - axisV * (input.uv.y - 0.5)) * ppu;
            float2 pix = floor(input.worldPos * ppu);
            float2 v = pix + 0.5 - originPx;
            float along = dot(v, dir);
            float perp = dot(v, nrm);
            float minor = abs(perp) / major;

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float head = saturate(prm.r) * lenPx;
            float fade = saturate(prm.g);
            float seed = prm.b * 41.0 + 1.0;
            float speedPx = _Speed * ppu;
            float fadeSec = fade * _FadeTime;
            bool bHot = _Overheat > 0.5;
            bool bChecker = NGPlusChecker(pix);
            float bp = head - along; // 탄두에서 몇 픽셀 뒤인가

            // ── 5) 불꽃(맨 위)
            {
                float spacing = bHot ? 9.0 : 14.0;
                float k0 = floor(along / spacing);
                [unroll] for (int dk = -1; dk <= 1; dk++)
                {
                    float k = k0 + dk;
                    float hk = NGPlusHash(k * 1.37 + seed);
                    float alongK = (k + 0.2 + 0.6 * hk) * spacing;
                    float a = (head - alongK) / speedPx + fadeSec * 1.6;
                    float life = 0.12 + 0.07 * NGPlusHash(k * 2.71 + seed);
                    if (alongK < MUZZLE_AHEAD * 2.0 || alongK > lenPx || a < 0.0 || a > life) continue;
                    float side = hk > 0.5 ? 1.0 : -1.0;
                    float vel = 40.0 + 40.0 * NGPlusHash(k * 3.9 + seed);
                    float u = a / life;
                    float pe = side * (1.5 + vel * (1.0 - exp(-8.0 * a)) / 8.0);
                    float al = alongK - 25.0 * a;
                    float2 sp = floor(originPx + dir * al + nrm * pe);
                    float2 d = abs(pix - sp);
                    if (d.x + d.y < 0.5)
                    {
                        if (u < 0.3) return Output(_ColorWhite, 0.9);
                        if (u < 0.65) return Output(_ColorLight, 0.35);
                        if (u < 0.85) return Output(_ColorMid, 0.0);
                        if (bChecker) return Output(bHot ? _ColorAccent : _ColorDark, 0.0);
                    }
                    if (u < 0.45)
                    {
                        float a2 = max(a - 0.016, 0.0);
                        float pe2 = side * (1.5 + vel * (1.0 - exp(-8.0 * a2)) / 8.0);
                        float2 sp2 = floor(originPx + dir * (alongK - 25.0 * a2) + nrm * pe2);
                        float2 d2 = abs(pix - sp2);
                        if (d2.x + d2.y < 0.5) return Output(_ColorLight, 0.3);
                    }
                }
            }

            // ── 1) 총구 섬광: 화면 격자 기준 마름모·십자(쏜 뒤 시간 = 탄두가 간 거리 / 속도)
            float tm = head / speedPx + fadeSec;
            if (tm < 0.085)
            {
                float2 mz = floor(originPx + dir * MUZZLE_AHEAD);
                float2 d = abs(pix - mz);
                float dm = d.x + d.y;
                if (tm < 0.035)
                {
                    if (dm <= 3.0) return Output(_ColorWhite, 1.0);
                    if ((d.y == 0.0 && d.x <= 7.0) || (d.x == 0.0 && d.y <= 5.0)) return Output(_ColorLight, 0.6);
                }
                else if (tm < 0.06)
                {
                    if (dm <= 1.0) return Output(_ColorWhite, 0.9);
                    if ((d.y == 0.0 && d.x <= 4.0) || (d.x == 0.0 && d.y <= 3.0)) return Output(_ColorMid, 0.15);
                }
                else if (dm < 0.5) return Output(_ColorLight, 0.4);
            }

            // ── 2) 탄두(날아가는 동안만)
            if (fade <= 0.0 && bp >= -1.0 && bp <= 9.0)
            {
                if (minor < 0.5) return Output(_ColorWhite, 1.0);
                if (bp >= 1.0 && bp <= 5.0 && minor < 1.5) return Output(_ColorWhite, 0.85);
                if (bp >= 2.0 && bp <= 4.0 && minor < 2.5) return Output(_ColorLight, 0.5);
            }

            if (along < 0.0 || bp < 0.0) discard;

            // ── 4) 방전 나선: 탄두 뒤 HELIX_LEN 픽셀 동안 두 가닥이 레일을 감는다.
            //    레일 앞을 지나는 반 바퀴만 밝게, 뒤로 도는 반 바퀴는 성기게(체커) 그려 꼬인 줄로 읽히게 한다.
            if (fade <= 0.0 && bp > 4.0 && bp < HELIX_LEN)
            {
                float amp = 3.2 * (1.0 - bp / HELIX_LEN) + 0.8;
                float ph = along * 0.36 + seed * 6.0;
                float s1 = sin(ph);
                float c1 = cos(ph);
                bool bNear = bp < 26.0;
                [unroll] for (int strand = 0; strand < 2; strand++)
                {
                    float sgn = strand == 0 ? 1.0 : -1.0;
                    float off = amp * s1 * sgn;
                    if (abs(off) < 0.9) continue;            // 레일 위를 지나는 자리는 레일이 덮는다
                    if (abs(perp - off) / major >= 0.5) continue;
                    bool bFront = c1 * sgn > 0.0;
                    half4 col = (bHot && strand == 1) ? _ColorAccent : (bNear ? _ColorLight : _ColorMid);
                    if (bFront) return Output(col, bNear ? 0.45 : 0.1);
                    if (bChecker) return Output(bHot && strand == 1 ? _ColorAccent : _ColorMid, 0.0);
                }
            }

            // ── 3) 레일: 지나간 뒤 시간으로 식는다.
            float age = bp / speedPx + fadeSec * 1.6;
            if (age < RAIL_LIFE)
            {
                if (minor < 0.5)
                {
                    if (age < 0.03) return Output(_ColorWhite, 0.9);
                    if (age < 0.07) return Output(_ColorLight, 0.45);
                    if (age < 0.12) return Output(_ColorMid, 0.1);
                    if (age < 0.18) return Output(_ColorDark, 0.0);
                    if (bChecker) return Output(_ColorDark, 0.0);
                }
                else if (minor < 1.5 && age < 0.018)
                {
                    return Output(_ColorLight, 0.4);
                }
            }

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotBolt2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotBoltForward"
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
