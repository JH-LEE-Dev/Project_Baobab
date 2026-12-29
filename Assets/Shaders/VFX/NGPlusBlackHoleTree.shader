Shader "Custom/VFX/NGPlusBlackHoleTree"
{
    // 새 게임+ 블랙홀에 빨려 드는 나무 한 그루. 쓰러뜨린 나무의 수관·밑동 그림을 베껴 그린다(VFX_NGPlusBlackHole이 값을 넘긴다).
    // 그림의 모든 점이 같은 낙하 법칙 r(t) = (r0^p - S)^(1/p)로 블랙홀에 떨어진다. 가까운 쪽이 먼저 빨라져 나무가 저절로 길게 늘어난다.
    // 픽셀 격자를 지키려고 거꾸로 계산한다: 화면 픽셀이 처음에 나무의 어디였는지 되돌려 그림을 읽는다.
    // 메쉬의 첫 쿼드가 나무, 나머지 쿼드는 나무에서 뜯겨 나온 잎과 부스러기다(색은 나무 그림에서 그대로 집어 온다).
    Properties
    {
        [NoScaleOffset] _TopTex ("Top", 2D) = "black" {}
        [NoScaleOffset] _BotTex ("Bottom", 2D) = "black" {}
        _TopRect ("Top Rect (px, 밑동 기준 최소 xy, 크기 zw)", Vector) = (0, 0, 32, 64)
        _TopUV ("Top UV (최소 xy, 크기 zw)", Vector) = (0, 0, 1, 1)
        _BotRect ("Bottom Rect", Vector) = (0, 0, 32, 32)
        _BotUV ("Bottom UV", Vector) = (0, 0, 1, 1)
        // 수관·밑동 위의 빛나는 무늬(3스테이지 나무의 별무늬 등, 없으면 자리가 화면 밖이다)
        [NoScaleOffset] _TopGlowTex ("Top Glow", 2D) = "black" {}
        [NoScaleOffset] _BotGlowTex ("Bottom Glow", 2D) = "black" {}
        _TopGlowRect ("Top Glow Rect", Vector) = (-9999, -9999, 1, 1)
        _TopGlowUV ("Top Glow UV", Vector) = (0, 0, 1, 1)
        _BotGlowRect ("Bottom Glow Rect", Vector) = (-9999, -9999, 1, 1)
        _BotGlowUV ("Bottom Glow UV", Vector) = (0, 0, 1, 1)
        _TopColor ("Top Color", Color) = (1, 1, 1, 1)
        _BotColor ("Bottom Color", Color) = (1, 1, 1, 1)
        _ColBase ("Base", Color) = (0.74, 0.5, 1, 1)
        _ColHot ("Hot", Color) = (0.97, 0.9, 1, 1)
        _Hole ("Hole (px) xy, 그림자 반지름 z", Vector) = (0, 0, 16, 0)
        _Tree ("Tree (px) xy", Vector) = (0, 0, 0, 0)
        // 떨어진 양 S, 기움(px), 번쩍임, 시드
        _Fall ("Fall", Vector) = (0, 0, 0, 0)
        // 시작 뒤 시간, 버티는 시간, 빨려 드는 시간, 흔들림 배율
        _Clock ("Clock", Vector) = (0, 0.2, 0.5, 0)
        _Box ("Box (px) 최소 xy 최대 zw", Vector) = (0, 0, 1, 1)
        // 색 대신 스텐실 64에 윤곽만 찍는 사본(VFX_NGPlusBlackHole의 MaskHeld)은 0, 64로 둔다
        [HideInInspector] _MaskColor ("Color Mask", Float) = 15
        [HideInInspector] _MaskStencil ("Stencil Write Mask", Float) = 0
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

        Blend One Zero
        ZWrite Off
        ZTest Always
        Cull Off
        ColorMask [_MaskColor]

        Stencil
        {
            Ref 64
            WriteMask [_MaskStencil]
            Comp Always
            Pass Replace
        }

        Pass
        {
            Name "NGPlusBlackHoleTree"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Include/NGPlusPixelFx.hlsl"

            #define PPU 32.0
            #define PIXEL_BIAS (1.0 / 300.0)
            #define TREE_HEIGHT 56.0
            // 낙하 법칙의 지수. 1.5가 실제 자유 낙하이고, 클수록 나무가 더 길게 늘어난다. VFX_NGPlusBlackHole의 FallPower와 같아야 한다.
            #define FALL_POWER 2.2

            TEXTURE2D(_TopTex);
            TEXTURE2D(_BotTex);
            TEXTURE2D(_TopGlowTex);
            TEXTURE2D(_BotGlowTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _TopRect;
                float4 _TopUV;
                float4 _BotRect;
                float4 _BotUV;
                float4 _TopGlowRect;
                float4 _TopGlowUV;
                float4 _BotGlowRect;
                float4 _BotGlowUV;
                float4 _TopColor;
                float4 _BotColor;
                float4 _ColBase;
                float4 _ColHot;
                float4 _Hole;
                float4 _Tree;
                float4 _Fall;
                float4 _Clock;
                float4 _Box;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION; // 모서리 xy(±1), 종류 z(0 나무, 1 잎, 2 흙)
                float4 seeds : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 world : TEXCOORD0;
                nointerpolation float4 color : TEXCOORD1; // a < 0.5 나무
                nointerpolation float4 seg : TEXCOORD2;   // 부스러기 선분(px)
            };

            float4 ReadSprite(TEXTURE2D_PARAM(_tex, _samp), float2 _q, float4 _rect, float4 _uv)
            {
                float2 t = (_q - _rect.xy) / _rect.zw;
                if (any(t < 0.0) || any(t >= 1.0)) return 0.0;
                return SAMPLE_TEXTURE2D_LOD(_tex, _samp, _uv.xy + t * _uv.zw, 0);
            }

            // 낙하 법칙: 처음 거리 _r0이 _s만큼 떨어진 뒤의 거리
            float FallRadius(float _r0, float _s) { return pow(max(pow(abs(_r0), FALL_POWER) - _s, 0.0), 1.0 / FALL_POWER); }

            // 부스러기 자리: 뜯긴 자리에서 살짝 비껴 뜨다가 블랙홀로 곧게 떨어진다.
            float2 CrumbPos(float2 _from, float _u, float _bow)
            {
                float2 d = _from - _Hole.xy;
                float r0 = max(length(d), 1.0);
                float r = FallRadius(r0, pow(r0, FALL_POWER) * pow(saturate(_u), 1.7));
                float2 dirOut = d / r0;
                float2 across = float2(-dirOut.y, dirOut.x);
                return _Hole.xy + dirOut * r + across * _bow * sin(PI * saturate(_u)) * (r / r0);
            }

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float kind = input.positionOS.z;
                float2 corner = input.positionOS.xy;

                if (kind < 0.5)
                {
                    float2 p = lerp(_Box.xy, _Box.zw, corner * 0.5 + 0.5);
                    o.world = p / PPU;
                    o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                    return o;
                }

                float4 seed = frac(input.seeds + _Fall.w * float4(0.731, 0.417, 0.913, 0.257));
                float2 from;
                float4 texel;
                float delay;
                if (kind < 1.5)
                {
                    float2 t = float2(0.12 + 0.76 * seed.x, 0.35 + 0.6 * seed.y);
                    from = _TopRect.xy + t * _TopRect.zw;
                    texel = SAMPLE_TEXTURE2D_LOD(_TopTex, sampler_PointClamp, _TopUV.xy + t * _TopUV.zw, 0) * float4(_TopColor.rgb, 1.0);
                    delay = seed.z * (_Clock.y + 0.22);
                }
                else
                {
                    from = float2((seed.x - 0.5) * 18.0, (seed.y - 0.5) * 6.0);
                    texel = float4(SAMPLE_TEXTURE2D_LOD(_BotTex, sampler_PointClamp, _BotUV.xy + float2(0.4 + 0.2 * seed.x, 0.5) * _BotUV.zw, 0).rgb * _BotColor.rgb, 1.0);
                    delay = _Clock.y + seed.z * 0.08;
                }
                float life = _Clock.z * (0.75 + 0.7 * seed.w);
                float u = (_Clock.x - delay) / life;
                if (u <= 0.0 || u >= 1.0 || texel.a < 0.5)
                {
                    o.positionHCS = float4(2.0, 2.0, 0.0, 1.0);
                    return o;
                }

                float bow = (seed.y * 2.0 - 1.0) * 14.0;
                float2 a = floor(CrumbPos(_Tree.xy + from, u, bow)) + 0.5;
                float2 b = floor(CrumbPos(_Tree.xy + from, max(u - 0.022 / life, 0.0), bow)) + 0.5;
                float2 lo = min(a, b) - 1.5;
                float2 hi = max(a, b) + 1.5;
                float2 p = lerp(lo, hi, corner * 0.5 + 0.5);
                float hot = smoothstep(0.8, 1.0, u);
                o.color = float4(lerp(texel.rgb, _ColHot.rgb * 1.2, hot), 1.0);
                o.seg = float4(a, b);
                o.world = p / PPU;
                o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 px = floor(i.world * PPU + PIXEL_BIAS) + 0.5;
                float2 d = px - _Hole.xy;
                float r = length(d);
                if (r < _Hole.z * 0.96) discard;

                if (i.color.a > 0.5)
                {
                    if (NGPlusLinePx(px, i.seg.xy, i.seg.zw, 0.5) < 0.0) discard;
                    return float4(i.color.rgb, 1.0);
                }

                // 이 픽셀이 떨어지기 전 자리
                float r0 = pow(max(pow(abs(r), FALL_POWER) + _Fall.x, 0.0), 1.0 / FALL_POWER);
                float fallen = 1.0 - r / r0;
                float turn = _Fall.w > 0.5 ? 0.5 : -0.5;
                float sn, cs;
                sincos(-turn * fallen * fallen, sn, cs);
                float2 d0 = float2(d.x * cs - d.y * sn, d.x * sn + d.y * cs) * (r0 / r);
                float2 q = _Hole.xy + d0 - _Tree.xy;

                // 버티는 동안 블랙홀 쪽으로 휘는 나무(뿌리는 제자리)
                float up = saturate(q.y / TREE_HEIGHT);
                q.x -= _Fall.y * up * up;
                q = floor(q) + 0.5;

                float4 c = ReadSprite(TEXTURE2D_ARGS(_TopTex, sampler_PointClamp), q, _TopRect, _TopUV) * float4(_TopColor.rgb, 1.0);
                if (c.a < 0.5) c = ReadSprite(TEXTURE2D_ARGS(_BotTex, sampler_PointClamp), q, _BotRect, _BotUV) * float4(_BotColor.rgb, 1.0);
                if (c.a < 0.5) discard;

                float4 pattern = ReadSprite(TEXTURE2D_ARGS(_TopGlowTex, sampler_PointClamp), q, _TopGlowRect, _TopGlowUV);
                if (pattern.a < 0.5) pattern = ReadSprite(TEXTURE2D_ARGS(_BotGlowTex, sampler_PointClamp), q, _BotGlowRect, _BotGlowUV);
                if (pattern.a >= 0.5) c.rgb = pattern.rgb * 1.2;

                float3 color = c.rgb;
                // 빨려 들며 블랙홀 빛에 물든다
                float glow = smoothstep(0.35, 0.95, fallen);
                float value = dot(c.rgb, float3(0.3, 0.5, 0.2));
                float3 lit = lerp(_ColBase.rgb, _ColHot.rgb, saturate(value * 1.8)) * (1.0 + glow * 0.5);
                color = lerp(color, lit, glow);
                color = lerp(color, _ColHot.rgb * 1.5, _Fall.z);
                return float4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
