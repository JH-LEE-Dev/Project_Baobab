Shader "Custom/VFX/PixelParticleShape"
{
    // 그림(텍스처) 없이 도형 식으로 모양을 계산하는 픽셀 도트 파티클 셰이더(나무 사망 이펙트).
    // - 모양: 파티클의 시트 애니메이션 UV를 (행, 프레임, 칸 안 픽셀)로 되돌린 뒤, 그 프레임의 모양 번호(_Row*A/B)에 맞는 식으로 픽셀을 켠다.
    //   작은 조각은 원·마름모·띠·십자 식, 큰 것은 원판·타원 고리·방사선·울퉁불퉁한 불덩이 식이다.
    // - 명암: 왼쪽 위에서 빛이 온다. 오른쪽 아래로 갈수록 W -> L -> M -> D 네 단계로 어두워진다(_TwoTone이면 W·L 두 단계).
    // - 강조 픽셀(별점, 달아오른 모서리, 포자 갓)은 입자 색 대신 _AccentColor로 그린다.
    // - 발광: 정점 알파(0~1)가 발광 세기다(알파는 투명도가 아니다). _BodyGlow 0이면 몸통은 빛나지 않고 강조 픽셀만 빛난다.
    // - 격자: 쿼드 꼭짓점을 월드 32 PPU 격자에 맞춘다. 입자 크기가 칸 크기(정수 픽셀)와 같으면 모양이 1px도 번지지 않는다.
    // - 모양 번호 = 도형 번호 + 200 x 어둡게 미는 단계(0~2, 3은 강조색 점). 도형 번호 뜻은 SmallShape / BigShape 참고.
    Properties
    {
        _CellPx ("Cell Size (px)", Float) = 8
        _Grid ("Grid (x 프레임 수, y 행 수)", Vector) = (1, 1, 0, 0)
        _Row0A ("Row 0 프레임 0~3", Vector) = (0, 0, 0, 0)
        _Row0B ("Row 0 프레임 4~7", Vector) = (0, 0, 0, 0)
        _Row1A ("Row 1 프레임 0~3", Vector) = (0, 0, 0, 0)
        _Row1B ("Row 1 프레임 4~7", Vector) = (0, 0, 0, 0)
        _Row2A ("Row 2 프레임 0~3", Vector) = (0, 0, 0, 0)
        _Row2B ("Row 2 프레임 4~7", Vector) = (0, 0, 0, 0)
        _Row3A ("Row 3 프레임 0~3", Vector) = (0, 0, 0, 0)
        _Row3B ("Row 3 프레임 4~7", Vector) = (0, 0, 0, 0)
        _TwoTone ("Two Tone (1: 명암 두 단계)", Float) = 0
        _GlowMin ("Glow Min (몸통 HDR 배율, 정점 알파 0)", Float) = 1.0
        _GlowMax ("Glow Max (몸통 HDR 배율, 정점 알파 1)", Float) = 2.6
        _BodyGlow ("Body Glow (1: 정점 알파가 몸통 발광, 0: 강조 픽셀만)", Float) = 1
        _AccentColor ("Accent Color", Color) = (1, 1, 1, 1)
        _AccentGlowMin ("Accent Glow Min (정점 알파 0)", Float) = 1.0
        _AccentGlowMax ("Accent Glow Max (정점 알파 1)", Float) = 1.0
        _PixelsPerUnit ("Pixels Per Unit", Float) = 32
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "PixelParticleShapePass"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // 명암 값 t(0 밝음 ~ 1 어두움)를 네 단계로 끊는 경계
            #define TONE_L 0.28
            #define TONE_M 0.58
            #define TONE_D 0.83
            // 픽셀 판정 결과: 빈칸 / 강조
            #define NONE -1.0
            #define ACCENT 9.0

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _Grid;
                float4 _Row0A;
                float4 _Row0B;
                float4 _Row1A;
                float4 _Row1B;
                float4 _Row2A;
                float4 _Row2B;
                float4 _Row3A;
                float4 _Row3B;
                half4 _AccentColor;
                float _CellPx;
                float _TwoTone;
                float _GlowMin;
                float _GlowMax;
                float _BodyGlow;
                float _AccentGlowMin;
                float _AccentGlowMax;
                float _PixelsPerUnit;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;

                // 꼭짓점마다 격자에 맞춘다. floor(x + 0.5)로 반올림 방향을 고정해 .5 경계에서 한쪽만 다르게 맞춰지는 일을 막는다.
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                positionWS.xy = floor(positionWS.xy * _PixelsPerUnit + 0.5) / _PixelsPerUnit;

                output.positionHCS = TransformWorldToHClip(positionWS);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            // 정수 둘과 갈래 번호로 0~1 값. 불덩이 둘레와 빠지는 픽셀이 늘 같은 모양이 되게 한다.
            float Hash01(int _x, int _y, int _channel)
            {
                uint h = (uint)_x * 374761393u + (uint)_y * 668265263u + (uint)_channel * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / 16777216.0;
            }

            // ───────── 작은 조각(1~9px) ─────────
            // _p: 칸 안 픽셀(왼쪽 위가 0, 아래로 +). 반환: 명암 t(0~1) / NONE / ACCENT
            float SmallShape(int _shape, int2 _p, int _cell)
            {
                // 조각의 크기. 칸 가운데에 놓는다.
                int2 size = 1;
                if (_shape <= 6) size = _shape;
                else if (_shape <= 21)
                {
                    if (_shape == 7) size = int2(7, 5);
                    else if (_shape == 8) size = 5;
                    else if (_shape == 9) size = 6;
                    else if (_shape <= 12) size = int2(15 - _shape, 14 - _shape);
                    else if (_shape == 13 || _shape == 18 || _shape == 19) size = 3;
                    else if (_shape == 14 || _shape == 15 || _shape == 20) size = 5;
                    else if (_shape == 17) size = 9;
                    else size = 7;
                }
                else if (_shape <= 29)
                {
                    size = int2(_shape == 23 || _shape == 26 ? 1 : (_shape == 27 || _shape == 28 ? 3 : 2),
                                _shape == 22 || _shape == 25 ? 1 : (_shape == 27 || _shape == 29 ? 3 : 2));
                }
                else if (_shape <= 35)
                {
                    size = int2(_shape == 30 || _shape == 33 ? 3 : (_shape == 32 ? 4 : 2),
                                _shape == 30 ? 5 : (_shape == 33 ? 2 : (_shape == 34 ? 4 : 3)));
                }
                else if (_shape <= 41)
                {
                    size = _shape == 36 ? 7 : (_shape == 37 ? 5 : (_shape == 38 ? 4 : (_shape == 39 ? int2(5, 3) : (_shape == 40 ? 3 : 2))));
                }
                else size = _shape == 42 ? int2(3, 4) : (_shape == 43 ? int2(2, 3) : 4);

                int2 q = _p - (int2)((uint2)(_cell - size) / 2u);
                if (any(q < 0) || any(q >= size)) return NONE;

                int sum = q.x + q.y;                      // 왼쪽 위 -> 오른쪽 아래(빛이 오는 방향)
                int band = q.x - q.y;                     // 대각선에서 벗어난 정도
                float2 c = q - (size - 1) * 0.5;          // 조각 중심 기준
                float2 a = abs(c);

                // 둥근 덩이(1 점, 2 네모, 3~6 원, 44 그을음, 8·9 포자 갓을 얹은 솜뭉치)
                if (_shape <= 6 || _shape == 8 || _shape == 9 || _shape == 44)
                {
                    float n = size.x;
                    if (dot(c, c) > max(n * n * 0.25 - 0.3, 0.6)) return NONE;
                    if ((_shape == 8 || _shape == 9) && q.y <= 1 && sum <= size.x - 2) return ACCENT;
                    if (_shape == 44) return all(q == 1) ? 0.0 : clamp(sum / 6.0, 0.3, 0.8);
                    return n <= 2.0 ? sum * 0.35 : sum / (2.0 * (n - 1.0));
                }

                // 솜뭉치 둘이 붙은 덩이
                if (_shape == 7)
                {
                    float2 lobe = float2(a.x - 1.5, c.y);
                    return dot(lobe, lobe) <= 5.0 ? (q.y * 2.0 + q.x * 0.5) / 10.7 : NONE;
                }

                // 포자 갓(반구)
                if (_shape <= 12)
                {
                    if (_shape == 12) return a.x + q.y <= 1.0 ? 0.0 : NONE;
                    float2 e = c / (size * 0.5);
                    return dot(e, e) <= 1.0 ? sum * (_shape == 10 ? 0.1 : 0.15) : NONE;
                }

                // 반짝이 별: 십자 팔 + 가운데 몸통. 끝은 한 단계 어둡다.
                if (_shape <= 21)
                {
                    float reach = (size.x - 1) * 0.5;
                    float far = max(a.x, a.y);
                    float near = min(a.x, a.y);
                    if (_shape == 19 || _shape == 20) return a.x + a.y <= reach ? (_shape == 19 && far < 0.5 ? 0.4 : 0.0) : NONE;
                    bool on = near < 0.5;
                    if (_shape == 16 || _shape == 17) on = on || far <= 1.0;
                    if (_shape == 21) on = on || (a.x == a.y && far <= 2.0);
                    if (!on) return NONE;
                    return far >= reach && _shape != 13 && _shape != 14 && _shape != 21 ? 0.4 : 0.0;
                }

                // 부스러기(22 가로, 23 세로, 24~26 달아오른 것)
                if (_shape <= 26)
                {
                    if (_shape >= 24 && sum == 0) return ACCENT;
                    return _shape == 23 || _shape == 26 ? q.y * 0.7 : sum * 0.35;
                }

                // 밤하늘 조각(가운데 별점)
                if (_shape == 27) return abs(band) > 1 ? NONE : (all(q == 1) ? ACCENT : sum * 0.23 + 0.08);
                if (_shape == 28) return band < 0 ? NONE : (q.x == 1 && q.y == 0 ? ACCENT : (q.x + q.y * 1.5) * 0.27);
                if (_shape == 29) return band > 0 ? NONE : (all(q == 1) ? ACCENT : sum * 0.3);

                // 용암 결정(왼쪽 위 모서리가 달아올라 있다)과 방울
                if (_shape == 30)
                {
                    float2 e = c / (size * 0.5);
                    return dot(e, e) > 1.0 ? NONE : (sum <= 1 ? ACCENT : sum / 6.0);
                }
                if (_shape == 31) return sum == 0 ? ACCENT : sum * 0.33;
                if (_shape == 32) return band > 1 ? NONE : ((band == 1 && q.y < 2) || sum == 0 ? ACCENT : max(sum * 0.2, 0.3));
                if (_shape == 33) return band > 1 ? NONE : (sum == 0 ? ACCENT : sum * 0.33);
                if (_shape == 34) return band > 0 || band < -2 ? NONE : (q.x == 0 && q.y <= 1 ? ACCENT : sum * 0.21);
                if (_shape == 35) return band > 0 ? NONE : sum * 0.22;

                // 보석(36·37 마름모, 38 길쭉한 조각, 39 세모, 40·41 잔조각). 위쪽 면이 반짝인다.
                if (_shape <= 37)
                {
                    float r = (size.x - 1) * 0.5;
                    if (a.x + a.y > r) return NONE;
                    if (sum <= (int)r && q.y <= (int)r - 2) return ACCENT;
                    return (sum - r) / (2.0 * r) * 0.92 + 0.06;
                }
                if (_shape == 38) return abs(band) > 1 ? NONE : (sum == 0 ? ACCENT : sum * 0.165 + 0.08);
                if (_shape == 39) return a.x > q.y ? NONE : (q.y == 0 ? ACCENT : q.x * 0.2 + q.y * 0.05);
                if (_shape == 40) return a.x + a.y > 1.0 ? NONE : (q.y == 0 ? ACCENT : q.x * 0.33 + (q.y - 1) * 0.6);
                if (_shape == 41) return sum == 0 ? ACCENT : q.x * 0.35 + q.y * 0.6;

                // 초승달: 원에서 원을 덜어 낸다
                if (_shape == 42)
                {
                    float2 outer = q - float2(2.0, 1.5);
                    float2 inner = q - float2(2.6, 1.5);
                    return dot(outer, outer) < 5.0 && dot(inner, inner) > 1.0 ? (q.x == 1 && a.y < 1.0 ? 0.4 : 0.0) : NONE;
                }
                return abs(q.x - a.y) < 0.5 ? 0.0 : NONE;    // 작은 초승달
            }

            // ───────── 큰 모양 ─────────

            // 바닥에 누운 등각 2:1 타원 고리(1px). _style 0 실선, 1 점선, 2 끊긴 고리. _sparse만큼 더 성글다.
            float Ring(int2 _c, int _a, int _style, int _sparse)
            {
                int b = (int)((uint)_a / 2u);
                int2 m = abs(_c);
                if (m.x > _a || m.y > b) return NONE;

                // 가파른 쪽은 줄마다, 완만한 쪽은 칸마다 한 픽셀만 켜서 굵기를 1px로 지킨다.
                bool on;
                if (b * b * m.x < _a * _a * m.y) on = m.y == (int)floor(b * sqrt(saturate(1.0 - (float)(m.x * m.x) / (_a * _a))) + 0.5);
                else on = m.x == (int)floor(_a * sqrt(saturate(1.0 - (float)(m.y * m.y) / (b * b))) + 0.5);
                if (!on) return NONE;

                int parity = (_c.x + _c.y) & 1;
                uint pair = (uint)(_c.x + _a) / 2u;
                if (_style == 1)
                {
                    if (parity != 0 || (_sparse > 0 && pair % (uint)(_sparse + 1) != 0u)) return NONE;
                }
                else if (_style == 2)
                {
                    // 축 위의 픽셀은 각도가 토막 경계에 딱 걸리므로, 오차로 앞 토막에 떨어지지 않게 아주 조금 밀어 준다.
                    uint segment = (uint)floor((atan2(_c.y * 2.0, _c.x) + PI) / TWO_PI * 12.0 + 0.001) % 12u;
                    if (segment % 3u == 2u || (_sparse > 0 && parity != 0)) return NONE;
                }
                else if (_sparse > 0 && (parity != 0 || (_sparse > 1 && (pair & 1u) != 0u))) return NONE;

                return _c.y > 0 ? 0.7 : 0.0;    // 뒤쪽(위) 반은 어둡다
            }

            // 바닥에 누운 꽉 찬 타원. _holes만큼 픽셀이 빠진다.
            float FilledEllipse(int2 _c, int _a, float _holes)
            {
                int b = (int)((uint)_a / 2u);
                float d = length(_c / float2(_a + 0.5, b + 0.5));
                if (d > 1.0) return NONE;
                if (_holes > 0.0 && Hash01(_c.x + _a, b - _c.y, 91) < _holes * (0.5 + d)) return NONE;
                return d > 0.8 ? 0.4 : 0.0;
            }

            // 불덩이: 둘레를 14토막으로 나눠 흔들고, 심(강조) -> 밝음 -> 어두움으로 식으며, _holes만큼 구멍이 뚫린다.
            float Fireball(int2 _c, int _r, float _core, float _holes, float _dim, int _seed)
            {
                float d = length((float2)_c);
                float2 dir = d > 0.0 ? (float2)_c : float2(1.0, 0.0);    // 한가운데는 각도가 없다
                float around = (atan2(dir.y, dir.x) + PI) / TWO_PI * 14.0;
                uint lobe = (uint)floor(around) % 14u;
                float wobble = lerp(Hash01((int)lobe, _seed, 1), Hash01((int)((lobe + 1u) % 14u), _seed, 1), frac(around));
                float edge = _r + (wobble - 0.5) * 2.4;
                if (d > edge) return NONE;

                float t = d / max(edge, 0.5) + _dim;
                int center = _r + 2;
                if (_holes > 0.0 && Hash01(_c.x + center, center - _c.y, _seed * 7 + 3) < _holes * (0.35 + t)) return NONE;
                if (t < _core) return ACCENT;
                return t < 0.55 ? 0.0 : (t < 0.78 ? 0.4 : (t < 0.93 ? 0.7 : 1.0));
            }

            // 방사 충격선 8가닥. 45도 간격에서 조금씩 어긋나 있고 길이가 제각각이라 픽셀마다 가장 가까운 한 가닥만 본다.
            float Rays(int2 _c, int _frame, int _set)
            {
                static const float angles[16] = { 8, 52, 97, 141, 188, 232, 276, 322, 25, 70, 116, 160, 205, 250, 296, 340 };
                static const float lengths[16] = { 1.0, 0.7, 1.0, 0.8, 1.0, 0.65, 0.95, 0.75, 0.75, 1.0, 0.7, 1.0, 0.8, 1.0, 0.65, 0.95 };
                static const float2 spans[5] = { float2(7, 14), float2(10, 19), float2(14, 23), float2(19, 24), float2(23, 24) };

                float degree = atan2((float)_c.y, (float)_c.x) * (180.0 / PI) + 360.0;
                int i = (int)((uint)floor((degree - angles[_set * 8]) / 45.0 + 0.5) % 8u) + _set * 8;
                float rad = angles[i] * (PI / 180.0);
                float2 dir = float2(cos(rad), sin(rad));
                float2 span = spans[_frame];
                float end = min(span.x + (span.y - span.x) * lengths[i], 24.0);
                float start = _frame == 4 ? end : min(span.x * (0.6 + 0.4 * lengths[i]), end);

                // 선을 반 픽셀 걸음으로 걸을 때 이 픽셀을 밟는지 본다(가까운 걸음 넷이면 충분하다).
                float last = floor((end + 0.01 - start) * 2.0);
                float k = floor((dot((float2)_c, dir) - start) * 2.0);
                float result = NONE;
                [unroll]
                for (int n = -1; n <= 2; n++)
                {
                    float s = k + n;
                    if (s < 0.0 || s > last) continue;
                    float t = start + s * 0.5;
                    if (all((int2)round(dir * t) == _c)) result = end - t < 1.0 ? 0.4 : 0.0;
                }
                return result;
            }

            // _c: 칸 중심 기준 픽셀(위가 +)
            float BigShape(int _shape, int2 _c)
            {
                if (_shape < 60)
                {
                    // 임팩트 섬광: 꽉 찬 원 -> 굵은 고리 -> 가는 고리 -> 점선 고리
                    float d = length((float2)_c);
                    if (_shape == 50) return d > 10.5 ? NONE : (d > 9.3 ? 0.4 : 0.0);
                    float r = _shape == 51 ? 12.5 : 13.5;
                    float thick = 54 - _shape;
                    bool on = d <= r && d > r - thick;
                    if (_shape == 53) on = on && ((_c.x + _c.y) & 1) == 0;
                    return on ? 0.0 : NONE;
                }
                if (_shape < 70) return Rays(_c, (int)((uint)(_shape - 60) % 5u), _shape >= 65 ? 1 : 0);
                if (_shape < 90)
                {
                    // 바닥 충격파 고리: 여섯 프레임에 걸쳐 번진다. 앞 세 프레임은 2px 굵기.
                    static const int radii[6] = { 5, 9, 13, 16, 18, 19 };
                    int frame = (int)((uint)(_shape - 70) % 6u);
                    int style = (int)((uint)(_shape - 70) / 6u);
                    int sparse = max(frame - 3, 0);
                    float ring = Ring(_c, radii[frame], style, sparse);
                    return ring < 0.0 && frame < 3 ? Ring(_c, radii[frame] - 1, style, sparse) : ring;
                }
                if (_shape < 100)
                {
                    // 불덩이 다섯 프레임 x 두 갈래
                    static const float4 steps[5] = { float4(7, 0.5, 0, 0), float4(11, 0.32, 0, 0), float4(13, 0, 0.1, 0), float4(14, 0, 0.35, 0.2), float4(14, 0, 0.65, 0.45) };
                    int frame = (int)((uint)(_shape - 90) % 5u);
                    float4 s = steps[frame];
                    return Fireball(_c, (int)s.x, s.y, s.z, s.w, 11 + frame + (_shape >= 95 ? 10 : 0));
                }

                // 용암 폭발 바닥: 번쩍임이 성글게 풀리는 동안 굵은 고리가 번진다.
                if (_shape == 100) return FilledEllipse(_c, 10, 0.0);
                if (_shape == 103) return Ring(_c, 26, 0, 1);
                int a = _shape == 101 ? 15 : 21;
                float blast = Ring(_c, a, 0, 0);
                if (blast < 0.0) blast = Ring(_c, a - 1, 0, 0);
                return blast < 0.0 ? FilledEllipse(_c, _shape == 101 ? 13 : 14, _shape == 101 ? 0.45 : 0.8) : blast;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // 시트 애니메이션 UV -> 전체 픽셀 번호 -> (프레임, 행, 칸 안 픽셀). 행 0이 맨 위다.
                int cell = (int)_CellPx;
                int2 grid = (int2)_Grid.xy;
                // 화면 픽셀 중심이 칸 경계에 정확히 걸리면 오차로 이웃 칸을 번갈아 읽어 모양이 찢어진다. 1/512칸 밀어 늘 한쪽으로 읽는다.
                int2 sheet = clamp((int2)floor(input.uv * _Grid.xy * _CellPx + 1.0 / 512.0), 0, grid * cell - 1);
                sheet.y = grid.y * cell - 1 - sheet.y;
                int2 tile = (int2)((uint2)sheet / (uint)cell);
                int2 p = sheet - tile * cell;

                float4 rowA = tile.y == 0 ? _Row0A : (tile.y == 1 ? _Row1A : (tile.y == 2 ? _Row2A : _Row3A));
                float4 rowB = tile.y == 0 ? _Row0B : (tile.y == 1 ? _Row1B : (tile.y == 2 ? _Row2B : _Row3B));
                int code = (int)(tile.x < 4 ? rowA[tile.x] : rowB[tile.x - 4]);
                if (code == 0) discard;

                int darker = (int)((uint)code / 200u);
                int shape = code - darker * 200;
                float tone;
                [branch]
                if (shape < 50) tone = SmallShape(shape, p, cell);
                else tone = BigShape(shape, int2(p.x - (cell >> 1), (cell >> 1) - p.y));
                clip(tone + 0.5);

                float t = saturate(input.color.a);
                if (tone > 5.0 || darker == 3) return half4(_AccentColor.rgb * lerp(_AccentGlowMin, _AccentGlowMax, t), 1.0h);

                // 명암 네 단계(화면에 보이는 회색 255/219/184/143의 선형 값)
                int level = (tone > TONE_L ? 1 : 0) + (tone > TONE_M ? 1 : 0) + (tone > TONE_D ? 1 : 0);
                if (_TwoTone > 0.5) level = level > 1 ? 1 : 0;
                level = min(level + darker, 3);
                float shade = level == 0 ? 1.0 : (level == 1 ? 0.7084 : (level == 2 ? 0.4793 : 0.2747));
                return half4(input.color.rgb * shade * lerp(_GlowMin, _GlowMax, t * _BodyGlow), 1.0h);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
