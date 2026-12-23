Shader "Custom/VFX/NGPlusSporeField"
{
    // 새 게임+ 몽글포자(2스테이지 전리품) - 포자 대폭발에서 솟구쳤다 쏟아지는 포자와 바닥 장판을 그린다(VFX_NGPlusSporeField가 메쉬를 채운다).
    // 조각(쿼드) 하나하나의 움직임은 정점 셰이더가 태어난 시각·사라질 시각과 _Now만으로 계산하므로, 재생 중 CPU는 _Now만 넘긴다.
    // 픽셀은 월드 32PPU 격자에 찍고 출력은 불투명이다(색 x 발광 배율). 사라질 때는 반투명 대신 크기 줄이기·체커로 성기게 한다.
    // 색은 렌더러마다 MaterialPropertyBlock으로 넘긴다(단계 색). 알파는 쓰지 않는다.
    Properties
    {
        _GlowMin ("Glow Min (발광 세기 0의 배율)", Float) = 1.0
        _GlowMax ("Glow Max (발광 세기 1의 배율)", Float) = 3.0
        _ColDeep ("Deep", Color) = (0.56, 0.85, 0.54, 1)
        _ColBase ("Base", Color) = (0.77, 0.97, 0.74, 1)
        _ColHot ("Hot", Color) = (0.96, 1, 0.94, 1)
        // 터지는 순간 튀는 불티의 강조색 둘
        _ColPopA ("Pop A", Color) = (1, 0.94, 0.45, 1)
        _ColPopB ("Pop B", Color) = (0.45, 1, 0.86, 1)
        _Now ("Now", Float) = 0
        // 장판 박자: 지속 피해 간격(초)
        _TickPeriod ("Tick Period", Float) = 0.5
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

        Pass
        {
            Name "NGPlusSporeField"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Include/NGPlusPixelFx.hlsl"

            #define PPU 32.0
            // 화면 격자가 칸 경계에 정확히 걸리는 자리에서도 한쪽 칸으로 고르게 읽도록 비켜 읽는 값(다른 픽셀 셰이더와 같다)
            #define PIXEL_BIAS (1.0 / 300.0)

            // 조각 종류(VFX_NGPlusSporeField의 상수와 같아야 한다)
            #define KIND_PUFF 0.0
            #define KIND_SPECK 1.0
            #define KIND_MOTE 2.0
            #define KIND_GRAIN 3.0
            #define KIND_CHIP 4.0
            #define KIND_MAT 5.0
            #define KIND_FLARE 6.0
            #define KIND_SPARK 7.0

            // 솟은 포자가 바닥으로 내리꽂히는 시간(초)과 처음 솟는 높이(px)
            #define FALL_TIME 0.17
            #define GRAIN_START_Z 14.0
            // 꽂힌 자리에서 튀는 부스러기의 중력(px/초^2). VFX_NGPlusSporeField의 ChipGravity와 같아야 한다.
            #define CHIP_GRAVITY 420.0

            CBUFFER_START(UnityPerMaterial)
                float _GlowMin;
                float _GlowMax;
                float4 _ColDeep;
                float4 _ColBase;
                float4 _ColHot;
                float4 _ColPopA;
                float4 _ColPopB;
                float _Now;
                float _TickPeriod;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;   // 목표 자리(월드)
                float4 a : TEXCOORD0;           // 모서리 x·y(±1), 종류, 시드(0~1)
                float4 b : TEXCOORD1;           // 태어난 시각, 사라지는 시각, 출발점(목표 기준 px) x·y
                float4 c : TEXCOORD2;           // 크기(px), 장판 박자 시작 시각(물결 늦음 포함), 높이(px), 종류마다 다른 값
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 world : TEXCOORD0;
                nointerpolation float4 center : TEXCOORD1;  // 중심 px x·y, 종류, 시드
                nointerpolation float4 state : TEXCOORD2;   // 종류마다 다른 상태 값
            };

            float Ease(float _t) { _t = saturate(_t); return 1.0 - (1.0 - _t) * (1.0 - _t) * (1.0 - _t); }

            // 약한 공기 흐름(대략 -1 ~ 1). 자리가 가까우면 비슷한 쪽으로 밀려서 떠 있는 포자가 덩어리째 살짝 일렁인다.
            float2 Flow(float2 _p, float _t)
            {
                float a = dot(_p, float2(0.031, 0.052)) + _t * 2.1;
                float b = dot(_p, float2(-0.066, 0.037)) - _t * 2.9 + 1.7;
                float c = dot(_p, float2(0.018, -0.093)) + _t * 1.4 + 4.1;
                return float2(0.86, -0.51) * cos(a) * 0.5 + float2(0.49, 0.87) * cos(b) * 0.35 + float2(-0.98, -0.19) * cos(c) * 0.3;
            }

            // 포자 자리(터진 자리 기준 px). 꽂힐 자리 쪽으로 곧게 튕겨 나가 제 높이에 떠 있다가, 마지막 FALL_TIME 동안 점점 빨라지며 내리꽂힌다.
            // _c = 저항, 떠 있는 높이, 공기 흐름에 일렁이는 폭, 모양
            float2 GrainOffset(float2 _origin, float2 _landing, float4 _c, float _t, float _life, out float _fall)
            {
                float across = (1.0 - exp(-_c.x * _t)) / (1.0 - exp(-_c.x * _life));
                _fall = saturate((_t - (_life - FALL_TIME)) / FALL_TIME);
                float z = lerp(GRAIN_START_Z, _c.y, 1.0 - exp(-9.0 * _t)) * (1.0 - _fall * _fall);
                float2 offset = _landing * across + float2(0.0, z);
                return offset + Flow(_origin + offset, _Now) * _c.z * min(1.0, _t / 0.25) * (1.0 - _fall);
            }

            // 불티 자리: 확 튀어 나갔다가 저항으로 멈추며 떨어진다.
            float2 SparkOffset(float2 _reach, float4 _c, float _t)
            {
                return _reach * (1.0 - exp(-_c.x * _t)) + float2(0.0, _c.y * _t - 130.0 * _t * _t);
            }

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float kind = input.a.z;
                float seed = input.a.w;
                float birth = input.b.x;
                float death = input.b.y;
                float2 target = input.positionOS.xy * PPU;
                float size = input.c.x;

                float age = _Now - birth;
                float2 center = target;
                float2 ext = 0.0;
                float4 state = 0.0;

                // 아직 태어나지 않았거나 다 사라진 조각은 넓이 없는 쿼드가 된다.
                if (age >= 0.0 && _Now < death)
                {
                    // 장판 박자: 피해가 들어가는 순간마다 물결이 가운데서 바깥으로 지나가며 포자가 부푼다.
                    float tickAge = _Now - input.c.y;
                    float tick = floor(tickAge / _TickPeriod);
                    float tickPhase = tickAge - tick * _TickPeriod;
                    float pulse = tickAge < 0.0 ? 0.0 : saturate(1.0 - tickPhase / 0.16);

                    if (kind == KIND_PUFF)
                    {
                        // size는 알 크기 단계(1 = 2x2, 2 = 5px, 3 = 7px, 4 = 9px). 포자가 꽂히는 순간 하얗게 퐁 터지듯 넘치게 부풀었다 제 크기로 가라앉는다.
                        // 박자마다 한 단계 볼록 부풀었다 돌아온다(알마다 조금씩 어긋나 몽글몽글 끓는 것처럼 보인다).
                        float grown = age / lerp(0.2, 0.32, frac(seed * 5.77));
                        float level = grown < 0.15 ? max(1.0, size - 1.0) : (grown < 0.75 ? size + 1.0 : (grown < 1.2 ? size : (grown < 1.5 ? max(1.0, size - 1.0) : size)));
                        float late = NGPlusHash(seed * 33.7) * 0.09;
                        // 알마다 이번 박자에 반응하는 세기가 달라 장판 전체가 한꺼번에 번쩍이지 않는다.
                        float answer = NGPlusHash(seed * 71.3 + tick * 5.17);
                        bool bPuffed = answer > 0.4 && tickAge >= 0.0 && tickPhase > late && tickPhase < late + 0.1;
                        level += bPuffed && size > 1.5 ? 1.0 : 0.0;
                        float leave = saturate((death - _Now) / 0.3);
                        level = min(level, floor(leave * (size + 1.0)));
                        float light = tickAge < 0.0 ? 0.0 : saturate(1.0 - max(0.0, tickPhase - late) / 0.24) * step(late, tickPhase) * (answer > 0.55 ? 1.0 : 0.3);
                        light = max(light, 2.0 * saturate(1.0 - age / 0.14));
                        state = float4(level, light, 0.0, 0.0);
                        ext = max(level, 0.0) + 2.0;
                        center.y += level;
                    }
                    else if (kind == KIND_MAT)
                    {
                        // 송이 밑에 깔리는 포자 깔개: 가운데서 번져 나왔다가 끝에 다시 줄어든다.
                        float r = size * Ease(age / 0.6) * saturate((death - _Now) / 0.35);
                        state = float4(r, 0.0, 0.0, 0.0);
                        ext = float2(ceil(r) + 2.0, ceil(r * 0.5) + 2.0);
                    }
                    else if (kind == KIND_SPECK)
                    {
                        state = float4(size, max(saturate(1.0 - age / 0.12), pulse * 0.4), 0.0, 0.0);
                        ext = 2.0;
                    }
                    else if (kind == KIND_MOTE)
                    {
                        // 박자마다 일부만 포자를 한 알 띄운다. 천천히 떠올라 흔들리다 깜빡이며 사라진다.
                        float pick = NGPlusHash(seed * 91.7 + tick * 3.31);
                        float u = tickPhase / _TickPeriod;
                        if (tickAge >= 0.0 && pick < 0.42)
                        {
                            float drift = NGPlusHash(seed * 17.3 + tick * 7.7);
                            center.y += 4.0 + (9.0 + 12.0 * drift) * (1.0 - (1.0 - u) * (1.0 - u));
                            center.x += sin(u * 5.0 + drift * 6.28) * 2.0;
                            bool bBlink = u > 0.62 && 0.0 == fmod(floor(u * 24.0), 2.0);
                            state = float4(drift, 1.0 - u, 0.0, 0.0);
                            ext = bBlink ? 0.0 : 2.0;
                        }
                    }
                    else if (kind == KIND_GRAIN)
                    {
                        // b.zw = 내려앉는 자리(터진 자리 기준), c = GrainOffset의 _c. 모양은 0 점, 1 +, 2 x, 3 2x2, 10 이상이면 초반 속도선
                        // 터진 직후 한순간 멈칫했다가 뒤늦게 튕겨 나간다(폭발이 묵직하게 느껴지는 짧은 정지).
                        float life = death - birth;
                        bool bHeld = age < 0.075;
                        age = age < 0.025 ? age * 1.6 : (bHeld ? 0.04 : (age < 0.3 ? 0.04 + (age - 0.075) * 1.1556 : age));
                        float fall;
                        float2 offset = GrainOffset(target, input.b.zw, input.c, age, life, fall);
                        center = target + offset;

                        float2 back = 0.0;
                        bool bStreak = input.c.w > 9.5;
                        if (bStreak && age < 0.28)
                        {
                            float unused;
                            back = GrainOffset(target, input.b.zw, input.c, max(age - 0.05, 0.0), life, unused) - offset;
                            back *= min(1.0, 17.0 / max(length(back), 0.001));
                        }
                        else if (fall > 0.0)
                        {
                            // 굵은 포자는 길고 두꺼운 꼬리를, 잔 포자는 짧은 꼬리를 끌고 떨어진다.
                            back = float2(0.0, floor((input.c.w > 2.5 && input.c.w < 9.5 || input.c.w > 12.5 ? 15.0 : 5.0) * fall));
                        }

                        // 떠 있는 동안 저마다 반짝이다가, 쏟아지기 직전에 하얗게 번쩍인다.
                        float cue = abs(age - (life - FALL_TIME - 0.03));
                        float twinkle = NGPlusHash(seed * 57.0 + floor(age * 11.0 + seed * 5.0));
                        float tone = (cue < 0.045 || bHeld) ? 3.0 : bStreak && age < lerp(0.12, 0.29, frac(seed * 9.13)) ? 2.4 : ((age < 0.16 || fall > 0.0 || twinkle > 0.8) ? 2.0 : 1.0);
                        state = float4(floor(back + 0.5), tone, input.c.w - (bStreak ? 10.0 : 0.0));
                        ext = max(abs(back.x), abs(back.y)) + 3.0;
                    }
                    else if (kind == KIND_FLARE)
                    {
                        // 섬광의 살 하나. b.zw = 뻗는 끝(가운데 기준), c.x = 뿌리 굵기. 두 프레임 만에 다 뻗고, 뿌리부터 빠져나가며 사라진다.
                        float life = death - birth;
                        float head = min(1.0, 0.55 + age / 0.05);
                        float tail = saturate((age - 0.03) / (life - 0.03));
                        state = float4(input.b.zw * head, tail, size * (1.0 - 0.6 * tail));
                        ext = abs(state.xy) + size + 1.0;
                    }
                    else if (kind == KIND_SPARK)
                    {
                        // 터지며 튀는 불티. b.zw = 튀는 거리, c = 저항·솟는 빠르기·크기(1 점, 2 2x2)·색(0 단계 색, 1·2 강조색)
                        float u = age / (death - birth);
                        float2 offset = SparkOffset(input.b.zw, input.c, age);
                        float2 back = SparkOffset(input.b.zw, input.c, max(age - 0.04, 0.0)) - offset;
                        back *= min(1.0, 13.0 / max(length(back), 0.001));
                        center = target + offset;
                        bool bBlink = u > 0.6 && NGPlusHash(seed * 31.0 + floor(age * 30.0)) < 0.45;
                        state = float4(floor(back + 0.5), u, input.c.z * 10.0 + input.c.w);
                        ext = bBlink ? 0.0 : max(abs(back.x), abs(back.y)) + 3.0;
                    }
                    else if (kind == KIND_CHIP)
                    {
                        // 포자가 꽂힌 자리에서 튀는 부스러기. b.zw = 옆으로·위로 튀는 빠르기, c.x = 바닥 위 앞뒤 빠르기
                        center = target + float2(input.b.z * age, size * age + input.b.w * age - 0.5 * CHIP_GRAVITY * age * age);
                        state = float4(age / (death - birth), 0.0, 0.0, 0.0);
                        ext = 2.0;
                    }
                }

                center = floor(center + 0.5);
                float2 world = (center + input.a.xy * ext) / PPU;
                o.positionHCS = TransformWorldToHClip(float3(world, 0.0));
                o.world = world;
                o.center = float4(center, kind, seed);
                o.state = state;
                return o;
            }

            half4 Output(float4 _color, float _glow)
            {
                return half4((half3)(_color.rgb * lerp(_GlowMin, _GlowMax, saturate(_glow))), 1.0h);
            }

            // 둥근 알 안쪽인지. 단계마다 모가 나지 않는 크기만 쓴다(0 = 점, 1 = 2x2, 2 = 5px, 3 = 7px, 4 = 9px, 5 = 11px).
            bool InBall(float2 _p, float _level)
            {
                if (_level < 0.5) return dot(_p, _p) < 0.5;
                if (_level < 1.5) return _p.x > -0.5 && _p.x < 1.5 && _p.y > -0.5 && _p.y < 1.5;
                float limit = _level < 2.5 ? 5.5 : (_level < 3.5 ? 10.5 : (_level < 4.5 ? 17.5 : 26.5));
                return dot(_p, _p) < limit;
            }

            // 몽글한 윤곽: 각도마다 볼록한 마디가 이어지는 반지름 배율(마디 사이가 살짝 팬다)
            float Lumps(float _angle, float _count, float _phase, float _depth)
            {
                return 1.0 - _depth + _depth * abs(cos(_angle * _count * 0.5 + _phase));
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 cell = floor(i.world * PPU + PIXEL_BIAS);
                float2 p = cell - i.center.xy;
                float kind = i.center.z;
                float seed = i.center.w;

                if (kind == KIND_PUFF)
                {
                    // 둥근 알 하나. 평평한 두 톤(아래 초승달만 한 톤 깊다)에 왼쪽 위 빛점 하나. 송이는 알 여러 개가 붙어 이룬다.
                    float level = i.state.x;
                    float light = i.state.y;
                    if (level < -0.5 || false == InBall(p, level)) discard;
                    if (level < 1.5) return Output(light > 0.4 ? _ColHot : _ColBase, 0.35 * light);

                    // 아래·오른쪽 초승달(큰 알은 두 칸). 이웃한 알끼리 뭉개지지 않게 갈라 주는 경계다.
                    if (false == InBall(p - float2(-1.0, 1.0), level)) return Output(_ColDeep, 0.0);
                    if (level > 3.5 && false == InBall(p - float2(-2.0, 2.0), level)) return Output(_ColDeep, 0.0);

                    // 빛점(ㄱ자 한두 칸). 박자에 부풀 때는 빛점이 커져 알이 속에서부터 밝아진다.
                    float2 spot = p - float2(-1.0, 1.0) * floor(level * 0.5);
                    if (light > 0.35 && InBall(p - float2(-1.0, 1.0), level - 1.0)) return Output(_ColHot, 0.08 + 0.24 * light);
                    bool bSpot = level > 2.5 ? (spot.x > -0.5 && spot.y < 0.5 && spot.x - spot.y < 1.5) : dot(spot, spot) < 0.5;
                    return bSpot ? Output(_ColHot, 0.3) : Output(_ColBase, 0.0);
                }

                if (kind == KIND_MAT)
                {
                    // 체커 한 겹. 테두리는 들쭉날쭉하게 풀린다.
                    if (false == NGPlusChecker(cell)) discard;
                    float2 e = float2(p.x, p.y * 2.0);
                    float edge = i.state.x * Lumps(atan2(e.y, e.x), 7.0, seed * 6.2832, 0.3) - length(e);
                    if (edge < 0.0 || (edge < 4.0 && NGPlusHash2(cell) > 0.55)) discard;
                    return Output(_ColDeep, 0.0);
                }

                if (kind == KIND_SPECK)
                {
                    float2 a = abs(p);
                    bool bOn = i.state.x < 1.5 ? (a.x + a.y < 0.5) : (a.y < 0.5 && p.x > -0.5 && p.x < 1.5);
                    if (false == bOn) discard;
                    return i.state.y > 0.3 ? Output(_ColHot, i.state.y * 0.7) : Output(seed < 0.45 ? _ColBase : _ColDeep, 0.0);
                }

                if (kind == KIND_MOTE)
                {
                    if (abs(p.x) + abs(p.y) > (i.state.x > 0.72 && i.state.y > 0.5 ? 1.5 : 0.5)) discard;
                    return Output(i.state.y > 0.45 ? _ColHot : _ColBase, 0.25 + 0.45 * i.state.y);
                }

                if (kind == KIND_GRAIN)
                {
                    float4 color = i.state.z > 1.5 ? _ColHot : (i.state.z > 0.5 ? _ColBase : _ColDeep);
                    float glow = i.state.z > 2.5 ? 1.0 : i.state.z > 1.5 ? 0.45 : (i.state.z > 0.5 ? 0.15 : 0.0);
                    float2 a = abs(p);
                    // 번쩍이는 순간에는 점도 십자로 커진다.
                    if (i.state.z > 2.5 && a.x + a.y < 1.5) return Output(color, glow);
                    if (i.state.w > 2.5)
                    {
                        // 굵은 꼬리: 머리 쪽은 두 칸, 끝은 한 칸
                        if (i.state.y > 3.5 && p.y > 0.5 && p.y < i.state.y + 0.5 && p.x > -0.5 && p.x < (p.y < i.state.y * 0.6 ? 1.5 : 0.5))
                            return p.y < i.state.y * 0.4 ? Output(_ColHot, 0.5) : Output(_ColBase, 0.15);
                        if (p.x > -0.5 && p.x < 1.5 && p.y > -0.5 && p.y < 1.5) return Output(color, glow);
                    }
                    else if (a.x + a.y < 0.5) return Output(i.state.w > 0.5 ? _ColHot : color, i.state.w > 0.5 ? 0.45 : glow);
                    if (i.state.w < 2.5 && (i.state.w > 1.5 ? (a.x < 1.5 && a.y < 1.5 && abs(a.x - a.y) < 0.5) : (i.state.w > 0.5 && a.x + a.y < 1.5))) return Output(color, glow);

                    // 꼬리: 지나온 쪽으로 한 픽셀 굵기 선
                    float2 back = i.state.xy;
                    bool bWide = abs(back.x) >= abs(back.y);
                    float along = bWide ? p.x : p.y;
                    float span = bWide ? back.x : back.y;
                    float side = bWide ? p.y : p.x;
                    float slope = bWide ? back.y : back.x;
                    if (abs(span) < 0.5 || along * span <= 0.0 || abs(along) > abs(span) + 0.5) discard;
                    if (abs(side - floor(slope * along / span + 0.5)) > 0.5) discard;
                    if (i.state.z > 2.2 && i.state.z < 2.6) return abs(along) < abs(span) * 0.6 ? Output(_ColHot, 0.75) : Output(_ColBase, 0.3);
                    return Output(abs(along) < 1.5 ? _ColBase : _ColDeep, 0.1);
                }

                if (kind == KIND_FLARE)
                {
                    // 뿌리가 굵고 끝이 뾰족한 살. 여럿이 가운데서 겹쳐 들쭉날쭉한 별 모양 섬광이 된다.
                    float2 tip = i.state.xy;
                    float along = dot(p, tip) / max(dot(tip, tip), 1.0);
                    if (along < i.state.z || along > 1.0) discard;
                    float side = length(p - tip * along);
                    if (side > max(0.6, i.state.w * (1.0 - along))) discard;
                    // 속은 하얗고 끝으로 갈수록 단계 색이라 눈부신 흰 덩어리가 되지 않는다.
                    if (along < 0.42) return Output(_ColHot, 0.7 * (1.0 - i.state.z));
                    return along < 0.7 ? Output(_ColBase, 0.55) : Output(seed < 0.5 ? _ColPopA : _ColPopB, 0.6);
                }

                if (kind == KIND_SPARK)
                {
                    float big = floor(i.state.w / 10.0);
                    float pick = i.state.w - big * 10.0;
                    float4 color = pick > 1.5 ? _ColPopB : (pick > 0.5 ? _ColPopA : _ColBase);
                    bool bHot = i.state.z < 0.1;
                    float2 a = abs(p);
                    bool bHead = big > 1.5 ? (p.x > -0.5 && p.x < 1.5 && p.y > -0.5 && p.y < 1.5) : a.x + a.y < 0.5;
                    if (bHead) return bHot ? Output(_ColHot, 1.0) : Output(color, 0.95 * (1.0 - 0.5 * i.state.z));

                    float2 back = i.state.xy;
                    float reach = dot(back, back);
                    float along = dot(p, back) / max(reach, 0.001);
                    if (reach < 1.0 || along <= 0.0 || along > 1.0 || length(p - back * along) > 0.55) discard;
                    return Output(color, 0.6 * (1.0 - along));
                }

                // KIND_CHIP
                if (abs(p.x) + abs(p.y) > 0.5) discard;
                return i.state.x < 0.5 ? Output(_ColHot, 0.4) : Output(_ColBase, 0.0);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
