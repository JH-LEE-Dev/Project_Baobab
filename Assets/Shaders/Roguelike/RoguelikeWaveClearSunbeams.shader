Shader "Custom/Roguelike/WaveClearSunbeams"
{
    // [로그라이크] 웨이브 클리어 정리 연출의 하늘 빛(RoguelikeWaveClearSweep이 화면을 덮는 사각형 하나로 그린다).
    //   1) 햇살 줄기: 화면 위쪽에서 비스듬한 빛줄기 몇 가닥이 섬으로 내려온다(위에서부터 차례로 드러난다). 걷힐 때는 체커로 성기게 흩어진다.
    //   2) 맑아짐: 햇살이 걷히는 동안 화면 전체가 한 톤 밝고 맑아졌다가 돌아온다.
    // 바닥에 빛이 닿는 것처럼 아래 색에 곱해 더한다(결과 = 아래 색 x (1 + 빛)). 흰색을 덮지 않으므로 뿌옇게 바래지 않고 색이 살아 있다.
    // 월드 HUD·UI보다 아래 정렬 레이어에 그려 HUD는 밝히지 않는다. 픽셀은 32 PPU 게임 격자 2칸 단위로 정한다.
    Properties
    {
        _View("화면 사각형 (최소 x, 최소 y, 가로, 세로)", Vector) = (0, 0, 20, 11.25)
        _Sun("햇살 (드러난 정도 0~1, 줄기 세기, 맑아짐 세기, 흩어짐 0~1)", Vector) = (0, 0, 0, 0)
        _BeamColor("햇살 색 (rgb, a = 세기)", Vector) = (1, 0.92, 0.72, 0.7)
        _BeamCoreColor("햇살 심 색", Vector) = (1, 0.96, 0.84, 1.1)
        _ToneColor("맑아짐 색", Vector) = (0.85, 0.95, 1, 1)
        _Slant("기울기(아래로 내려갈수록 오른쪽으로 밀리는 비율)", Float) = 0.42
        _BeamSpacing("줄기 무늬 크기(월드)", Float) = 2.4
        _Seed("무늬 시드", Float) = 3.7
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        // 결과 = 대상 x (1 + 출력). 알파(대상)는 그대로 둔다.
        Blend DstColor One, Zero One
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

            CBUFFER_START(UnityPerMaterial)
                float4 _View;
                float4 _Sun;
                float4 _BeamColor;
                float4 _BeamCoreColor;
                float4 _ToneColor;
                float _Slant;
                float _BeamSpacing;
                float _Seed;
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

            float Bayer4(int _x, int _y)
            {
                const float bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
                return (bayer[(_y & 3) * 4 + (_x & 3)] + 0.5) / 16.0;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // 게임 픽셀 2칸 단위로 끊는다(햇살 경계가 계단처럼 또렷하게).
                float2 pixel = floor(IN.positionWS * (PPU * 0.5));
                float2 p = (pixel + 0.5) / (PPU * 0.5);
                int ix = (int)pixel.x;
                int iy = (int)pixel.y;

                float reveal = saturate(_Sun.x);
                float beamStrength = max(0.0, _Sun.y);
                float tone = max(0.0, _Sun.z);
                float scatter = saturate(_Sun.w);

                float3 add = _ToneColor.rgb * (_ToneColor.a * tone);

                if (beamStrength > 0.0)
                {
                    float top = _View.y + _View.w;
                    float down = saturate((top - p.y) / max(0.001, _View.w)); // 0 = 화면 위, 1 = 화면 아래
                    // 위에서부터 드러난다. 드러나는 앞머리는 몇 픽셀 동안 점 밀도로 풀린다.
                    float frontGap = reveal * 1.15 - down;
                    float revealSoft = saturate(frontGap / 0.08);

                    float s = (p.x + (top - p.y) * _Slant) / max(0.1, _BeamSpacing);
                    float n = Noise1D(s + _Seed) * 0.75 + Noise1D(s * 2.7 + _Seed * 3.1 + 5.0) * 0.25;
                    // 아래로 갈수록 줄기가 넓게 퍼지며 옅어진다.
                    float fall = lerp(1.0, 0.45, down);
                    float edge = 0.58 - down * 0.06;
                    float core = 0.72 - down * 0.04;
                    if (n > edge && revealSoft > Bayer4(ix, iy) && (1.0 - scatter) > Bayer4(ix + 2, iy + 1))
                    {
                        bool bCore = n > core;
                        float4 c = bCore ? _BeamCoreColor : _BeamColor;
                        // 가장자리 칸은 체커로 반만 밝혀 계단 경계를 만든다.
                        if (false == bCore && n < edge + 0.03 && 0 != ((ix + iy) & 1)) c = float4(0, 0, 0, 0);
                        add += c.rgb * (c.a * beamStrength * fall);
                    }
                }

                if (add.r + add.g + add.b <= 0.0) discard;
                return half4((half3)add, 0.0h);
            }
            ENDHLSL
        }
    }
}
