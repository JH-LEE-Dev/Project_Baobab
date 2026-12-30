Shader "Custom/VFX/NGPlusBlackHoleDust"
{
    // 새 게임+ 블랙홀 둘레의 별가루와 바닥(VFX_NGPlusBlackHole이 메쉬와 값을 넘긴다).
    // - 별가루: 범위 안 땅에서 생겨 땅을 스치듯 끌려가다 블랙홀 아래에서 떠올라 빨려 든다(낙하 법칙이라 가까울수록 빨라져 줄로 늘어난다).
    // - 섬광·불티: 불티는 맺히는 동안 바깥에서 한 점으로 모여든다. 섬광은 열릴 때 빛줄기가 찢겨 날아가는 모양이다.
    // - 빛 꼬리: 끝날 때 가는 빛 몇 가닥이 튀어 나가 휘며 떨어지고, 지나간 자리에 가루를 흘린다.
    // - 풀려난 별가루: 끝날 때 고운 알갱이가 한 점에서 부드럽게 퍼졌다가 흔들리며 내려앉는다. 빨려 들던 별가루와 같은 크기와 색이다.
    // - 땅: 블랙홀 바로 아래의 그림자와, 번개가 꽂힌 자리에서 땅이 밝아지는 빛이다(곱하기 섞기를 쓰는 다른 재질로 그린다). 범위 전체를 어둡게 하지는 않는다.
    // 조각의 움직임은 전부 정점 셰이더가 시간만으로 계산한다. CPU는 값 몇 개만 넘긴다.
    Properties
    {
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 0
        _ColDeep ("Deep", Color) = (0.42, 0.22, 0.85, 1)
        _ColBase ("Base", Color) = (0.74, 0.5, 1, 1)
        _ColHot ("Hot", Color) = (0.97, 0.9, 1, 1)
        // 블랙홀 바로 아래 땅에 지는 그림자(곱하는 색)
        _ColShade ("Shade (곱하는 색)", Color) = (0.42, 0.38, 0.6, 1)
        // 번개가 비춘 땅에 도는 색
        _ColBolt ("Bolt Light", Color) = (0.75, 0.6, 1, 1)
        _Hole ("Hole (px) xy, 검은 구 반지름 z", Vector) = (0, 0, 16, 0)
        _Ground ("Ground (px) xy, 범위 가로 반지름 z, 별가루 양 w", Vector) = (0, 0, 128, 0)
        // 시작 뒤 시간, 오그라든 정도, 끝날 때 풀려나는 별가루의 양(0~1), 별가루가 살랑이는 정도(0~1)
        _Clock ("Clock", Vector) = (0, 0, 0, 0)
        // 터진 뒤 시간(음수면 없음), 터진 크기, 열리기까지 남은 시간(음수면 없음), 불티가 돌아간 각(판마다 다르다)
        _Burst ("Burst", Vector) = (-1, 1, -1, 0)
        // 찢어지는 빛의 긴 쪽·짧은 쪽 반지름(px), 빛이 기운 각(라디안), 빛줄기가 눌린 정도(클수록 그 면에 납작하다)
        _Flare ("Flare", Vector) = (0, 0, 0, 0)
        // 날아가는 빛줄기의 반지름(px, 0이면 없음), 흩어진 정도(0~1), 하얀 가운데의 반지름(px), 모양 시드
        _Blast ("Blast", Vector) = (0, 0, 0, 0)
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

        Blend [_SrcBlend] [_DstBlend]
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "NGPlusBlackHoleDust"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Include/NGPlusPixelFx.hlsl"

            #define PPU 32.0
            #define PIXEL_BIAS (1.0 / 300.0)

            // 조각 종류(VFX_NGPlusBlackHole과 같아야 한다)
            #define KIND_POOL 0.0
            #define KIND_DUST 1.0
            #define KIND_SPARK 2.0
            #define KIND_FLARE 3.0
            #define KIND_GRAIN 4.0
            #define KIND_TRAIL 5.0
            #define KIND_SHED 6.0

            CBUFFER_START(UnityPerMaterial)
                float _SrcBlend;
                float _DstBlend;
                float4 _ColDeep;
                float4 _ColBase;
                float4 _ColHot;
                float4 _ColShade;
                float4 _ColBolt;
                float4 _Hole;
                float4 _Ground;
                float4 _Clock;
                float4 _Burst;
                float4 _Flare;
                float4 _Blast;
            CBUFFER_END

            // 번개가 꽂힌 자리(px) xy, 번지는 반지름(땅 위 px) z, 밝기 w. NGPlusBlackHoleBolts의 LightCount와 같아야 한다.
            #define LIGHT_COUNT 10
            float4 _BoltLight[LIGHT_COUNT];

            struct Attributes
            {
                float4 positionOS : POSITION; // 모서리 xy(±1), 종류 z
                float4 seeds : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 world : TEXCOORD0;
                nointerpolation float4 color : TEXCOORD1; // a = 선 굵기의 절반(0이면 웅덩이, 음수면 섬광)
                nointerpolation float4 seg : TEXCOORD2;
            };

            // 땅 위 자리 _from(땅 중심 기준, 납작해지기 전 px)에서 출발한 별가루의 자리. _u = 0 ~ 1
            float2 DustPos(float2 _from, float _u)
            {
                float s = pow(saturate(_u), 1.55);
                float shrink = pow(max(1.0 - s, 0.0), 2.0 / 3.0);
                float rise = 1.0 - shrink;
                float2 height = _Hole.xy - _Ground.xy;
                return _Ground.xy + float2(_from.x, _from.y * 0.5) * shrink + height * rise * rise * sqrt(rise);
            }

            // 맺힐 때 떨어지는 빛의 자리. 기운 면 위에서 휘어지며 떨어진다. _t = 닿기까지 남은 시간
            float2 GatherPos(float4 _seed, float _t)
            {
                float fall = 1.0 - exp(-5.5 * _t);
                float angle = _seed.x * TWO_PI + _Burst.w + fall * 1.1;
                float2 p = float2(cos(angle), sin(angle) * 0.5) * lerp(40.0, 190.0, _seed.y) * _Burst.y * fall;
                return _Hole.xy + float2(p.x * 0.956 + p.y * 0.292, p.y * 0.956 - p.x * 0.292);
            }

            // 각도 방향으로 이어지는 1차원 무늬
            float RingNoise(float _turn, float _count, float _seed)
            {
                float x = _turn * _count;
                float i = floor(x);
                float f = x - i;
                f = f * f * (3.0 - 2.0 * f);
                float a = NGPlusHash2(float2(i - _count * floor(i / _count), _seed));
                i += 1.0;
                float b = NGPlusHash2(float2(i - _count * floor(i / _count), _seed));
                return lerp(a, b, f);
            }

            // 바깥으로 날아가는 빛줄기 한 겹(각도 칸마다 하나). 앞뒤 끝이 가늘고, 꼬리가 머리를 따라잡으며 사라진다. 반환값은 밝기.
            float Streak(float _turn, float _r, float _count, float _seed, float _size)
            {
                float x = _turn * _count;
                float cell = floor(x);
                float pick = NGPlusHash2(float2(cell, _seed));
                // 몰린 쪽과 빈 쪽이 있다
                float crowd = RingNoise(_turn, 5.0, _seed + 1.0);
                if (pick > 0.12 + 0.8 * crowd * crowd) return 0.0;

                float far = NGPlusHash2(float2(cell, _seed + 2.0));
                float slow = NGPlusHash2(float2(cell, _seed + 3.0));
                float t = saturate(_Blast.y * lerp(1.0, 1.7, slow));
                float reach = _Blast.x * lerp(0.35, 1.3, far * far) * _size;
                float head = reach * (1.0 - pow(1.0 - t, 3.5));
                float tail = reach * pow(t, 1.5);
                if (_r > head || _r < tail || head - tail < 1.0) return 0.0;

                float k = (_r - tail) / (head - tail);
                float across = abs(x - cell - 0.5 - (slow - 0.5) * 0.5) * TWO_PI * _r / _count;
                float width = lerp(1.0, 4.6, pick) * _size * sqrt(k) * (1.0 - k * k) * 1.7;
                if (across > max(width, 0.55)) return 0.0;

                return (0.25 + 0.85 * max(k, 0.0)) * (1.0 - 0.75 * t);
            }

            // 이어지는 얼룩(값 0 ~ 1)
            float Blot(float2 _p)
            {
                float2 i = floor(_p);
                float2 f = _p - i;
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(NGPlusHash2(i), NGPlusHash2(i + float2(1.0, 0.0)), f.x),
                            lerp(NGPlusHash2(i + float2(0.0, 1.0)), NGPlusHash2(i + 1.0), f.x), f.y);
            }

            // 풀려난 별가루의 자리. 한 점에서 부드럽게 퍼졌다가 느려지고, 흔들리며 땅으로 내려앉는다.
            float2 GrainPos(float4 _seed, float _t)
            {
                float angle = _seed.x * TWO_PI;
                float2 p = float2(cos(angle), sin(angle)) * (0.12 + 0.88 * _seed.y);
                // 얼룩으로 살짝 밀어 고르게 퍼진 원으로 보이지 않게 한다
                float2 q = p * 1.6 + _Burst.w;
                p += (float2(Blot(q), Blot(q + 19.3)) - 0.5) * 0.8;
                float2 spot = _Hole.xy + float2(p.x, p.y * 0.62 + 0.08) * 112.0 * _Burst.y * (1.0 - exp(-lerp(4.2, 8.0, _seed.z) * _t));
                spot.y -= lerp(16.0, 44.0, _seed.w) * (_t - (1.0 - exp(-2.0 * _t)) / 2.0) * lerp(1.0, 0.6, _Clock.w);
                // _Clock.w가 1이면 꽃잎처럼 좌우로 크게 살랑이며 천천히 내려앉는다
                spot.x += sin(_t * lerp(1.6, 3.2, _seed.z) + _seed.y * 40.0) * lerp(3.5, 10.0, _Clock.w) * saturate(_t - 0.2);
                return spot;
            }

            float TrailRandom(float _id, float _slot)
            {
                return NGPlusHash2(float2(_id * 3.0 + _slot * 0.37, _Burst.w + _slot * 5.3));
            }

            float TrailLife(float _id)
            {
                return lerp(0.5, 1.05, TrailRandom(_id, 1.0));
            }

            float TrailDelay(float _id)
            {
                float late = TrailRandom(_id, 9.0);
                return 0.13 * late * late;
            }

            // 튀어 나간 빛의 자리. 세게 튀었다가 공기에 막혀 느려지고, 조금씩 휘며 포물선으로 떨어진다. _id = 0 ~ 1
            float2 TrailPos(float _id, float _t)
            {
                // 몰린 쪽과 빈 쪽이 있다
                float angle = (_id + TrailRandom(_id, 2.0) * 0.05) * TWO_PI;
                angle += 0.4 * sin(angle * 2.0 + _Burst.w) + 0.25 * sin(angle * 3.0 + _Burst.w * 2.3);
                float reach = TrailRandom(_id, 3.0);
                float2 dir = float2(cos(angle), sin(angle) * 0.62 + 0.34);
                float2 spot = _Hole.xy + dir * lerp(62.0, 215.0, reach * sqrt(reach)) * _Burst.y * (1.0 - exp(-lerp(2.6, 4.6, TrailRandom(_id, 4.0)) * _t));
                spot += float2(-dir.y, dir.x) * (TrailRandom(_id, 5.0) - 0.5) * 90.0 * _t * _t;
                spot.y -= lerp(110.0, 230.0, TrailRandom(_id, 6.0)) * _t * _t;
                return spot;
            }

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float kind = input.positionOS.z;
                float2 corner = input.positionOS.xy;
                float4 seed = input.seeds;

                if (kind < 0.5)
                {
                    o.world = (_Ground.xy + corner * float2(_Ground.z + 4.0, _Ground.z * 0.5 + 4.0)) / PPU;
                    o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                    return o;
                }

                if (kind > 5.5)
                {
                    // 빛 꼬리가 지나간 자리에 떨어져 남는 가루
                    float born = 0.08 + 0.6 * seed.y;
                    float t = _Burst.x - born - TrailDelay(seed.x);
                    float life = lerp(0.35, 1.2, seed.z * seed.w);
                    float left = 1.0 - t / life;
                    if (_Burst.x < 0.0 || t < 0.0 || left <= 0.0 || TrailRandom(seed.x, 0.0) > _Clock.z || born > TrailLife(seed.x))
                    {
                        o.positionHCS = float4(2.0, 2.0, 0.0, 1.0);
                        return o;
                    }
                    float2 at = TrailPos(seed.x, born) + (float2(seed.z, frac(seed.w * 13.7)) - 0.5) * (4.0 + 14.0 * t);
                    at.y -= 46.0 * (t - (1.0 - exp(-2.5 * t)) / 2.5);
                    o.world = (floor(at) + (corner * 0.5 + 0.5) * (seed.z > 0.8 && left > 0.5 ? 2.0 : 1.0)) / PPU;
                    o.color = float4(left > 0.8 ? _ColHot.rgb * 1.4 : left > 0.3 ? _ColBase.rgb * 1.2 : _ColDeep.rgb * 1.15, 8.0);
                    o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                    return o;
                }

                if (kind > 3.5 && kind < 4.5)
                {
                    float t = _Burst.x - 0.02 * seed.z;
                    float life = lerp(0.55, 1.8, frac(seed.w * 7.3) * frac(seed.w * 3.1 + seed.y));
                    float left = 1.0 - t / life;
                    // 꺼지기 전에 몇 번 깜빡인다
                    bool blink = left < 0.4 && NGPlusHash(floor(t * 11.0 + seed.y * 9.0) + seed.x * 173.0) < 0.3;
                    if (_Burst.x < 0.0 || t < 0.0 || left <= 0.0 || seed.z > _Clock.z || blink)
                    {
                        o.positionHCS = float4(2.0, 2.0, 0.0, 1.0);
                        return o;
                    }
                    float width = seed.w > 0.8 && left > 0.45 ? 2.0 : 1.0;
                    o.world = (floor(GrainPos(seed, t)) + (corner * 0.5 + 0.5) * width) / PPU;
                    o.color = float4(left > 0.86 ? _ColHot.rgb * 1.7 : left > 0.68 ? _ColHot.rgb * 1.15 : left > 0.26 ? _ColBase.rgb * 1.2 : _ColDeep.rgb * 1.15, 8.0);
                    o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                    return o;
                }

                if (kind > 2.5 && kind < 3.5)
                {
                    float size = max(max(_Flare.x, _Flare.y), max(_Blast.x, _Blast.z) * 1.35) + 3.0;
                    o.world = (_Hole.xy + corner * size) / PPU;
                    o.color = float4(0.0, 0.0, 0.0, -1.0);
                    o.positionHCS = size > 3.5 ? TransformWorldToHClip(float3(o.world, 0.0)) : float4(2.0, 2.0, 0.0, 1.0);
                    return o;
                }

                float2 a = 0.0, b = 0.0;
                float thick = 0.5;
                float3 color = _ColBase.rgb;
                bool show = false;

                if (kind < 1.5)
                {
                    // 저마다 다른 주기로 되풀이하고, 되풀이마다 자리를 새로 뽑는다
                    float life = 0.85 + 0.95 * seed.y;
                    float beat = _Clock.x / life + seed.z;
                    float turn = floor(beat);
                    float u = beat - turn;
                    float angle = NGPlusHash(turn * 7.13 + seed.x * 91.7) * TWO_PI;
                    float far = NGPlusHash(turn * 3.71 + seed.w * 57.3);
                    // 셋 중 하나는 범위 테두리에서 생겨 어디까지 끌려오는지 보여 준다
                    far = seed.w < 0.4 ? 0.97 + 0.03 * far : sqrt(lerp(0.12, 0.95, far));
                    float2 from = float2(cos(angle), sin(angle)) * far * _Ground.z;
                    float born = _Clock.x - u * life;
                    show = seed.x < _Ground.w && born > 0.0;
                    // 꺼질 때는 가까운 것부터 저마다 다른 때에 쓸려 든다(한꺼번에 모이면 빗자루처럼 보인다)
                    float swept = saturate(_Clock.y * 2.2 - seed.y * 0.9 - far * 0.3);
                    swept *= swept;
                    show = show && swept < 1.0 && (_Clock.y <= 0.0 || seed.w < 0.45);
                    a = lerp(DustPos(from, u), _Hole.xy, swept);
                    b = lerp(DustPos(from, max(u - 0.028 / life, 0.0)), _Hole.xy, max(swept - 0.12, 0.0));
                    color = u < 0.4 ? lerp(_ColDeep.rgb, _ColBase.rgb, 0.5) : u < 0.965 ? _ColBase.rgb : _ColHot.rgb * 1.2;
                }
                else if (kind > 4.5)
                {
                    // 빛 꼬리: 지나온 길을 몇 토막으로 이어 그려 휘어져 보인다. 빠를 때 길고, 느려지면 저절로 짧아진다
                    // 저마다 조금씩 다른 때에 튀어 나간다(한꺼번에 뻗으면 별 도형으로 보인다)
                    float t = _Burst.x - TrailDelay(seed.x);
                    float life = TrailLife(seed.x);
                    float u = t / life;
                    show = t >= 0.0 && u < 1.0 && TrailRandom(seed.x, 0.0) < _Clock.z;
                    float lag = lerp(0.09, 0.2, TrailRandom(seed.x, 7.0)) * saturate((1.0 - u) * 2.0);
                    a = TrailPos(seed.x, max(t - lag * seed.y, 0.0));
                    b = TrailPos(seed.x, max(t - lag * (seed.y + seed.z), 0.0));
                    float cool = u * 0.75 + seed.y * 0.5;
                    color = cool < 0.2 ? _ColHot.rgb * 2.0 : cool < 0.42 ? _ColHot.rgb * 1.2 : cool < 0.85 ? _ColBase.rgb * 1.2 : _ColDeep.rgb * 1.15;
                    thick = 2.0 + (TrailRandom(seed.x, 8.0) > 0.6 && seed.y < 0.45 && u < 0.55 ? 1.0 : seed.y > 0.6 ? 0.4 : 0.5);
                }
                else if (_Burst.z >= 0.0)
                {
                    // 맺히는 동안: 둘레의 빛이 저마다 다른 거리에서 한 점으로 떨어진다
                    float t = _Burst.z * (0.7 + 0.9 * seed.z);
                    show = seed.w < 0.75 && t < 0.1 + 0.22 * seed.y;
                    a = GatherPos(seed, t);
                    b = GatherPos(seed, t + 0.035);
                    color = t < 0.09 ? _ColHot.rgb * 1.6 : _ColBase.rgb * 1.15;
                }

                if (false == show)
                {
                    o.positionHCS = float4(2.0, 2.0, 0.0, 1.0);
                    return o;
                }

                a = floor(a) + 0.5;
                b = floor(b) + 0.5;
                float2 p = lerp(min(a, b) - 1.5, max(a, b) + 1.5, corner * 0.5 + 0.5);
                o.color = float4(color, thick);
                o.seg = float4(a, b);
                o.world = p / PPU;
                o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 px = floor(i.world * PPU + PIXEL_BIAS) + 0.5;

                if (i.color.a > 7.0) return float4(i.color.rgb, 1.0);

                if (i.color.a < -0.5)
                {
                    float2 d = px - (floor(_Hole.xy) + 0.5);
                    float s, c;
                    sincos(_Flare.z, s, c);
                    float2 q = float2(d.x * c + d.y * s, d.y * c - d.x * s);
                    // 기운 면을 따라 가늘게 찢어지는 빛
                    float2 slit = max(abs(q) - 0.5, 0.0);
                    if (sqrt(slit.x / max(_Flare.x, 0.5)) + sqrt(slit.y / max(_Flare.y, 0.5)) < 1.0) return float4(_ColHot.rgb * 2.4, 1.0);
                    if (_Blast.x < 1.0) discard;

                    // 열릴 때 찢겨 날아가는 빛: 기운 면을 따라 길이·굵기·빠르기가 제각각인 빛줄기로 흩어진다
                    q.y *= _Flare.w;
                    float r = length(q);
                    float turn = atan2(q.y, q.x) / TWO_PI + 0.5;
                    float light = max(Streak(turn, r, 27.0, _Blast.w, 1.0), Streak(turn, r, 41.0, _Blast.w + 5.0, 0.55));
                    // 가운데는 하얗게 타오르다 금방 꺼진다
                    float core = _Blast.z * (0.75 + 0.5 * RingNoise(turn, 13.0, _Blast.w + 9.0));
                    if (r < core) light = 1.0;
                    if (light < 0.1) discard;
                    return float4(light > 0.78 ? _ColHot.rgb * 2.3 : light > 0.55 ? _ColHot.rgb * 1.3 : light > 0.24 ? _ColBase.rgb * 1.25 : _ColDeep.rgb, 1.0);
                }

                if (i.color.a < 0.1)
                {
                    float dither = NGPlusChecker(floor(px)) ? 0.07 : -0.07;
                    float3 tint = 1.0;
                    if (_Hole.z > 0.5)
                    {
                        // 떠 있는 자리를 땅에 붙들어 매는 그림자: 본체 바로 아래(떨림을 따라 옆으로만 움직인다)가 가장 짙고 바깥으로 두 겹으로 풀린다
                        float shade = length((px - float2(floor(_Hole.x) + 0.5, _Ground.y)) * float2(1.0, 2.0)) / _Hole.z;
                        if (shade + dither < 0.86) tint = _ColShade.rgb;
                        else if (shade + dither < 1.1) tint = lerp(_ColShade.rgb, 1.0, 0.5);
                    }

                    // 번개가 꽂힌 자리의 땅이 밝아진다. 거리는 땅 위에서 재므로 2:1로 눕고, 멀어질수록 계단으로 옅어진다.
                    float light = 0.0;
                    [loop]
                    for (int k = 0; k < LIGHT_COUNT; k++)
                    {
                        if (_BoltLight[k].w <= 0.01) continue;
                        float away = length((px - _BoltLight[k].xy) * float2(1.0, 2.0)) / max(_BoltLight[k].z, 1.0);
                        float left = saturate(1.0 - away);
                        light += left * left * _BoltLight[k].w;
                    }
                    light = floor(light * 7.0 + 0.5 + dither * 4.0) / 7.0;
                    if (light > 0.0) tint = tint * (1.0 + light) + _ColBolt.rgb * light * 0.12;
                    if (all(tint == 1.0)) discard;
                    return float4(tint, 1.0);
                }

                if (length(px - _Hole.xy) < _Hole.z * 0.96) discard;
                if (i.color.a > 2.0)
                {
                    if (NGPlusLinePx(px, i.seg.xy, i.seg.zw, max(i.color.a - 2.0, 0.5)) < 0.0 && any(px != i.seg.xy)) discard;
                    // 꼬리 끝은 성기게 끊긴다
                    if (i.color.a < 2.45 && NGPlusHash2(px * 0.53) < 0.5) discard;
                    return float4(i.color.rgb, 1.0);
                }
                // 머리에서 꼬리로 갈수록 가늘어진다
                float k = NGPlusLinePx(px, i.seg.xy, i.seg.zw, max(i.color.a, 0.5));
                if (k < 0.0 || NGPlusLinePx(px, i.seg.xy, i.seg.zw, max(i.color.a * (1.0 - k), 0.5)) < 0.0) discard;
                return float4(i.color.rgb, 1.0);
            }
            ENDHLSL
        }
    }
}
