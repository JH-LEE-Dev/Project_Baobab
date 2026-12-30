Shader "Custom/VFX/NGPlusBlackHole"
{
    // 새 게임+ 블랙홀(3스테이지 전리품)의 본체와 둘레. 쿼드의 종류(정점 z)마다 다른 것을 그린다.
    // 0 본체: 형태를 버티지 못하고 이쪽저쪽이 불쑥 튀어나왔다 패이는 검은 구와 그 뒤에서 어긋나 점멸하는 같은 모양의 구들, 그리고 그 둘레에서 휘어 보이는 숲. 뒤쪽 구의 자리·색·잘림은 VFX_NGPlusBlackHole이 정해 넘긴다.
    //   휘는 길은 픽셀마다 빛 한 가닥을 블랙홀 옆으로 쏘아 따라간다(슈바르츠실트 근사). 구 근처에서 숲이 감겨 보인다.
    //   번개가 치면 구에서 그쪽을 보는 옆면이 잠깐 빛을 받는다.
    // 1 숲: 맺힐 때와 꺼질 때 화면이 안으로 끌려가고, 열리고 터질 때 출렁임이 숲을 훑고 지나가며 둘레가 밝아진다.
    // 2 번개: 마디의 자리와 시각은 NGPlusBlackHoleBolts가 정하고, 여기서는 앞머리가 달려 나가고 빛무리를 두른 채 잔 굽이가 흐르다 뿌리부터 빠져나가는 모양을 그린다. 구보다 뒤에 있는 마디는 구에 가린다.
    // 섞기는 One SrcAlpha다. 알파 0이면 그 픽셀을 갈아 끼우고, 1이면 빛만 더한다. 값은 VFX_NGPlusBlackHole이 MaterialPropertyBlock으로 넘긴다.
    Properties
    {
        _GlowMax ("Glow Max (가장 밝은 픽셀의 배율)", Float) = 2.2
        _GlowBase ("Glow Base (중간 픽셀의 배율)", Float) = 1.05
        _ColVoid ("Void", Color) = (0.01, 0.006, 0.03, 1)
        _ColDeep ("Deep", Color) = (0.42, 0.22, 0.85, 1)
        _ColBase ("Base", Color) = (0.74, 0.5, 1, 1)
        _ColHot ("Hot", Color) = (0.97, 0.9, 1, 1)
        // 번개 테두리의 두 색(한쪽씩 어긋나 붙는다)
        _FringeA ("Bolt Fringe A", Color) = (0.3, 0.85, 1, 1)
        _FringeB ("Bolt Fringe B", Color) = (0.95, 0.35, 1, 1)
        // 출렁임 고리가 기운 각(도)
        _Roll ("Roll", Float) = -17
        _Center ("Center (px) xy, 화면이 휘는 기준 반지름(px) z, 검은 구 반지름(px) w", Vector) = (0, 0, 16, 25)
        // xy 쓰지 않음, 화면 휘어짐 세기 z, 쿼드 반지름(px) w
        _State ("State", Vector) = (0, 0, 1, 100)
        _Squash ("Squash Axis XY, Amount", Vector) = (1, 0, 0, 0)
        _FrontCut ("Front Cut Shift, Drop, Thickness, Seed", Vector) = (0, 0, 0, 1)
        // 번개 빛이 오는 쪽 xy, 세기(0~1), 하이라이트가 미끄러진 각(라디안)
        _Flash ("Flash", Vector) = (0, 1, 0, 0)
        _GhostCount ("Ghost Count", Float) = 0
        // 안으로 끌리는 거리(px), 끌리는 반지름(px), 출렁임 반지름(px), 출렁임 거리(px)
        _Warp ("Warp", Vector) = (0, 1, 0, 0)
        // 둘레 밝기, 빛 반지름(px), 바깥 쿼드 반지름(px), 출렁임 모양 시드
        _Light ("Light", Vector) = (0, 1, 1, 0)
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

        Blend One SrcAlpha, Zero One
        ZWrite Off
        ZTest Always
        Cull Off

        // 앞에 선 나무·캐릭터의 윤곽(NGPlusFrontMask)이 찍힌 칸은 비켜 그린다
        Stencil
        {
            Ref 64
            ReadMask 64
            WriteMask 0
            Comp NotEqual
        }

        Pass
        {
            Name "NGPlusBlackHole"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Include/NGPlusPixelFx.hlsl"

            #define PPU 32.0
            #define PIXEL_BIAS (1.0 / 300.0)
            #define SHADOW_RADIUS 2.6
            #define MAX_STEPS 40
            // VFX_NGPlusBlackHole의 GhostCapacity, NGPlusBlackHoleBolts의 SegmentCount와 같아야 한다
            #define GHOST_CAPACITY 6
            #define BOLT_COUNT 384
            // 번개 앞머리가 한 마디를 지나는 시간(초). NGPlusBlackHoleBolts의 StepDelay와 같아야 줄기가 끊기지 않고 이어지며 뻗는다.
            #define BOLT_STEP 0.0015
            // 꺼질 때 한 마디가 빠져나가는 시간(초). NGPlusBlackHoleBolts의 TailDelay와 같아야 한다.
            #define BOLT_TAIL 0.0015
            // 번개 둘레의 빛무리가 번지는 거리(px)
            #define BOLT_HALO 4.0
            // 마디 대신 그리는 것(NGPlusBlackHoleBolts의 RootSpot·LandSpot·Spark): 구 겉면에 맺힌 빛, 땅에 닿은 번쩍임, 튀는 불꽃
            #define BOLT_ROOT 8.0
            #define BOLT_LAND 9.0
            #define BOLT_SPARK 10.0
            #define SPARK_FALL 420.0
            // 선형 색 공간. 주석은 원래의 sRGB 값이다.
            #define DIM_GHOST 0.2633                            // 밝기 0.55
            #define GLOSS_BRIGHT float3(0.0108, 0.0100, 0.0331) // (0.105, 0.10, 0.20)
            #define GLOSS_DARK float3(0.0039, 0.0039, 0.0116)   // (0.05, 0.05, 0.11)
            // VFX_NGPlusBlackHole의 LumpCount와 같아야 한다
            #define LUMP_COUNT 3

            TEXTURE2D(_CameraSortingLayerTexture);

            CBUFFER_START(UnityPerMaterial)
                float _GlowMax;
                float _GlowBase;
                float4 _ColVoid;
                float4 _ColDeep;
                float4 _ColBase;
                float4 _ColHot;
                float4 _FringeA;
                float4 _FringeB;
                float _Roll;
                float4 _Center;
                float4 _State;
                float4 _Squash;
                float4 _FrontCut;
                float4 _Flash;
                float _GhostCount;
                float4 _Warp;
                float4 _Light;
            CBUFFER_END

            // 앞(검은 구에 가까운 것)부터 차례로 담긴다
            float4 _Ghost[GHOST_CAPACITY];      // xy 어긋남(y 아래), z 반지름
            float4 _GhostColor[GHOST_CAPACITY];
            float4 _GhostCut[GHOST_CAPACITY];   // x 밀리는 폭, y 빠질 확률, z 토막 두께, w 씨앗(음수면 세로로 자른다)

            // 구의 겉면이 한쪽으로 튀어나오거나 패인 자리: 방향 xy, 크기(반지름의 비율, 음수면 패임) z, 뾰족한 정도 w
            float4 _Lump[LUMP_COUNT];

            // 번개 마디(블랙홀 아래 땅에서 잰 화면 px)와 시각(시작, 길이, 굵기 px, 정수부 휘는 폭 + 소수부 시드). 굵기가 음수면 구보다 뒤에 있다.
            float4 _BoltLine[BOLT_COUNT];
            float4 _BoltTime[BOLT_COUNT];
            // 연 뒤 시간, 잔 굽이가 흐르는 박자, 가운데로 끌려든 뒤 남은 거리(0~1), 그릴 쪽(0 뒤, 1 앞)
            float4 _BoltClock;
            float4 _BoltGround; // 땅 중심(px)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 seeds : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 world : TEXCOORD0;
                nointerpolation float kind : TEXCOORD1;
                nointerpolation float4 seg : TEXCOORD2;  // 번개 마디(px)
                nointerpolation float4 bolt : TEXCOORD3; // 나이(0~1), 굵기(px), 시드, 휘는 폭
                nointerpolation float2 head : TEXCOORD4; // 앞머리가 이 마디를 지난 비율, 꼬리가 빠져나간 비율
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                o.kind = input.positionOS.z;
                if (o.kind > 1.5)
                {
                    int index = (int)(input.seeds.x + 0.5);
                    float4 clock = _BoltTime[index];
                    float t = (_BoltClock.x - clock.x) / max(clock.y, 0.001);
                    if (t < 0.0 || t > 1.0 || (clock.z > 0.0 ? 1.0 : 0.0) != _BoltClock.w)
                    {
                        o.positionHCS = float4(2.0, 2.0, 0.0, 1.0);
                        return o;
                    }
                    float thick = abs(clock.z);
                    float2 a = lerp(_Center.xy, _BoltGround.xy + _BoltLine[index].xy, _BoltClock.z);
                    float form = floor(clock.w);
                    if (form > BOLT_ROOT - 0.5)
                    {
                        float2 extent = thick * 2.2 + 2.0;
                        float2 middle = a;
                        o.seg = float4(a, a);
                        if (form > BOLT_SPARK - 0.5)
                        {
                            float2 speed = _BoltLine[index].zw;
                            float now = _BoltClock.x - clock.x;
                            float before = max(now - 0.028, 0.0);
                            o.seg = float4(a + speed * before - float2(0.0, 0.5 * SPARK_FALL * before * before), a + speed * now - float2(0.0, 0.5 * SPARK_FALL * now * now));
                            middle = (o.seg.xy + o.seg.zw) * 0.5;
                            extent = abs(o.seg.zw - o.seg.xy) * 0.5 + 2.0;
                        }
                        o.world = (middle + input.positionOS.xy * extent) / PPU;
                        o.bolt = float4(t, thick, frac(clock.w) * 97.0, form);
                        o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                        return o;
                    }
                    float2 b = lerp(_Center.xy, _BoltGround.xy + _BoltLine[index].zw, _BoltClock.z);
                    float2 along = normalize(b - a + 0.0001);
                    float2 end = input.positionOS.x < 0.0 ? a - along * 2.0 : b + along * 2.0;
                    o.world = (end + float2(-along.y, along.x) * input.positionOS.y * (floor(clock.w) * 1.5 + thick + BOLT_HALO + 2.0)) / PPU;
                    o.seg = float4(a, b);
                    o.head = float2((_BoltClock.x - clock.x) / BOLT_STEP, 1.0 - (clock.x + clock.y - _BoltClock.x) / BOLT_TAIL);
                    o.bolt = float4(t, thick, frac(clock.w) * 97.0, floor(clock.w));
                    o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                    return o;
                }

                float2 world = (_Center.xy + input.positionOS.xy * (o.kind > 0.5 ? _Light.z : _State.w)) / PPU;
                o.world = world;
                o.positionHCS = TransformWorldToHClip(float3(world, 0.0));
                return o;
            }

            // 토막의 해시(정수 연산이라 기기마다 같은 모양이 나온다)
            float Hs(int a, int b, int c)
            {
                uint h = uint(a + 4096) * 0x9e3779b9u + uint(b + 4096) * 0x7feb352du + uint(c + 4096) * 0x51ed270bu;
                h = (h ^ (h >> 16)) * 0x7feb352du;
                h = (h ^ (h >> 15)) * 0x846ca68bu;
                h ^= h >> 16;
                return float(h) / 4294967296.0;
            }

            // 늘어나고 튀어나온 구를 반듯한 원으로 되돌린 자리(게임 좌표)
            float2 Deform(float2 local)
            {
                float2 parallel = dot(local, _Squash.xy) * _Squash.xy;
                float2 q = parallel / (1.0 + _Squash.z) + (local - parallel) * (1.0 + _Squash.z);
                float2 way = q / max(length(q), 0.001);
                float grow = 1.0;
                [unroll] for (int i = 0; i < LUMP_COUNT; i++) grow += _Lump[i].z * pow(max(dot(way, _Lump[i].xy), 0.001), _Lump[i].w);
                return q / max(grow, 0.5);
            }

            // y가 아래인 좌표를 게임 좌표로 뒤집어 구의 변형을 반영한다
            float2 DeformFlipped(float2 local)
            {
                return Deform(float2(local.x, -local.y));
            }

            // 잘린 토막: x 옆으로 밀린 칸 수, y 보이는지, z 밝기 배율
            float3 Slab(float y, float4 cut)
            {
                if (cut.z < 0.5) return float3(0.0, 1.0, 1.0);

                int seed = (int)abs(cut.w);
                int k = (int)floor((y + 200.0 + floor(Hs(seed, 1, 1) * cut.z)) / cut.z);
                if (Hs(k, seed, 2) < 0.3) k -= 1;
                float on = step(Hs(k, seed, 3), 0.62);
                float shift = (Hs(k, seed, 4) < 0.5 ? -1.0 : 1.0) * (0.3 + 0.7 * Hs(k, seed, 5)) * cut.x * on;
                return float3(floor(shift + 0.5), step(cut.y, Hs(k, seed, 6)), Hs(k, seed, 7) < 0.22 ? DIM_GHOST : 1.0);
            }

            // xy 밀린 양, z 보이는지, w 밝기 배율
            float4 CutPiece(float2 p, float4 cut)
            {
                bool vertical = cut.w < 0.0;
                float3 slab = Slab(vertical ? p.x : p.y, cut);
                return float4(vertical ? float2(0.0, slab.x) : float2(slab.x, 0.0), slab.yz);
            }

            // p는 구 가운데에서 잰 자리(y가 아래)
            float4 BodyColor(float2 p)
            {
                float radius = _Center.w;

                // 맨 앞의 검은 구. 잘려 빠진 토막 자리에는 뒤의 구나 배경이 보인다.
                float4 front = CutPiece(p, _FrontCut);
                if (front.z > 0.5 && radius > 0.6)
                {
                    float2 local = DeformFlipped(p - front.xy);
                    float r = length(local);
                    if (r <= radius)
                    {
                        float3 color = 0.0;
                        float depth = radius - r;
                        float2 way = local / max(r, 0.5);
                        float2 top;
                        sincos(2.214 + _Flash.w, top.y, top.x); // 멈춰 있을 때 왼쪽 위(-0.6, 0.8)
                        float light = dot(way, top);
                        if (radius > 8.0 && depth < radius * 0.42 && light > 0.55 && depth > 1.5)
                        {
                            float gloss = (light - 0.55) / 0.45 * (1.0 - depth / (radius * 0.42));
                            color = gloss > 0.52 ? GLOSS_BRIGHT : (gloss > 0.2 ? GLOSS_DARK : float3(0.0, 0.0, 0.0));
                        }
                        // 번개가 친 쪽의 옆면이 빛을 받는다. 가장자리는 밝고 안으로 갈수록 계단으로 어두워진다.
                        if (_Flash.z > 0.02)
                        {
                            float shine = saturate(dot(way, _Flash.xy) * 1.35 - 0.35) * saturate(1.0 - depth / (radius * 0.55)) * _Flash.z;
                            shine += NGPlusChecker(floor(p)) ? 0.05 : -0.05;
                            if (shine > 0.62) color = lerp(_FringeB.rgb, 1.0, 0.45);
                            else if (shine > 0.36) color = _FringeB.rgb * 0.38 + _ColDeep.rgb * 0.12;
                            else if (shine > 0.14) color = _FringeB.rgb * 0.09 + _ColDeep.rgb * 0.05;
                        }
                        return float4(color, 1.0);
                    }
                }

                float4 sum = 0.0;
                int count = min((int)_GhostCount, GHOST_CAPACITY);
                [loop] for (int i = 0; i < count; i++)
                {
                    float4 ghost = _Ghost[i];
                    float2 q = p - ghost.xy;
                    // 둘러싼 원 밖이면 토막을 계산하지 않는다
                    if (length(DeformFlipped(q)) > ghost.z + (_GhostCut[i].x + 1.0) * 1.7) continue;

                    float4 piece = CutPiece(q, _GhostCut[i]);
                    if (piece.z < 0.5 || length(DeformFlipped(q - piece.xy)) > ghost.z) continue;

                    float alpha = _GhostColor[i].a * (1.0 - sum.a);
                    sum += float4(_GhostColor[i].rgb * (piece.w * alpha), alpha);
                    if (sum.a >= 0.999) break;
                }
                return sum;
            }

            // 숲이 밀리고 끌리는 거리(px)와 출렁임 마루의 세기. 한쪽으로 기운 납작한 고리가 울퉁불퉁하게 퍼진다.
            float2 Warp(float2 _d, out float _crest)
            {
                _crest = 0.0;
                float r = max(length(_d), 0.001);
                float2 dir = _d / r;
                // 끌리는 반지름은 그 방향의 화면 끝을 넘지 않는다. 끝에 닿기 전에 끌림이 0이 되므로 화면 밖 그림이 필요 없다.
                float4 here = TransformWorldToHClip(float3(_Center.xy / PPU, 0.0));
                float4 there = TransformWorldToHClip(float3(_Center.xy / PPU + 1.0, 0.0));
                float2 toEdge = (1.0 + here.xy / here.w * sign(_d * (there.xy / there.w - here.xy / here.w)) * -1.0) / abs(there.xy / there.w - here.xy / here.w) * PPU;
                float2 press = abs(dir) / max(toEdge, 8.0);
                press *= press;
                float whole = 1.0 / (_Warp.y * _Warp.y);
                float reach = pow(press.x * press.x * press.x + press.y * press.y * press.y + whole * whole * whole, -1.0 / 6.0);
                float x = r / max(reach, 1.0);
                float2 offset = x < 1.0 ? dir * (_Warp.x * reach / _Warp.y * 6.75 * x * (1.0 - x) * (1.0 - x)) : 0.0;
                if (_Warp.w < 0.3) return offset;

                float s, c;
                sincos(radians(_Roll * 0.6), s, c);
                float2 e = float2(_d.x * c + _d.y * s, (_d.y * c - _d.x * s) * 1.5);
                float angle = atan2(e.y, e.x);
                float rough = sin(angle * 3.0 + _Light.w) * 0.07 + sin(angle * 5.0 - _Light.w * 1.7) * 0.045 + sin(angle * 8.0 + _Light.w * 2.3) * 0.025;
                float k = (length(e) - _Warp.z * (1.0 + rough)) / (16.0 + _Warp.z * 0.14);
                if (abs(k) >= 1.0) return offset;

                float bump = (1.0 - k * k) * (1.0 - k * k);
                _crest = bump * saturate(_Warp.w / 10.0) * (0.75 + 3.0 * rough);
                return offset - dir * (_Warp.w * bump);
            }

            float3 Behind(float2 _px)
            {
                float4 clip = TransformWorldToHClip(float3(_px / PPU, 0.0));
                float2 uv = clip.xy / clip.w * 0.5 + 0.5;
                #if UNITY_UV_STARTS_AT_TOP
                uv.y = 1.0 - uv.y;
                #endif
                // 화면 밖에는 가져올 그림이 없다. 가장자리에서 거울처럼 되접어 끝줄이 길게 번지지 않게 한다.
                uv = 1.0 - abs(1.0 - abs(uv));
                return SAMPLE_TEXTURE2D_LOD(_CameraSortingLayerTexture, sampler_PointClamp, clamp(uv, 0.002, 0.998), 0).rgb;
            }

            // 둘레가 밝아지는 정도. 띠가 보이지 않게 촘촘히 끊고 경계는 체커로 섞는다.
            float Glow(float2 _px, float2 _d)
            {
                float f = saturate(1.0 - length(_d) / max(_Light.y, 1.0));
                f = f * f * 40.0 + (NGPlusChecker(floor(_px)) ? 0.25 : -0.25);
                return max(floor(f + 0.5), 0.0) / 40.0 * _Light.x;
            }

            float3 Lit(float3 _color, float _glow)
            {
                if (_glow <= 0.0) return _color;

                // 이미 밝은 바닥(모래·눈)은 덜 밝힌다. 그대로 곱하면 그 자리만 하얗게 날아간다.
                float bright = max(_color.r, max(_color.g, _color.b));
                return _color + (_color * lerp(_ColBase.rgb, 1.0, 0.35) + _ColBase.rgb * 0.05) * (_glow / (1.0 + 2.2 * bright * _glow));
            }

            // 구 둘레에서 휘어 보이는 숲. 알파 1이면 그릴 것이 없다.
            float4 Bent(float2 _px, float2 _d, float2 _warp, float _glow)
            {
                if (_Center.z < 0.6) return float4(0.0, 0.0, 0.0, 1.0);

                float unitPx = _Center.z / SHADOW_RADIUS;
                float2 b = _d / unitPx;
                float reach = _State.w / unitPx;
                float bLen = length(b);
                if (bLen > reach) return float4(0.0, 0.0, 0.0, 1.0);

                float zFar = min(reach, 11.0);
                float3 pos = float3(b, zFar);
                float3 dir = float3(0.0, 0.0, -1.0);
                float h2 = dot(b, b);

                [loop]
                for (int s = 0; s < MAX_STEPS; s++)
                {
                    float r2 = dot(pos, pos);
                    float r = sqrt(r2);
                    if (r < 1.0) return float4(0.0, 0.0, 0.0, 0.0);
                    if (pos.z < -zFar || pos.z > zFar + 0.5) break;

                    float dt = clamp(0.22 * (r - 0.75), 0.05, 1.1);
                    dir += -1.5 * h2 * pos / (r2 * r2 * r) * dt;
                    pos += dir * dt;
                }

                // 빠져나간 빛이 가리키는 뒤쪽 화면. 쿼드 끝으로 갈수록 원래 자리로 돌아온다.
                float back = max(-dir.z, 0.15);
                float2 bent = pos.xy + dir.xy / back * 2.0;
                float keep = 1.0 - smoothstep(0.45, 1.0, bLen / reach);
                // 바로 아래 땅은 거의 휘지 않는다. 휘면 땅의 그림자가 초승달로 찌그러져 어디 위에 떠 있는지 읽히지 않는다.
                keep *= 1.0 - 0.9 * smoothstep(SHADOW_RADIUS * 0.9, SHADOW_RADIUS * 1.6, -b.y);
                float2 offset = (bent - b) * unitPx * keep * _State.z;
                offset = clamp(offset, -_State.w * 1.6, _State.w * 1.6);
                offset = round(offset + _warp);
                if (dot(offset, offset) < 0.5) return float4(0.0, 0.0, 0.0, 1.0);
                return float4(Lit(Behind(_px + offset), _glow), 0.0);
            }

            // 꺾은선으로 휘는 정도. 양 끝은 마디에 붙어 있다.
            float Bend(float _u, float _seed, float _knots, float _width)
            {
                float x = saturate(_u) * _knots;
                float cell = min(floor(x), _knots - 1.0);
                float a = cell < 0.5 ? 0.0 : NGPlusHash2(float2(cell, _seed)) * 2.0 - 1.0;
                float b = cell > _knots - 1.5 ? 0.0 : NGPlusHash2(float2(cell + 1.0, _seed)) * 2.0 - 1.0;
                return lerp(a, b, x - cell) * _width;
            }

            // 번개의 밝기: 번쩍이고 거의 꺼졌다가 한 번 더 번쩍이고 사라진다
            float Envelope(float _t)
            {
                float first = 1.0 - smoothstep(0.2, 0.32, _t) * 0.95;
                float again = smoothstep(0.46, 0.5, _t) * (1.0 - smoothstep(0.66, 1.0, _t)) * 0.95;
                return max(first * (1.0 - smoothstep(0.6, 0.7, _t)), again);
            }

            // 번개의 시작점과 끝점. 줄기가 허공에서 뚝 잘려 보이지 않게 이어 준다.
            float4 Spot(float2 _p, Varyings _i)
            {
                float t = _i.bolt.x;
                float size = _i.bolt.y;
                float3 cool = lerp(_FringeB.rgb, _FringeA.rgb, 0.4);
                if (_i.bolt.w > BOLT_SPARK - 0.5)
                {
                    if (NGPlusLinePx(_p, floor(_i.seg.xy) + 0.5, floor(_i.seg.zw) + 0.5, 0.5) < 0.0) discard;
                    return float4(lerp(1.6, cool, smoothstep(0.25, 0.8, t)), 0.0);
                }

                float2 d = _p - _i.seg.xy;
                float core;
                float spread;
                float light;
                if (_i.bolt.w > BOLT_LAND - 0.5)
                {
                    // 땅에 눕는다: 하얗게 번쩍인 자리는 금세 오므라들고, 빛은 바닥으로 번지며 사그라든다
                    d.y *= 2.0;
                    light = (1.0 - t) * (1.0 - t);
                    core = size * 0.62 * light;
                    spread = size * lerp(0.9, 2.0, 1.0 - light);
                }
                else
                {
                    // 구 겉면에 빛이 맺혀 부풀었다가 번개가 빠져나간 뒤 스러진다
                    light = smoothstep(0.0, 0.22, t) * (1.0 - smoothstep(0.5, 1.0, t));
                    core = size * 0.42 * light;
                    spread = size * 1.7 * light;
                }
                // 매끈한 원이 아니라 살짝 울퉁불퉁하게 일렁인다
                float angle = atan2(d.y, d.x);
                float r = length(d) * (1.0 + 0.16 * sin(angle * 3.0 + _i.bolt.z + _BoltClock.y * 2.0) + 0.1 * sin(angle * 5.0 - _i.bolt.z));
                if (core > 0.6 && r <= core) return float4(lerp(1.0, _GlowMax, light).xxx, 0.0);
                if (core > 0.6 && r <= core + 1.0) return float4(lerp(_FringeB.rgb, 1.0, 0.35), 0.0);

                float halo = saturate(1.0 - r / max(spread, 1.0));
                halo = floor(halo * light * 6.0 + (NGPlusChecker(floor(_p)) ? 0.7 : 0.3)) / 6.0;
                if (halo <= 0.0) discard;
                return float4(cool * halo * 0.6, 1.0);
            }

            float4 Bolt(Varyings i)
            {
                float2 p = floor(i.world * PPU + PIXEL_BIAS) + 0.5;
                // 구 뒤로 지나가는 마디는 구에 가린다
                if (_BoltClock.w < 0.5 && length(Deform(p - _Center.xy)) < _Center.w + 0.5) discard;

                [branch]
                if (i.bolt.w > BOLT_ROOT - 0.5) return Spot(p, i);

                float2 ab = i.seg.zw - i.seg.xy;
                float size = max(length(ab), 0.001);
                float2 along = ab / size;
                float u = dot(p - i.seg.xy, along) / size;
                float t = i.bolt.x;
                float seed = i.bolt.z;

                // 앞머리가 길을 따라 달려가고, 꺼질 때는 뿌리부터 같은 길로 빠져나간다
                if (u > i.head.x || u < i.head.y) discard;

                // 큰 줄기는 제자리에 있고, 잔 굽이만 이 모양에서 다음 모양으로 미끄러지듯 흐른다
                float beat = _BoltClock.y + seed;
                float tick = floor(beat);
                float ripple = lerp(Bend(u, seed + tick * 3.7, 2.0, i.bolt.w), Bend(u, seed + (tick + 1.0) * 3.7, 2.0, i.bolt.w), smoothstep(0.0, 1.0, beat - tick));
                float side = dot(p - i.seg.xy, float2(-along.y, along.x)) - ripple;
                // 번쩍일 때 굵고, 식으면서 가늘어진다
                float light = Envelope(t);
                float body = max(1.0, i.bolt.y * lerp(0.4, 1.0, light));
                float away = abs(side) - 0.5 * body;

                // 심지는 하얗다가 식으면서 보랏빛이 돈다
                float3 cool = lerp(_FringeB.rgb, _FringeA.rgb, 0.4);
                float seen = saturate(light * 1.7);
                if (away <= 0.0) return float4(lerp(lerp(cool, 1.0, 0.55), 1.0, light) * lerp(1.0, _GlowMax, light) * seen, 1.0 - seen);
                if (away <= 1.0)
                {
                    float cover = saturate(0.3 + 0.6 * light) * seen;
                    return float4((side > 0.0 ? _FringeA.rgb : _FringeB.rgb) * (0.7 + 0.5 * light) * cover, 1.0 - cover);
                }

                // 둘레로 옅게 번지는 빛무리. 마디끼리 겹쳐 밝은 점이 생기지 않게 마디 길이 안에서만 그린다.
                if (u < 0.0 || u > 1.0) discard;
                float halo = saturate(1.0 - (away - 1.0) / BOLT_HALO);
                halo *= halo * light * saturate(i.bolt.y * 0.4);
                halo = floor(halo * 6.0 + (NGPlusChecker(floor(p)) ? 0.7 : 0.3)) / 6.0;
                if (halo <= 0.0) discard;
                return float4(cool * halo * 0.45, 1.0);
            }

            float4 frag(Varyings i) : SV_Target
            {
                [branch]
                if (i.kind > 1.5) return Bolt(i);

                float2 px = floor(i.world * PPU + PIXEL_BIAS) + 0.5;
                float2 d = px - _Center.xy;
                float crest;
                float2 warp = Warp(d, crest);
                float glow = Glow(px, d) + crest * 0.4;
                [branch]
                if (i.kind > 0.5)
                {
                    float2 move = round(warp);
                    if (dot(move, move) > 0.5) return float4(Lit(Behind(px + move), glow), 0.0);
                    if (abs(glow) < 0.01) discard;
                    return float4(Lit(Behind(px), glow) - Behind(px), 1.0);
                }

                float4 ball = BodyColor(float2(d.x, -d.y));
                if (ball.a > 0.999) return float4(ball.rgb, 0.0);

                float4 around = Bent(px, d, warp, glow);
                float4 color = float4(ball.rgb + around.rgb * (1.0 - ball.a), around.a * (1.0 - ball.a));
                if (color.a > 0.999) discard;
                return color;
            }
            ENDHLSL
        }
    }
}
