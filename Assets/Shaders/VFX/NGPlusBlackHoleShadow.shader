Shader "Custom/VFX/NGPlusBlackHoleShadow"
{
    // 새 게임+ 블랙홀 바로 아래 땅에 지는 타원 그림자. 32PPU 격자에서 픽셀 중심이 타원 안이면 그림자색으로 칠한다(경계는 한 겹, 디더·번짐 없음).
    // 색·블렌드·스텐실은 다른 그림자(IsometricShadowURP·CharacterShadowURP·NGPlusLumiShadow)와 같다 - 나무·캐릭터 그림자와 겹쳐도 두 번 어두워지지 않는다.
    Properties
    {
        [MainColor] _BaseColor ("Shadow Color", Color) = (0, 0, 0, 0.45)
        // 타원 중심(px) xy, 가로 반지름(px) z. 세로 반지름은 그 절반이다.
        [HideInInspector] _Shadow ("Shadow", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+1" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            Stencil
            {
                Ref 4
                ReadMask 4
                WriteMask 4
                Comp NotEqual
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define PPU 32.0
            // 화면 픽셀과 그림 픽셀의 경계가 겹치는 배율에서 반올림이 흔들리지 않게 살짝 비켜 읽는다(NGPlusBlackHoleDust와 같다)
            #define PIXEL_BIAS (1.0 / 300.0)

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _Shadow;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION; // 모서리 xy(±1)
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 world : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float2 extentPx = _Shadow.z * float2(1.0, 0.5) + 2.0;
                o.world = (_Shadow.xy + input.positionOS.xy * extentPx) / PPU;
                o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 px = floor(input.world * PPU + PIXEL_BIAS) + 0.5;
                clip(_Shadow.z - length((px - _Shadow.xy) * float2(1.0, 2.0)));
                return _BaseColor;
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
