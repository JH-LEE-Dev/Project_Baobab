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
        _Hole ("Hole XY, Radius Z, Half Width W (px)", Vector) = (0, 0, 16, 25)
        _Squash ("Squash Axis XY, Amount", Vector) = (1, 0, 0, 0)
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

        Blend One OneMinusSrcAlpha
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
                float4 _Hole;
                float4 _Squash;
                float4 _Tree;
                float4 _Fall;
                float4 _Clock;
                float4 _Box;
                float _MaskColor;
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
                o.color = float4(lerp(texel.rgb, float3(1.2, 1.2, 1.2), hot), 1.0);
                o.seg = float4(a, b);
                o.world = p / PPU;
                o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                return o;
            }

            float4 ReadTree(float2 q)
            {
                q = floor(q) + 0.5;
                float4 crown = ReadSprite(TEXTURE2D_ARGS(_TopTex, sampler_PointClamp), q, _TopRect, _TopUV);
                if (crown.a >= 0.5) return float4(crown.rgb * _TopColor.rgb, crown.a);
                float4 trunk = ReadSprite(TEXTURE2D_ARGS(_BotTex, sampler_PointClamp), q, _BotRect, _BotUV);
                return float4(trunk.rgb * _BotColor.rgb, trunk.a);
            }

            // 빛나는 무늬까지 얹은 나무 색
            float4 ReadTreeLit(float2 q)
            {
                float4 c = ReadTree(q);
                if (c.a < 0.5) return c;

                q = floor(q) + 0.5;
                float4 pattern = ReadSprite(TEXTURE2D_ARGS(_TopGlowTex, sampler_PointClamp), q, _TopGlowRect, _TopGlowUV);
                if (pattern.a < 0.5) pattern = ReadSprite(TEXTURE2D_ARGS(_BotGlowTex, sampler_PointClamp), q, _BotGlowRect, _BotGlowUV);
                if (pattern.a >= 0.5) c.rgb = pattern.rgb * 1.2;
                return c;
            }

            // 낙하 법칙을 거꾸로 풀어, 블랙홀 기준 화면 자리에 보이는 점이 처음에 나무의 어디였는지 구한다.
            float2 SourcePoint(float2 offset)
            {
                float radius = max(length(offset), 0.001);
                float r0 = pow(abs(pow(abs(radius), FALL_POWER) + _Fall.x), 1.0 / FALL_POWER);
                float fallen = 1.0 - radius / r0;
                float turn = _Fall.w > 0.5 ? 0.5 : -0.5;
                float sn, cs;
                sincos(-turn * fallen * fallen, sn, cs);
                float2 d0 = float2(offset.x * cs - offset.y * sn, offset.x * sn + offset.y * cs) * (r0 / radius);
                float2 q = _Hole.xy + d0 - _Tree.xy;

                float up = saturate(q.y / TREE_HEIGHT);
                q.x -= _Fall.y * up * up;
                return q;
            }

            // 블랙홀 빛에 물드는 색
            float3 Tint(float3 color, float amount, float power)
            {
                float value = dot(color, float3(0.3, 0.5, 0.2));
                float emission = lerp(0.36, 0.94, saturate(value * 1.25)) * (1.0 + power * power * 0.82);
                return lerp(color, float3(emission, emission, emission), amount);
            }

            float HaloCoverage(float2 q, float2 x, float2 y, float radius)
            {
                float a = max(ReadTree(q + x * radius).a, ReadTree(q - x * radius).a);
                float b = max(ReadTree(q + y * radius).a, ReadTree(q - y * radius).a);
                return max(a, b);
            }

            float ContactFade(float2 delta, float radius)
            {
                if (_Clock.x < _Clock.y || _MaskColor < 0.5)
                    return step(_Hole.z * 0.96, radius);
                if (_Hole.w <= 0.5) return 1.0;

                float2 parallel = dot(delta, _Squash.xy) * _Squash.xy;
                float2 local = parallel / (1.0 + _Squash.z) + (delta - parallel) * (1.0 + _Squash.z);
                float edge = length(local) - _Hole.w;
                // 테두리를 지난 나무도 본체 앞에 보이고, 더 안으로 들어간 끝만 흐려진다.
                float depth = clamp(_Hole.w * 0.62, 2.0, 12.0);
                float ripple = sin(dot(local, float2(0.32, 0.43)) + _Fall.w * TWO_PI) * 0.85;
                return smoothstep(-depth, -depth * 0.22, edge + ripple);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 rawPx = i.world * PPU;
                float2 px = floor(rawPx + PIXEL_BIAS) + 0.5;
                float2 d = px - _Hole.xy;
                float r = length(d);
                if (i.color.a > 0.5)
                {
                    float contact = ContactFade(d, r);
                    clip(contact - 0.001);
                    if (NGPlusLinePx(px, i.seg.xy, i.seg.zw, 0.5) < 0.0) discard;
                    return float4(i.color.rgb * contact, contact);
                }

                // 미분은 픽셀 정렬 전 좌표에서 구해, 나무가 늘어난 모습의 주변을 짧게 샘플링한다.
                float2 sampleDirection = rawPx - _Hole.xy;
                float sampleRadius = max(length(sampleDirection), 0.001);
                float fallen = 1.0 - sampleRadius / pow(abs(pow(abs(sampleRadius), FALL_POWER) + _Fall.x), 1.0 / FALL_POWER);
                float2 q = SourcePoint(sampleDirection);
                float2 x = ddx(q) / max(length(ddx(rawPx)), 0.001);
                float2 y = ddy(q) / max(length(ddy(rawPx)), 0.001);
                float contactFade = ContactFade(d, r);
                clip(contactFade - 0.001);

                // 실제 수관과 밑동은 원래의 픽셀 중심에서 읽는다.
                q += x * (px.x - rawPx.x) + y * (px.y - rawPx.y) * sign(ddy(rawPx.y));
                float4 c = ReadTreeLit(q);
                float glow = smoothstep(0.18, 0.96, fallen);

                // 빨려 든 픽셀은 빨강·초록·파랑을 안팎으로 벌려 읽는다(최대 3.2칸)
                if (fallen > 0.12 && _MaskColor > 0.5)
                {
                    float spread = 3.2 * fallen / max(r, 1.0);
                    float4 outer = ReadTreeLit(SourcePoint(d * (1.0 + spread)));
                    float4 inner = ReadTreeLit(SourcePoint(d * (1.0 - spread)));
                    bool bOuter = outer.a >= 0.5;
                    bool bMiddle = c.a >= 0.5;
                    bool bInner = inner.a >= 0.5;
                    if (bOuter || bMiddle || bInner)
                    {
                        float weight = smoothstep(0.08, 0.94, fallen);
                        float side = weight * 0.72;
                        float3 split = float3(
                            bOuter ? Tint(outer.rgb, side, weight).r : 0.0,
                            bMiddle ? Tint(c.rgb, side, weight).g : 0.0,
                            bInner ? Tint(inner.rgb, side, weight).b : 0.0);
                        split *= 1.0 + _Fall.z * 0.13;
                        return float4(split * contactFade, contactFade);
                    }
                }

                if (c.a < 0.5)
                {
                    if (_MaskColor < 0.5 || glow < 0.06) discard;
                    float nearHalo = HaloCoverage(q, x, y, 1.65);
                    float farHalo = HaloCoverage(q, (x + y) * 0.7071, (x - y) * 0.7071, 3.5);
                    float alpha = contactFade * glow * glow * max(nearHalo * 0.48, farHalo * 0.24);
                    clip(alpha - 0.035);
                    return float4(float3(1.2, 1.2, 1.2) * alpha, alpha);
                }

                // 빨려 들며 블랙홀 빛에 물든다
                float3 color = Tint(c.rgb, smoothstep(0.08, 0.94, glow), glow);
                color *= 1.0 + _Fall.z * 0.13;
                return float4(color * contactFade, contactFade);
            }
            ENDHLSL
        }
    }
}
