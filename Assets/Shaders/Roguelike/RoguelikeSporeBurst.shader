// 로그라이크 포자 수류탄이 터질 때 본편 포자 대폭발 위에 덧그리는 강화 연출. 빛무리(RoguelikeSporeBombAura)와 같은 방식으로
// 월드 픽셀(1/PPU) 격자에 계단식 띠 · 체커 가장자리를 그리고, 색에 HDR 배율을 곱해 블룸이 번지게 한다.
// 쿼드(정점 색 없음) 하나에 그리며, 진행도(_Progress 0~1)는 코드가 매 프레임 속성 블록으로 넘긴다.
// 본편 연막이 범위 안쪽을 거의 덮으므로, 연막 밖으로 뻗어 나가는 모양으로 그린다.
//   _Shape 0 공중 섬광: 흰 핵이 순간 터졌다가 흰 → 밝은 색 → 기본 색 띠로 계단식으로 줄고, 대각선 X자 광선 네 줄이
//                      연막 바깥까지(_SpikePixels) 뻗었다 줄어든다. 광선 끝쪽은 체커로 끊긴다.
//   _Shape 1 바닥 충격파: 땅 타원(세로 _Squash) 얇은 고리 하나가 _StartShare에서 1배(_MaxRadiusPixels)까지 퍼진다. 앞쪽 밝은 띠 뒤로
//                      체커 꼬리가 끌리며 가늘어지고, 끝으로 갈수록 4x4 바이어 디더로 칸 단위로 흩어진다.
//   _Shape 2 연막 위 반짝임: 연막 타원 안에서 십자 별과 터지는 포자 고리가 시간차로 번갈아 반짝인다(_Count개, 자리는 _Seed).
Shader "Custom/Roguelike/RoguelikeSporeBurst"
{
    Properties
    {
        [HDR] _HotColor ("핵 색", Color) = (1, 1, 1, 1)
        [HDR] _LightColor ("밝은 색", Color) = (0.96, 1, 0.94, 1)
        [HDR] _BaseColor ("기본 색", Color) = (0.77, 0.97, 0.74, 1)
        [HDR] _DeepColor ("짙은 색(연막 위 반짝임 팔 끝 · 터지는 고리)", Color) = (0.56, 0.85, 0.54, 1)
        _Shape ("모양(0 공중 섬광, 1 바닥 충격파, 2 연막 위 반짝임)", Float) = 0
        _Count ("연막 위 반짝임 수(최대 24)", Range(0, 24)) = 16
        _Seed ("연막 위 반짝임 자리 시드", Float) = 0
        _Progress ("진행도(0~1)", Range(0, 1)) = 0
        _MaxRadiusPixels ("섬광 핵 / 충격파 최종 반지름(픽셀)", Float) = 14
        _SpikePixels ("X자 광선 최대 길이(픽셀)", Float) = 60
        _StartShare ("충격파 시작 반지름 비율", Range(0, 1)) = 0.45
        _Intensity ("밝기 배수(HDR)", Float) = 1.3
        _HotIntensity ("핵 밝기 배수(HDR)", Float) = 2.6
        _Squash ("바닥 타원 세로 비율", Range(0.2, 1)) = 0.5
        _PixelsPerUnit ("월드 픽셀 수(PPU)", Float) = 32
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
        ZTest Always
        Cull Off

        Pass
        {
            Name "RoguelikeSporeBurstPass"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 worldPos : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _HotColor;
                half4 _LightColor;
                half4 _BaseColor;
                half4 _DeepColor;
                float _Shape;
                float _Count;
                float _Seed;
                float _Progress;
                float _MaxRadiusPixels;
                float _SpikePixels;
                float _StartShare;
                float _Intensity;
                float _HotIntensity;
                float _Squash;
                float _PixelsPerUnit;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(positionWS);
                output.worldPos = positionWS.xy;
                return output;
            }

            float EaseOutCubic(float x)
            {
                float k = 1.0 - saturate(x);
                return 1.0 - k * k * k;
            }

            bool Checker(float2 cell)
            {
                return fmod(abs(cell.x + cell.y), 2.0) < 0.5;
            }

            // 4x4 바이어 문턱(0~1). 칸 좌표로 고정돼 사라질 때 칸이 깜빡이지 않고 정해진 순서로 하나씩 빠진다.
            // 2x2 바이어 [0 2; 3 1] = 2 x (x xor y) + y 를 두 단계 겹친다(4 x 아래 비트 + 위 비트).
            float Bayer4(float2 cell)
            {
                float2 p = fmod(abs(cell), 4.0);
                float2 lo = fmod(p, 2.0);
                float2 hi = floor(p * 0.5);
                float low = 2.0 * abs(lo.x - lo.y) + lo.y;
                float high = 2.0 * abs(hi.x - hi.y) + hi.y;
                return (4.0 * low + high + 0.5) / 16.0;
            }

            half4 Flash(float2 delta, float2 cell, float p)
            {
                float maxR = max(_MaxRadiusPixels, 2.0);
                float dist = length(delta);
                half4 color = half4(0, 0, 0, 0);

                // X자 광선: 처음 15% 동안 끝까지 뻗고, 뒤로 갈수록 몸통(가운데 쪽)부터 빠지며 끝만 남아 날아가듯 사라진다.
                // 1픽셀 대각선, 앞쪽 40%는 체커로 끊긴다. 몸통은 흰색, 끝은 밝은 색.
                float ax = abs(delta.x);
                float ay = abs(delta.y);
                if (abs(ax - ay) < 0.5 && ax > 0.5)
                {
                    float spike = max(_SpikePixels, maxR);
                    float head = floor(spike * 0.7071 * EaseOutCubic(p / 0.15) + 0.5);
                    float tail = floor(spike * 0.7071 * smoothstep(0.1, 0.75, p) + 0.5);
                    if (ax <= head && ax >= tail)
                    {
                        float along = ax / max(head, 1.0);
                        bool bTip = along > 0.6;
                        if (false == bTip || fmod(ax, 2.0) < 0.5)
                        {
                            half3 rgb = bTip ? _LightColor.rgb * _Intensity * 1.6 : _HotColor.rgb * _HotIntensity;
                            color = half4(rgb, 1.0);
                        }
                    }
                }

                // 핵: 처음 12% 동안 최대 반지름까지 터지듯 커지고, 30%부터 줄어든다. 반지름은 정수 픽셀로 끊는다.
                float r = floor(maxR * EaseOutCubic(p / 0.12) * (1.0 - smoothstep(0.3, 0.9, p)) + 0.5);
                if (r >= 1.0 && dist < r)
                {
                    // 띠: 흰 핵(진행 60%까지) → 밝은 색 → 기본 색 체커 가장자리. 줄어들수록 흰 핵이 먼저 빠진다.
                    float hotR = p < 0.6 ? floor(r * (0.6 - 0.4 * saturate(p / 0.6)) + 0.5) : -1.0;
                    if (dist < hotR) color = half4(_HotColor.rgb * _HotIntensity, 1.0);
                    else if (dist < r - 2.0) color = half4(_LightColor.rgb * _Intensity * 1.5, 0.95);
                    else if (p < 0.3 || Checker(cell)) color = half4(_BaseColor.rgb * _Intensity * 1.3, 0.9);
                }

                return color;
            }

            // 땅 타원 고리 하나. _r 반지름 앞쪽(바깥) _front픽셀은 꽉 찬 밝은 띠, 그 안쪽 _wake픽셀은 체커 꼬리.
            half4 Ring(float dist, float2 cell, float _r, float _front, float _wake, half3 _frontColor, half3 _wakeColor, float _alpha)
            {
                float d = _r - dist;
                if (d < 0.0 || d >= _front + _wake) return half4(0, 0, 0, 0);
                if (d < _front) return half4(_frontColor, _alpha);
                if (Checker(cell)) return half4(_wakeColor, _alpha * 0.8);
                return half4(0, 0, 0, 0);
            }

            half4 Shock(float2 delta, float2 cell, float p)
            {
                float maxR = max(_MaxRadiusPixels, 4.0);
                // 땅 타원 거리(가로 반지름 기준 픽셀).
                float dist = length(float2(delta.x, delta.y / max(_Squash, 0.05)));
                float start = saturate(_StartShare);

                // 35%부터 바이어 문턱을 넘는 칸이 차례로 빠지며 사라진다(1/16 단계).
                float fade = floor(smoothstep(0.35, 1.0, p) * 16.0) / 16.0;
                if (Bayer4(cell) < fade) return half4(0, 0, 0, 0);

                // 얇은 고리 하나: 앞 띠 1픽셀(밝은 색, HDR 없이) + 체커 꼬리 1픽셀(기본 색), 반투명으로 은은하게만 지나간다.
                float r = floor(maxR * lerp(start, 1.0, EaseOutCubic(p / 0.8)) + 0.5);
                return Ring(dist, cell, r, 1.0, 1.0, _LightColor.rgb, _BaseColor.rgb, 0.5);
            }

            float Hash(float2 v)
            {
                return frac(sin(dot(v, float2(12.9898, 78.233))) * 43758.5453);
            }

            // 십자 별 한 칸의 부분: 0 없음, 1 가운데 흰 덩어리(core 0이면 1칸, 1이면 마름모 5칸), 2 팔(길이 arm), 3 대각선 점(diagonal칸까지).
            int StarPart(float2 ad, float arm, float core, float diagonal)
            {
                if (ad.x <= core && ad.y <= core && ad.x + ad.y <= max(core, 0.5)) return 1;
                if ((ad.x < 0.5 && ad.y <= arm) || (ad.y < 0.5 && ad.x <= arm)) return 2;
                if (abs(ad.x - ad.y) < 0.5 && ad.x > 0.5 && ad.x <= diagonal) return 3;
                return 0;
            }

            // 연막 위 반짝임: 연막 타원(가로 _MaxRadiusPixels, 세로 x _Squash) 안 무작위 자리에서 _Count개가 시간차로 겹치며 반짝인다.
            //   짝수 번째: 십자 별(가운데 흰 HDR → 팔 1 → 3 → 2 → 1픽셀, 네 개 중 하나는 큰 별 2 → 5 → 3 → 1픽셀, 큰 단계에서 대각선 점), 팔 안쪽은 밝은 색, 바깥은 짙은 색.
            //   홀수 번째: 터지는 포자 고리(가운데 흰 점 → 반지름 1 → 4픽셀로 커지는 밝은 1픽셀 고리, 마지막 단계는 체커).
            // 흰 연막 위에서도 모양이 읽히게 별 · 고리 둘레에 단계의 짙은 색을 어둡게 한 1픽셀 테두리를 두른다.
            half4 Sparkles(float2 delta, float2 cell, float p)
            {
                float rx = max(_MaxRadiusPixels, 4.0);
                float ry = rx * _Squash;
                int count = (int)round(_Count);
                half4 color = half4(0, 0, 0, 0);
                for (int i = 0; i < 24; i++)
                {
                    if (i >= count) break;
                    float fi = (float)i;
                    float h0 = Hash(float2(fi, _Seed));
                    float h1 = Hash(float2(fi + 31.7, _Seed * 1.37 + 5.1));
                    float h2 = Hash(float2(fi * 3.3 + 7.9, _Seed + 11.3));
                    // 시작 시점을 고르게 흩되(i 순서) 조금씩 흔든다. 반짝임 하나는 진행도 0.3 동안(여럿이 겹쳐 반짝인다).
                    float startAt = (fi + h2 * 0.8) / max((float)count, 1.0) * 0.65;
                    float age = (p - startAt) / 0.3;
                    if (age < 0.0 || age >= 1.0) continue;

                    float angle = h0 * 6.2831853;
                    float reach = sqrt(h1);
                    float2 center = floor(float2(cos(angle) * rx, sin(angle) * ry) * reach + 0.5);
                    float2 d = delta - center;
                    float2 ad = abs(d);
                    int stage = (int)floor(age * 4.0);

                    half4 outline = half4(_DeepColor.rgb * 0.62, 0.9);
                    if (0 == (i & 1))
                    {
                        // 네 개 중 하나는 큰 별(팔 2 → 5 → 3 → 1, 가운데 마름모 흰 덩어리), 나머지는 작은 별(팔 1 → 3 → 2 → 1).
                        bool bBig = 0 == (i & 3);
                        float arm = bBig
                            ? (0 == stage ? 2.0 : (1 == stage ? 5.0 : (2 == stage ? 3.0 : 1.0)))
                            : (0 == stage ? 1.0 : (1 == stage ? 3.0 : (2 == stage ? 2.0 : 1.0)));
                        float core = bBig && stage < 2 ? 1.0 : 0.0;
                        float diagonal = 1 == stage ? (bBig ? 2.0 : 1.0) : 0.0;
                        int part = StarPart(ad, arm, core, diagonal);
                        if (1 == part) color = half4(_HotColor.rgb * _HotIntensity, 1.0);
                        else if (2 == part) color = max(ad.x, ad.y) < arm * 0.5 + 0.5 ? half4(_LightColor.rgb * _Intensity * 1.4, 1.0) : half4(_DeepColor.rgb * _Intensity, 1.0);
                        else if (3 == part) color = half4(_LightColor.rgb * _Intensity * 1.2, 1.0);
                        // 흰 연막 위에서도 모양이 읽히게 별 둘레(상하좌우 이웃) 1픽셀을 짙은 색으로 두른다.
                        else if (0 != StarPart(abs(d + float2(1, 0)), arm, core, diagonal) || 0 != StarPart(abs(d - float2(1, 0)), arm, core, diagonal)
                            || 0 != StarPart(abs(d + float2(0, 1)), arm, core, diagonal) || 0 != StarPart(abs(d - float2(0, 1)), arm, core, diagonal))
                        {
                            if (color.a < 0.001) color = outline;
                        }
                    }
                    else
                    {
                        // 고리는 밝은 1픽셀 고리 바깥에 짙은 1픽셀 테두리를 붙인다(마지막 단계는 체커로 흩어진다).
                        float rr = (float)stage + 1.0;
                        float dist = length(d);
                        if (0 == stage && dist < 0.5) color = half4(_HotColor.rgb * _HotIntensity, 1.0);
                        else if (0 == stage && dist < 1.5) { if (color.a < 0.001) color = outline; }
                        else if (stage > 0 && (stage < 3 || Checker(cell)))
                        {
                            if (abs(dist - rr) < 0.5) color = half4(_LightColor.rgb * _Intensity * 1.2, 1.0);
                            else if (abs(dist - rr - 1.0) < 0.5 && color.a < 0.001) color = outline;
                        }
                    }
                }
                return color;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float ppu = max(_PixelsPerUnit, 1.0);

                // 이 조각이 속한 월드 픽셀 칸(정수)과 중심 칸. 거리는 칸 중심끼리 잰다.
                float2 cell = floor(input.worldPos * ppu);
                float2 origin = TransformObjectToWorld(float3(0, 0, 0)).xy;
                float2 centerCell = floor(origin * ppu);
                float2 delta = cell - centerCell;
                float p = saturate(_Progress);

                half4 color = _Shape < 0.5 ? Flash(delta, cell, p) : (_Shape < 1.5 ? Shock(delta, cell, p) : Sparkles(delta, cell, p));
                clip(color.a - 0.001);
                return color;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
