// 로그라이크 포자 수류탄에 늘 붙어 있는 빛무리. 수류탄 중심(오브젝트 원점)을 둘러싼 둥근 포자 안개를 월드 픽셀(1/PPU) 격자로 그리고,
// 바깥 띠는 체커로 성기게 끊어 픽셀아트 계단 느낌을 낸다. 반지름은 정수 픽셀 단위로 천천히 숨 쉬듯 늘었다 줄고,
// 그 둘레를 포자 알갱이 몇 개(1픽셀)가 돈다. 색은 HDR 배율을 곱해 블룸이 살짝 번지게 한다(MushroomSpore와 같은 방식).
// 쿼드(정점 색 없음) 하나에 그린다. 위치는 매 프레임 코드가 수류탄 중심으로 옮긴다.
Shader "Custom/Roguelike/RoguelikeSporeBombAura"
{
    Properties
    {
        [HDR] _CoreColor ("안쪽 안개 색", Color) = (0.77, 0.97, 0.74, 1)
        [HDR] _EdgeColor ("바깥 띠 색", Color) = (0.56, 0.85, 0.54, 1)
        [HDR] _MoteColor ("도는 알갱이 색", Color) = (0.96, 1, 0.94, 1)
        _Intensity ("밝기 배수(HDR)", Float) = 1.6
        _MoteIntensity ("알갱이 밝기 배수(HDR)", Float) = 2.4
        _RadiusPixels ("반지름(픽셀)", Float) = 9
        _PulsePixels ("숨쉬기 폭(픽셀)", Float) = 1
        _PulseSpeed ("숨쉬기 속도(초당 바퀴)", Float) = 1.6
        _CoreAlpha ("안쪽 안개 알파", Range(0, 1)) = 0.32
        _MidAlpha ("가운데 띠 알파", Range(0, 1)) = 0.22
        _EdgeAlpha ("바깥 체커 띠 알파", Range(0, 1)) = 0.3
        _MoteCount ("도는 알갱이 수", Range(0, 6)) = 3
        _MoteSpeed ("알갱이 도는 속도(초당 바퀴)", Float) = 0.9
        _MoteFlatten ("알갱이 궤도 세로 비율", Range(0.2, 1)) = 0.7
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
            Name "RoguelikeSporeBombAuraPass"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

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
                half4 _CoreColor;
                half4 _EdgeColor;
                half4 _MoteColor;
                float _Intensity;
                float _MoteIntensity;
                float _RadiusPixels;
                float _PulsePixels;
                float _PulseSpeed;
                float _CoreAlpha;
                float _MidAlpha;
                float _EdgeAlpha;
                float _MoteCount;
                float _MoteSpeed;
                float _MoteFlatten;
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

            half4 frag(Varyings input) : SV_Target
            {
                float ppu = max(_PixelsPerUnit, 1.0);

                // 이 조각이 속한 월드 픽셀 칸(정수)과 중심 칸. 거리는 칸 중심끼리 잰다.
                float2 cell = floor(input.worldPos * ppu);
                float2 origin = TransformObjectToWorld(float3(0, 0, 0)).xy;
                float2 centerCell = floor(origin * ppu);
                float2 delta = cell - centerCell;
                float dist = length(delta);

                // 반지름은 정수 픽셀로 끊어 숨 쉰다(부드럽게 커지면 테두리 칸이 깜빡이지 않고 한 칸씩 늘었다 준다).
                float radius = _RadiusPixels + round(sin(_Time.y * _PulseSpeed * 6.2831853) * _PulsePixels);

                half4 color = half4(0, 0, 0, 0);
                if (dist < radius - 2.0)
                {
                    color = half4(_CoreColor.rgb * _Intensity, _CoreAlpha);
                }
                else if (dist < radius)
                {
                    color = half4(_CoreColor.rgb * _Intensity, _MidAlpha);
                }
                else if (dist < radius + 2.0)
                {
                    // 바깥 띠는 체커 칸만 칠해 성기게 흩어진 포자처럼 보이게 한다.
                    float checker = fmod(abs(cell.x + cell.y), 2.0);
                    if (checker < 0.5) color = half4(_EdgeColor.rgb * _Intensity, _EdgeAlpha);
                }

                // 둘레를 도는 포자 알갱이(1픽셀). 궤도는 세로로 납작한 타원이고 반지름 바깥 띠 위를 지난다.
                int moteCount = (int)round(_MoteCount);
                float orbit = radius + 1.0;
                for (int i = 0; i < 6; i++)
                {
                    if (i >= moteCount) break;
                    float angle = (_Time.y * _MoteSpeed + (float)i / max((float)moteCount, 1.0)) * 6.2831853;
                    float2 motePos = floor(float2(cos(angle), sin(angle) * _MoteFlatten) * orbit + 0.5);
                    if (all(abs(delta - motePos) < 0.5))
                    {
                        color = half4(_MoteColor.rgb * _MoteIntensity, 1.0);
                    }
                }

                clip(color.a - 0.001);
                return color;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
