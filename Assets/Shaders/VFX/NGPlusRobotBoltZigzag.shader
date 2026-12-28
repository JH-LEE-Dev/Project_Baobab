Shader "Custom/VFX/NGPlusRobotBoltZigzag"
{
    // 새 게임+ 벌목 로봇+ 관통 투사체, 본편 드론 레이저(VFX_DroneLaser)와 같은 느낌의 번개. 2~4스테이지에서 NGPlusRobotBolt 대신 쓴다.
    // 본편이 그리는 규칙과 수치를 그대로 옮기고, 시간만 "탄두가 지나간 뒤 시간"으로 잰다(본편은 한꺼번에 켜지고, 이쪽은 날아가며 켜진다).
    //  1) 파지직: 각진 지그재그. 흰 심지 + 1픽셀 노란 테 + 1픽셀 어두운 테, 얇은 흰 가닥 하나와 짧은 가지
    //  2) 실선화: 굵기가 정수 픽셀로 빠르게 줄고 꺾임도 잦아든다
    //  3) 점선 소멸: 1픽셀 선이 점으로 쪼개져 하나씩 꺼진다. 꺼지기 직전 어두워진다.
    // 경로는 JITTER마다 통째로 새로 꺾인다(가만히 떠 있는 선이 되지 않는다).
    // 쿼드·SpriteRenderer.color 규약은 NGPlusRobotBolt와 같다(r = 탄두 위치, g = 도착 뒤 사라짐, b = 씨앗, a = 높이, 여기서는 안 씀).
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorCore ("Core (흰 심지)", Color) = (1, 0.9948, 0.9321, 1)
        _ColorBody ("Body (몸통)", Color) = (1, 0.9647, 0.1318, 1)
        _ColorOuter ("Outer (바깥 테)", Color) = (0.7354, 0.7089, 0.0849, 1)
        _Boost ("Boost (발광 배율, 본편 드론 레이저와 같게)", Float) = 2.381
        _Speed ("Speed (월드/초, NGPlusTuning.RobotBoltSpeed와 같게)", Float) = 48
        _FadeTime ("Fade Time (sec, C# BoltFadeDuration과 같게)", Float) = 0.52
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
            half4 _ColorCore;
            half4 _ColorBody;
            half4 _ColorOuter;
            float _Boost;
            float _Speed;
            float _FadeTime;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        // 본편 VFX_DroneLaser 프리팹 값
        static const float BURST = 0.05;      // 최대 굵기로 버티는 시간
        static const float THIN = 0.10;       // 1픽셀까지 가늘어지는 시간
        static const float DISSOLVE = 0.15;   // 점으로 쪼개져 꺼지는 시간
        static const float JITTER = 0.035;    // 경로를 새로 꺾는 박자
        static const float WIDTH_PX = 8.0;    // 처음 몸통 굵기
        static const float AMP_PX = 10.0;     // 처음 꺾임 폭
        static const float TAIL_AMP_PX = 1.5; // 다 가늘어진 뒤 꺾임 폭
        static const float STEP_PX = 9.0;     // 꺾임점 간격
        static const float STRAND_AMP = 1.4;
        static const float DIM_BAND = 0.18;
        static const float FLASH_PX = 5.0;
        // 이쪽에만 있는 값
        static const float TIP_PX = 18.0;     // 뾰족한 탄두 길이
        static const float BRANCH_PX = 30.0;  // 가지가 돋는 간격

        half4 Lit(half4 _color)
        {
            return half4((half3)(_color.rgb * _Boost), 1.0h);
        }

        // 실선화 진행도(0 ~ 1, 빠르게 시작해 천천히 끝난다)
        float ThinEase(float _age)
        {
            float u = saturate((_age - BURST) / THIN);
            return 1.0 - (1.0 - u) * (1.0 - u);
        }

        // 선분까지의 거리(픽셀)
        float SegDist(float2 _p, float2 _a, float2 _b)
        {
            float2 ab = _b - _a;
            float t = saturate(dot(_p - _a, ab) / max(dot(ab, ab), 1e-4));
            return length(_p - _a - ab * t);
        }

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            float2 axisU, axisV;
            NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
            float lenPx = length(axisU) * _Ppu;
            float2 dir = axisU / max(length(axisU), 1e-5);
            float2 nrm = float2(-dir.y, dir.x);
            float2 originPx = (input.worldPos - axisU * input.uv.x - axisV * (input.uv.y - 0.5)) * _Ppu;
            float2 pix = floor(input.worldPos * _Ppu);
            float2 v = pix + 0.5 - originPx;
            float2 p = float2(dot(v, dir), dot(v, nrm));

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float head = saturate(prm.r) * lenPx;
            float fade = saturate(prm.g);
            float speedPx = _Speed * _Ppu;
            float fadeSec = fade * _FadeTime;
            float shotTime = head / speedPx + fadeSec;
            float seed = floor(prm.b * 41.0 + 1.0);
            float roll = seed * 7.0 + floor(shotTime / JITTER + prm.b) * 3.7; // 발마다 박자가 어긋난다

            // 총구 십자 플래시
            float flash = round(FLASH_PX * (1.0 - saturate(shotTime / (BURST + THIN))));
            float2 fp = abs(pix - floor(originPx));
            if (flash >= 1.0 && ((min(fp.x, fp.y) < 0.5 && max(fp.x, fp.y) <= flash) || (flash >= 2.0 && max(fp.x, fp.y) <= 1.0))) return Lit(_ColorCore);

            float bp = head - p.x;
            if (p.x < -6.0 || bp < 0.0) discard;
            float age = bp / speedPx + fadeSec;
            if (age >= BURST + THIN + DISSOLVE) discard;

            // 탄두: 몸통과 같은 세 겹으로 뾰족하게 모인다.
            bool bFlying = fade <= 0.0;
            float tipHw = bFlying && bp < TIP_PX ? (WIDTH_PX * 0.5 + 1.0) * pow(saturate(bp / TIP_PX), 0.7) : 0.0;

            // 꺾임점 다섯 개(이 픽셀 앞뒤). 꺾는 방향은 대부분 번갈아 뒤집힌다. 총구와 탄두에는 곧게 붙는다.
            float k0 = floor(p.x / STEP_PX);
            float2 nodeMain[5] = { (float2)0, (float2)0, (float2)0, (float2)0, (float2)0 };
            float2 nodeStrand[5] = { (float2)0, (float2)0, (float2)0, (float2)0, (float2)0 };
            [unroll] for (int i = 0; i < 5; i++)
            {
                float k = k0 + i - 2.0;
                float x = clamp(k * STEP_PX, 0.0, head);
                float nodeAge = (head - x) / speedPx + fadeSec;
                float amp = lerp(AMP_PX, TAIL_AMP_PX, ThinEase(nodeAge)) * saturate(x / 40.0) * (bFlying ? smoothstep(4.0, 40.0, head - x) : 1.0);
                float turn = fmod(abs(k), 2.0) < 0.5 ? 1.0 : -1.0;
                float2 h = float2(NGPlusHash(k * 1.93 + roll), NGPlusHash(k * 2.71 + roll * 1.7 + 5.0));
                float2 keep = float2(NGPlusHash(k * 3.37 + roll * 1.3), NGPlusHash(k * 4.19 + roll * 0.7 + 9.0));
                nodeMain[i] = float2(x, amp * turn * (keep.x < 0.2 ? -1.0 : 1.0) * lerp(0.35, 1.0, h.x));
                nodeStrand[i] = float2(x, -amp * STRAND_AMP * turn * (keep.y < 0.35 ? -1.0 : 1.0) * lerp(0.35, 1.0, h.y));
            }

            if (age < BURST + THIN)
            {
                float dMain = 1e4;
                float dStrand = 1e4;
                [unroll] for (int s = 0; s < 4; s++)
                {
                    dMain = min(dMain, SegDist(p, nodeMain[s], nodeMain[s + 1]));
                    dStrand = min(dStrand, SegDist(p, nodeStrand[s], nodeStrand[s + 1]));
                }

                float ease = ThinEase(age);
                float width = max(1.0, round(lerp(WIDTH_PX, 1.0, ease)));
                float hw = tipHw > 0.0 ? tipHw - 1.0 : width * 0.5; // 몸통 반폭
                float d = tipHw > 0.0 ? abs(p.y) : dMain;
                if (d < hw - 1.0 || (tipHw > 0.0 && bp < 8.0 && d < max(hw, 0.6))) return Lit(_ColorCore);
                if (tipHw <= 0.0 && dStrand < 0.55) return Lit(_ColorCore);

                // 가지: 줄기의 한 점에서 25 ~ 55도 꺾여 짧게 튀어나간다. 가늘어질수록 드물어진다.
                float cell = floor(p.x / BRANCH_PX);
                bool bBranch = false;
                [unroll] for (int b = -1; b <= 1; b++)
                {
                    float kb = cell + b;
                    float4 h4 = float4(NGPlusHash(kb * 5.3 + roll), NGPlusHash(kb * 6.1 + roll * 1.1), NGPlusHash(kb * 7.9 + roll * 0.9), NGPlusHash(kb * 8.7 + roll * 1.9));
                    float xk = (kb + h4.x) * BRANCH_PX;
                    float bAge = (head - xk) / speedPx + fadeSec;
                    bool bAlive = xk >= 10.0 && bAge >= 0.012 && bAge <= BURST + THIN && h4.y <= 0.9 * (1.0 - ThinEase(bAge));
                    float ang = lerp(0.44, 0.96, h4.z) * (h4.w < 0.5 ? -1.0 : 1.0);
                    float2 bd = float2(cos(ang) * (frac(h4.w * 7.0) < 0.5 ? -1.0 : 1.0), sin(ang));
                    float2 rel = p - float2(xk, 0.0);
                    float reach = lerp(12.0, 24.0, frac(h4.x * 13.0));
                    float along = dot(rel, bd);
                    float wob = (NGPlusHash(floor(along / 5.0) * 2.3 + kb + roll) - 0.5) * 3.0;
                    bBranch = bBranch || (bAlive && along > 0.0 && along < reach && abs(dot(rel, float2(-bd.y, bd.x)) - wob) < 0.6);
                }
                if (bBranch) return Lit(_ColorCore);

                if (d < max(hw, 0.6)) return Lit(_ColorBody);
                if (d < hw + 1.0) return Lit(_ColorOuter);
                discard;
                return half4(0.0h, 0.0h, 0.0h, 0.0h);
            }

            // 점선 소멸: 점 간격 1 → 2 → 4, 크기 2 → 1픽셀. 점마다 정해진 차례에 꺼진다.
            float dot01 = 0.0; // 0 = 없음, 1 = 어두운 점, 2 = 밝은 점
            [unroll] for (int c = -3; c <= 3; c++)
            {
                float gx = floor(p.x) + c;
                float gAge = (head - gx) / speedPx + fadeSec;
                float prog = (gAge - BURST - THIN) / DISSOLVE;
                float spacing = prog < 0.3 ? 1.0 : (prog < 0.6 ? 2.0 : 4.0);
                float key = NGPlusHash(gx * 1.71 + seed * 3.3);
                float at = gx / STEP_PX - k0 + 2.0;
                float gy = nodeMain[0].y; // 이 점이 놓인 선분 위 높이
                [unroll] for (int n = 0; n < 4; n++) gy = lerp(gy, nodeMain[n + 1].y, saturate(at - n));
                float2 off = pix - floor(originPx + dir * gx + nrm * gy);
                float size = prog < 0.5 ? 1.0 : 0.0; // 2픽셀 점은 왼쪽 아래로 한 칸 더 차지한다
                bool bOn = gx >= 0.0 && gx <= head && prog >= 0.0 && prog <= 1.0 && fmod(abs(gx), spacing) < 0.5 && key >= prog
                        && off.x <= 0.0 && off.y <= 0.0 && off.x >= -size && off.y >= -size;
                if (bOn) dot01 = max(dot01, key < prog + DIM_BAND ? 1.0 : 2.0);
            }
            if (dot01 > 0.5) return Lit(dot01 > 1.5 ? _ColorBody : _ColorOuter);

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotBoltZigzag2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotBoltZigzagForward"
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
