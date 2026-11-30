Shader "Custom/Roguelike/WaveClearSweep"
{
    // [로그라이크] 웨이브 클리어 정리 연출의 바닥 빛(RoguelikeWaveClearSweep이 섬 전체를 덮는 사각형 하나로 그린다).
    //   1) 빛 고리: 캐릭터 발밑에서 바닥 평면(등각, 세로 2배)을 따라 퍼지는 고리. 섬(육지 칸) 위에만 그린다.
    //   2) 물가 빛: 고리가 섬 끝까지 퍼지면 섬 둘레 물가 전체가 하얗게 빛났다가 색이 한 단계씩 식는다. 물(바다·용암) 칸 위에만 그린다.
    //   3) 바다 물결: 물가에서 바다 쪽으로 빛 물결이 퍼진다(뒤따르는 잔상 물결 하나).
    // 구성은 충격파와 같다: 앞 가장자리 빛나는 마루(HDR, 블룸에 번짐) -> 흰 덩어리 -> 식는 색 띠 -> 체커 도트로 흩어지는 꼬리.
    // 픽셀은 32 PPU 게임 격자 단위로 정한다. 빛처럼 더한다(흰색을 덮으면 어두운 티어에서 뿌옇게 보인다).
    // 육지·물 구분과 물가까지의 거리는 칸 단위 지도(_FieldTex: r = 육지 1, g = 물가까지 바닥 평면 거리)로 받는다.
    Properties
    {
        [NoScaleOffset] _FieldTex("Field (r 육지, g 물가 거리)", 2D) = "black" {}
        _FieldMap("칸 지도 (최소 a, 최소 b, 1/가로, 1/세로)", Vector) = (0, 0, 1, 1)
        _CellOrigin("칸 (0,0) 중심 월드(xy)", Vector) = (0, 0, 0, 0)
        _CellInv("월드 -> 칸 좌표 행렬 (m00, m01, m10, m11)", Vector) = (1, 2, -1, 2)

        _Ring("고리 (중심 x, 중심 y, 반지름(바닥 평면), 식는 정도)", Vector) = (0, 0, 0, 0)
        _Shore("물가 (빛 세기, 물결 거리, 물결 세기, 0)", Vector) = (0, 0, 0, 0)
        _Echo("잔상 물결 (거리, 세기, 0, 0)", Vector) = (0, 0, 0, 0)

        _RingWhite("고리 흰색 (rgb, a = 세기)", Vector) = (1, 1, 1, 1)
        _RingLight("고리 밝은 띠", Vector) = (1, 0.95, 0.8, 0.6)
        _RingMid("고리 중간 띠", Vector) = (1, 0.86, 0.58, 0.34)
        _RingDark("고리 어두운 띠", Vector) = (0.92, 0.72, 0.44, 0.2)
        _ShoreWhite("물가 흰색", Vector) = (1, 1, 1, 1)
        _ShoreLight("물가 밝은 띠", Vector) = (0.82, 0.96, 1, 0.6)
        _ShoreMid("물가 중간 띠", Vector) = (0.56, 0.86, 1, 0.36)
        _ShoreDark("물가 어두운 띠", Vector) = (0.38, 0.64, 0.92, 0.22)

        _GlowMin("Glow Min (HDR 발광 배율, 세기 0)", Float) = 0.8
        _GlowMax("Glow Max (HDR 발광 배율, 세기 1)", Float) = 2.2
        _RingRimPx("고리 마루 두께(게임 픽셀)", Float) = 3
        _RingThickPx("고리 전체 두께(게임 픽셀)", Float) = 30
        _ShoreWidth("물가 빛 폭(바닥 평면)", Float) = 0.75
        _RippleWidth("물결 폭(바닥 평면)", Float) = 0.7
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        // 색은 더하고 알파(대상)는 그대로 둔다.
        Blend One One, Zero One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 positionWS  : TEXCOORD0;
            };

            TEXTURE2D(_FieldTex);
            SAMPLER(sampler_FieldTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _FieldMap;
                float4 _CellOrigin;
                float4 _CellInv;
                float4 _Ring;
                float4 _Shore;
                float4 _Echo;
                float4 _RingWhite;
                float4 _RingLight;
                float4 _RingMid;
                float4 _RingDark;
                float4 _ShoreWhite;
                float4 _ShoreLight;
                float4 _ShoreMid;
                float4 _ShoreDark;
                float _GlowMin;
                float _GlowMax;
                float _RingRimPx;
                float _RingThickPx;
                float _ShoreWidth;
                float _RippleWidth;
            CBUFFER_END

            static const float PPU = 32.0;

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(positionWS);
                OUT.positionWS = positionWS.xy;
                return OUT;
            }

            float Hash1(float _x)
            {
                return frac(sin(_x * 127.1) * 43758.5453);
            }

            float Noise1D(float _x)
            {
                float i = floor(_x);
                float f = frac(_x);
                float u = f * f * (3.0 - 2.0 * f);
                return lerp(Hash1(i), Hash1(i + 1.0), u);
            }

            // 색 a = 세기. 세기에 따라 HDR 발광 배율을 건다(흰 마루는 블룸에 번진다).
            half4 Output(float4 _color, float _scale)
            {
                float glow = lerp(_GlowMin, _GlowMax, saturate(_color.a));
                return half4((half3)(_color.rgb * _color.a * glow * _scale), 0.0h);
            }

            // 단계 값(b)으로 색 띠를 고른다. b가 클수록 뜨겁다(흰색). 낮은 단계는 체커로 흩어진다.
            half4 Stepped(float _b, bool _bChecker, bool _bSparse, float4 _white, float4 _light, float4 _mid, float4 _dark)
            {
                if (_b > 0.78) return Output(_white, 1.0);
                if (_b > 0.55) return Output(_light, 1.0);
                if (_b > 0.32) return Output(_mid, 1.0);
                if (_b > 0.14) return Output(_dark, 1.0);
                if (_b > -0.06 && _bChecker && false == _bSparse) return Output(_dark, 1.0);
                return half4(0.0h, 0.0h, 0.0h, 0.0h);
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 pixel = floor(IN.positionWS * PPU);
                float2 p = (pixel + 0.5) / PPU;
                int ix = (int)pixel.x;
                int iy = (int)pixel.y;
                bool bChecker = 0 == ((ix + iy) & 1);
                bool bSparse = 0 != ((ix >> 1) & 1) || 0 != ((iy >> 1) & 1);

                // 월드 -> 칸 좌표(칸 중심이 정수). 육지 여부는 이 픽셀이 속한 칸의 값, 물가 거리는 칸 중심 사이를 이어 부드럽게 읽는다.
                float2 d = p - _CellOrigin.xy;
                float2 ab = float2(dot(_CellInv.xy, d), dot(_CellInv.zw, d));
                float2 cellUv = (floor(ab + 0.5) - _FieldMap.xy + 0.5) * _FieldMap.zw;
                if (any(cellUv < 0.0) || any(cellUv > 1.0)) discard;
                float bLand = SAMPLE_TEXTURE2D_LOD(_FieldTex, sampler_FieldTex, cellUv, 0).r;
                float2 smoothUv = (ab - _FieldMap.xy + 0.5) * _FieldMap.zw;
                float shoreDist = SAMPLE_TEXTURE2D_LOD(_FieldTex, sampler_FieldTex, smoothUv, 0).g;

                if (bLand > 0.5)
                {
                    // 1) 빛 고리(육지)
                    float radius = _Ring.z;
                    if (radius <= 0.0) discard;
                    float2 rd = p - _Ring.xy;
                    float dist = length(float2(rd.x, rd.y * 2.0));
                    float ang = atan2(rd.y * 2.0, rd.x);
                    // 앞 가장자리가 완벽한 원이 아니라 몇 픽셀씩 일렁이게 한다.
                    float wobble = (Noise1D(ang * 6.0 + radius * 1.7) * 0.7 + Noise1D(ang * 15.0 - radius * 2.3 + 11.0) * 0.3) * 2.0 - 1.0;
                    float behindPx = (radius - dist) * PPU + wobble * 2.0;
                    if (behindPx < 0.0) discard;

                    float cool = saturate(_Ring.w);
                    float thick = max(4.0, _RingThickPx * (1.0 - cool * 0.55));
                    if (behindPx < _RingRimPx * (1.0 - cool * 0.6) && cool < 0.7) return Output(_RingWhite, 1.0);
                    float across = 1.0 - behindPx / thick; // 1 = 앞, 0 = 뒤 끝
                    float b = across - cool * 0.9;
                    if (across < 0.0)
                    {
                        // 고리 뒤 꼬리: 체커 도트가 성기게 흩어지며 끝난다.
                        if (behindPx < thick * 1.35 && bChecker && false == bSparse && cool < 0.6) return Output(_RingDark, 1.0);
                        discard;
                    }
                    half4 c = Stepped(b, bChecker, bSparse, _RingWhite, _RingLight, _RingMid, _RingDark);
                    if (c.r + c.g + c.b <= 0.0h) discard;
                    return c;
                }

                // 2) 물가 빛(물)
                float shoreFlash = _Shore.x;
                half4 result = half4(0.0h, 0.0h, 0.0h, 0.0h);
                if (shoreFlash > 0.0)
                {
                    float width = max(0.05, _ShoreWidth);
                    float b = shoreFlash * 1.25 - shoreDist / width;
                    if (shoreDist * PPU < 1.5 && shoreFlash > 0.45) return Output(_ShoreWhite, 1.0);
                    result = Stepped(b, bChecker, bSparse, _ShoreWhite, _ShoreLight, _ShoreMid, _ShoreDark);
                    if (result.r + result.g + result.b > 0.0h) return result;
                }

                // 3) 바다 물결(앞 물결, 뒤따르는 잔상 물결)
                float rippleWidth = max(0.05, _RippleWidth);
                float behind = _Shore.y - shoreDist;
                float strength = _Shore.z;
                if (strength > 0.0 && behind >= 0.0 && behind < rippleWidth * 1.4)
                {
                    if (behind * PPU < 1.5 && strength > 0.5) return Output(_ShoreWhite, 1.0);
                    float across = 1.0 - behind / rippleWidth;
                    if (across < 0.0)
                    {
                        if (bChecker && false == bSparse && strength > 0.3) return Output(_ShoreDark, 1.0);
                    }
                    else
                    {
                        result = Stepped(across * 0.55 + strength * 0.55 - 0.15, bChecker, bSparse, _ShoreWhite, _ShoreLight, _ShoreMid, _ShoreDark);
                        if (result.r + result.g + result.b > 0.0h) return result;
                    }
                }

                float echoBehind = _Echo.x - shoreDist;
                float echoStrength = _Echo.y;
                if (echoStrength > 0.0 && echoBehind >= 0.0 && echoBehind < rippleWidth * 0.7)
                {
                    float across = 1.0 - echoBehind / (rippleWidth * 0.7);
                    result = Stepped(across * 0.45 + echoStrength * 0.45 - 0.2, bChecker, bSparse, _ShoreWhite, _ShoreLight, _ShoreMid, _ShoreDark);
                    if (result.r + result.g + result.b > 0.0h) return result;
                }

                discard;
                return result;
            }
            ENDHLSL
        }
    }
}
