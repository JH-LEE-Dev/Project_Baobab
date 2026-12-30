Shader "Custom/VFX/NGPlusBlackHole"
{
    // 검은 구 하나와 그 뒤에서 어긋나 점멸하는 같은 모양의 구들. 뒤쪽 구의 자리·색·잘림·박자는 VFX_NGPlusBlackHole이 정해 넘긴다.
    // 종류: 0 본체, 1 바닥 그림자, 2 빨려 드는 화면 조각, 3 화면 일렁임, 4 닫힐 때 흩어지는 입자
    // 구와 조각의 자리·잘림은 y가 아래로 커지는 좌표로 계산한다.
    Properties
    {
        _Center ("Center XY, Black Radius, Reach (px)", Vector) = (0, 0, 20, 20)
        _Ground ("Ground XY, Reach (px)", Vector) = (0, 0, 16, 0)
        _Squash ("Squash Axis XY, Amount", Vector) = (1, 0, 0, 0)
        _Flow ("Flow Age", Vector) = (0, 0, 0, 0)
        _Effect ("Ripple Progress", Vector) = (0, 0, 0, 0)
        _FrontCut ("Front Cut Shift, Drop, Thickness, Seed", Vector) = (0, 0, 0, 1)
        _GhostCount ("Ghost Count", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend One OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off

        Stencil
        {
            Ref 64
            ReadMask 64
            WriteMask 0
            Comp NotEqual
        }

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // VFX_NGPlusBlackHole의 GhostCapacity, ShardCount, BurstParticleCount와 같아야 한다.
            #define GHOST_CAPACITY 6
            #define BURST_PARTICLES 46
            // 선형 색 공간. 주석은 원래의 sRGB 값이다.
            #define DIM_GHOST 0.2633                            // 밝기 0.55
            #define DIM_SHARD 0.3185                            // 밝기 0.6
            #define SHADOW_ALPHA 0.61                           // sRGB에서 0.34로 어둡게 한 것
            #define GLOSS_BRIGHT float3(0.0108, 0.0100, 0.0331) // (0.105, 0.10, 0.20)
            #define GLOSS_DARK float3(0.0039, 0.0039, 0.0116)   // (0.05, 0.05, 0.11)
            #define CYAN float3(0.0802, 0.8714, 1.0)            // (80, 240, 255)
            #define RED float3(1.0, 0.0482, 0.1170)             // (255, 62, 96)
            #define WHITE_SOFT float3(0.8714, 0.8714, 1.0)      // (240, 240, 255)

            TEXTURE2D(_CameraSortingLayerTexture);
            SAMPLER(sampler_CameraSortingLayerTexture);

            CBUFFER_START(UnityPerMaterial)
                float4 _Center;
                float4 _Ground;
                float4 _Squash;
                float4 _Flow;
                float4 _Effect;
                float4 _FrontCut;
                float _GhostCount;
            CBUFFER_END

            // 앞(검은 구에 가까운 것)부터 차례로 담긴다
            float4 _Ghost[GHOST_CAPACITY];      // xy 어긋남(y 아래), z 반지름
            float4 _GhostColor[GHOST_CAPACITY];
            float4 _GhostCut[GHOST_CAPACITY];   // x 밀리는 폭, y 빠질 확률, z 토막 두께, w 씨앗(음수면 세로로 자른다)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 seed : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 pixel : TEXCOORD0;
                nointerpolation float kind : TEXCOORD1;
                nointerpolation float3 color : TEXCOORD2;
                nointerpolation float2 data : TEXCOORD3;
            };

            // 토막의 해시(정수 연산이라 기기마다 같은 모양이 나온다)
            float Hs(int a, int b, int c)
            {
                uint h = uint(a + 4096) * 0x9e3779b9u + uint(b + 4096) * 0x7feb352du + uint(c + 4096) * 0x51ed270bu;
                h = (h ^ (h >> 16)) * 0x7feb352du;
                h = (h ^ (h >> 15)) * 0x846ca68bu;
                h ^= h >> 16;
                return float(h) / 4294967296.0;
            }

            // 입자의 해시
            float Hh(int a, int b, int c)
            {
                uint h = uint(a + 1) * 0x9e3779b9u + uint(b + 7) * 0x7feb352du + uint(c + 3) * 0x51ed270bu;
                h = (h ^ (h >> 16)) * 0x7feb352du;
                h = (h ^ (h >> 15)) * 0x846ca68bu;
                h ^= h >> 16;
                return float(h >> 8) / 16777216.0;
            }

            Varyings Offscreen(Varyings output)
            {
                output.positionHCS = float4(2.0, 2.0, 0.0, 1.0);
                return output;
            }

            float4 ScreenClip(float2 worldPixel)
            {
                return TransformWorldToHClip(float3(worldPixel / 32.0, 0.0));
            }

            float3 ScreenColor(float2 worldPixel)
            {
                float4 position = ComputeScreenPos(ScreenClip(worldPixel));
                float2 uv = position.xy / position.w;
                return SAMPLE_TEXTURE2D_LOD(_CameraSortingLayerTexture, sampler_CameraSortingLayerTexture, saturate(uv), 0).rgb;
            }

            // 뜯겨 나온 화면 조각: 1~3칸, 빨려 들수록 색이 갈라진다
            Varyings ShardVert(Attributes input, Varyings output)
            {
                int index = (int)(input.seed.x + 0.5);
                float cycle = _Flow.x / 0.62 + Hh(index, 4, 0);
                float travel = frac(cycle);
                int turn = (int)floor(cycle);
                float angle = (Hh(index, turn, 0) + 0.1) * 6.283;
                float radius = _Ground.z * lerp(0.4, 0.95, Hh(index, turn, 2));
                float2 origin = _Ground.xy + float2(cos(angle) * radius, 4.0 - sin(angle) * radius * 0.5);

                float progress = pow(max(travel, 0.00001), 2.2);
                float bow = sin(progress * 3.14) * 14.0 * (Hh(index, turn, 3) - 0.5);
                float2 path = _Center.xy - origin;
                float pathLength = max(length(path), 0.001);
                float2 across = float2(path.y, -path.x) / pathLength;
                float2 head = lerp(origin, _Center.xy, progress) + across * bow;
                head.y += sin(saturate(travel * 2.2) * 3.14) * 5.0;
                if (length(head - _Center.xy) < _Center.z - 1.0) return Offscreen(output);

                float width = 1.0 + floor(Hh(index, turn, 6) * 2.4);
                float split = floor(progress * 3.4 + 0.5);
                float2 cell = floor(float2(head.x, -head.y));
                float2 low = float2(cell.x, -cell.y - 1.0);
                float2 corner = input.positionOS.xy * 0.5 + 0.5;

                output.pixel = lerp(float2(-split, -1.0), float2(width + split, 1.0), corner);
                output.color = ScreenColor(origin);
                output.data = float2(split, width);
                output.positionHCS = ScreenClip(low + output.pixel);
                return output;
            }

            // 닫히는 순간의 흰 마름모와 흩어지는 색 입자(+와 점)
            Varyings BurstVert(Attributes input, Varyings output)
            {
                int index = (int)(input.seed.x + 0.5);
                float age = _Flow.x;
                // 보일 때가 아니면 화면 밖에 둔다
                output.positionHCS = float4(2.0, 2.0, 0.0, 1.0);

                if (index >= BURST_PARTICLES)
                {
                    if (age < 0.07)
                    {
                        output.pixel = input.positionOS.xy * 8.0;
                        output.data = float2(-1.0, age < 0.035 ? 7.0 : 4.0);
                        output.positionHCS = ScreenClip(_Center.xy + output.pixel);
                    }
                }
                else
                {
                    float life = 0.35 + 0.55 * Hh(index, 63, 0);
                    if (age <= life)
                    {
                        float angle = Hh(index, 61, 0) * 6.283;
                        float speed = 40.0 + 150.0 * pow(abs(Hh(index, 62, 0)), 1.6);
                        float spread = speed * (1.0 - exp(-5.0 * age));
                        float2 cell = floor(float2(cos(angle) * spread / 2.2, sin(angle) * spread / 2.6 + 60.0 * age * age));
                        float2 low = _Center.xy + float2(cell.x, -cell.y - 1.0);
                        float2 corner = input.positionOS.xy * 0.5 + 0.5;

                        // 끝으로 갈수록 + 모양이 점으로 작아진다
                        uint shape = uint(index) % 3u;
                        float arms = (age / life < 0.55 && shape != 0u) ? (shape == 1u ? 2.0 : 1.0) : 0.0;
                        uint hue = uint(index) % 4u;

                        output.pixel = lerp(float2(-1.0, -1.0), float2(2.0, 2.0), corner);
                        output.color = hue == 0u ? CYAN : (hue == 1u ? RED : WHITE_SOFT);
                        output.data = float2(arms, 0.0);
                        output.positionHCS = ScreenClip(low + output.pixel);
                    }
                }
                return output;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float kind = input.positionOS.z;
                output.kind = kind;
                if (kind == 2.0) return ShardVert(input, output);
                if (kind == 4.0) return BurstVert(input, output);

                float2 center = _Center.xy;
                // 용수철로 늘어나면 최대 1.3배까지 멀어진다
                float extent = ceil(_Center.w * 1.3) + 6.0;

                if (kind == 1.0)
                {
                    center = _Ground.xy;
                    extent = ceil(_Center.z * 0.86) + 2.0;
                }
                else if (kind == 3.0)
                {
                    if (_Effect.y < 0.5) extent = _Center.z + 9.0;
                }

                output.pixel = input.positionOS.xy * extent;
                output.positionHCS = ScreenClip(center + output.pixel);
                return output;
            }

            // 늘어남을 반영한 자리(게임 좌표)
            float2 Squash(float2 local)
            {
                float2 parallel = dot(local, _Squash.xy) * _Squash.xy;
                return parallel / (1.0 + _Squash.z) + (local - parallel) * (1.0 + _Squash.z);
            }

            // y가 아래인 좌표를 게임 좌표로 뒤집어 늘어남을 반영한다
            float2 SquashFlipped(float2 local)
            {
                return Squash(float2(local.x, -local.y));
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

            float4 BodyColor(float2 p)
            {
                float radius = _Center.z;

                // 맨 앞의 검은 구. 잘려 빠진 토막 자리에는 뒤의 구나 배경이 보인다.
                float4 front = CutPiece(p, _FrontCut);
                if (front.z > 0.5 && radius > 0.6)
                {
                    float2 local = SquashFlipped(p - front.xy);
                    float r = length(local);
                    if (r <= radius)
                    {
                        float3 color = 0.0;
                        float depth = radius - r;
                        float light = dot(local / max(r, 0.5), float2(-0.6, 0.8));
                        if (radius > 8.0 && depth < radius * 0.42 && light > 0.55 && depth > 1.5)
                        {
                            float gloss = (light - 0.55) / 0.45 * (1.0 - depth / (radius * 0.42));
                            color = gloss > 0.52 ? GLOSS_BRIGHT : (gloss > 0.2 ? GLOSS_DARK : float3(0.0, 0.0, 0.0));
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
                    if (length(SquashFlipped(q)) > ghost.z + (_GhostCut[i].x + 1.0) * 1.3) continue;

                    float4 piece = CutPiece(q, _GhostCut[i]);
                    if (piece.z < 0.5 || length(SquashFlipped(q - piece.xy)) > ghost.z) continue;

                    float alpha = _GhostColor[i].a * (1.0 - sum.a);
                    sum += float4(_GhostColor[i].rgb * (piece.w * alpha), alpha);
                    if (sum.a >= 0.999) break;
                }
                clip(sum.a - 0.005);
                return sum;
            }

            float4 ShardColor(float2 pixel, float3 base, float2 data)
            {
                float column = floor(pixel.x);
                float split = data.x;
                float width = data.y;
                bool bCenter = column >= 0.0 && column < width;

                if (pixel.y < 0.0)
                {
                    if (width < 2.5 || false == bCenter) discard;
                    return float4(base * DIM_SHARD, 1.0);
                }
                if (split < 0.5)
                {
                    if (false == bCenter) discard;
                    return float4(base, 1.0);
                }
                if (column >= -split && column < width - split) return float4(CYAN, 1.0);
                if (bCenter) return float4(WHITE_SOFT, 1.0);
                if (column < split || column >= width + split) discard;
                return float4(RED, 1.0);
            }

            float4 BurstColor(float2 pixel, float3 color, float2 data)
            {
                float2 cell = floor(pixel);
                if (data.x < 0.0)
                {
                    if (abs(cell.x) + abs(-cell.y - 1.0) > data.y) discard;
                    return float4(1.0, 1.0, 1.0, 1.0);
                }

                bool bDot = cell.x == 0.0 && cell.y == 0.0;
                bool bSide = data.x > 0.5 && abs(cell.x) == 1.0 && cell.y == 0.0;
                bool bTall = data.x > 1.5 && cell.x == 0.0 && abs(cell.y) == 1.0;
                if (false == (bDot || bSide || bTall)) discard;
                return float4(color, 1.0);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                if (input.kind == 2.0) return ShardColor(input.pixel, input.color, input.data);
                if (input.kind == 4.0) return BurstColor(input.pixel, input.color, input.data);

                if (input.kind == 3.0)
                {
                    float distance = length(input.pixel);
                    float amplitude;
                    float alpha;
                    if (_Effect.y > 0.5)
                    {
                        float2 p = float2(input.pixel.x, -input.pixel.y);
                        float edge = length(Squash(input.pixel)) - _Center.z;
                        int count = min((int)_GhostCount, GHOST_CAPACITY);
                        [loop] for (int i = 0; i < count; i++)
                        {
                            edge = min(edge, length(SquashFlipped(p - _Ghost[i].xy)) - _Ghost[i].z);
                        }
                        float band = 1.0 - smoothstep(0.0, 5.0, abs(edge));
                        float wave = sin(0.43 * input.pixel.x + 0.31 * input.pixel.y - _Effect.x * 18.0);
                        amplitude = wave * band * 1.8;
                        alpha = band * 0.7;
                    }
                    else
                    {
                        float ring = 1.0 - smoothstep(0.0, 8.0, abs(distance - _Center.z));
                        alpha = ring * (1.0 - _Effect.x);
                        amplitude = alpha * 2.3;
                    }
                    clip(alpha - 0.022);
                    float2 shift = input.pixel / max(distance, 1.0) * amplitude;
                    float4 shifted = ComputeScreenPos(ScreenClip(_Center.xy + input.pixel + shift));
                    float2 uv = shifted.xy / shifted.w;
                    float3 background = SAMPLE_TEXTURE2D(_CameraSortingLayerTexture, sampler_CameraSortingLayerTexture, saturate(uv)).rgb;
                    return float4(background * alpha, alpha);
                }

                float2 pixel = floor(input.pixel + 0.003) + 0.5;
                if (input.kind == 1.0)
                {
                    // 2:1 타원 그림자
                    float radiusX = _Center.z * 0.86;
                    clip(_Center.z - 1.0);
                    float row = pixel.y / (radiusX * 0.5);
                    float width = floor(radiusX * sqrt(max(0.0, 1.0 - row * row)) + 0.5);
                    clip(width - abs(pixel.x) - 0.001);
                    return float4(0.0, 0.0, 0.0, SHADOW_ALPHA);
                }

                return BodyColor(float2(pixel.x, -pixel.y));
            }
            ENDHLSL
        }
    }
}
