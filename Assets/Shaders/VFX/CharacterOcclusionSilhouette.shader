// 옵션 "캐릭터 강조 표시 - 실루엣"용(CharacterOcclusionSilhouettePass가 쓴다. 스프라이트에 붙이는 셰이더가 아니다).
// 캐릭터가 무언가에 가려진 픽셀에만 한 가지 색을 칠한다.
// 세 패스 모두 캐릭터 둘레 월드 사각형(_QuadRect, _QuadZ) 하나만 그린다(정점 버퍼 없이 정점 번호로 사각형을 만든다).
// 읽는 텍스처는 모두 그리는 대상과 크기가 같아 같은 픽셀 좌표로 바로 읽는다(LOAD, 뒤집힘·필터 없음).
//   0 Clear    : 사각형 안을 (0,0,0,0)으로 지운다(풀에서 받은 텍스처의 옛 내용 제거).
//   1 Compare  : 최종 화면 색이 "아무것도 안 가렸을 때의 캐릭터 색"과 다르면 1. 캐릭터가 불투명하지 않은 칸·UI가 덮은 칸은 0.
//   2 Composite: 비교 결과가 1인 칸만 _SilhouetteColor로 칠한다.
Shader "Hidden/LumberBoy/CharacterOcclusionSilhouette"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        float4 _QuadRect; // 월드 xy 최소(xy), 최대(zw)
        float _QuadZ;

        // 정점 6개 = 삼각형 2개(0,1,2 / 2,1,3 모서리)
        float4 VertQuad(uint _id : SV_VertexID) : SV_POSITION
        {
            uint corner = (_id < 3u) ? _id : ((_id == 3u) ? 2u : ((_id == 4u) ? 1u : 3u));
            float2 p = float2((corner & 1u) ? _QuadRect.z : _QuadRect.x, (corner & 2u) ? _QuadRect.w : _QuadRect.y);
            return TransformWorldToHClip(float3(p, _QuadZ));
        }
        ENDHLSL

        Pass
        {
            Name "Clear"
            Blend Off

            HLSLPROGRAM
            #pragma vertex VertQuad
            #pragma fragment Frag

            half4 Frag(float4 _pos : SV_POSITION) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Compare"
            Blend Off

            HLSLPROGRAM
            #pragma vertex VertQuad
            #pragma fragment Frag

            TEXTURE2D(_SceneColor);
            TEXTURE2D(_ExpectedA);
            TEXTURE2D(_ExpectedB);
            TEXTURE2D(_UICoverage);

            // 화면 버퍼(HDR R11G11B10: 가수 5~6비트, 상대 오차 약 1.6%)와 기대 색 버퍼(half)의 양자화 차이보다 넉넉히 잡고,
            // 옅게 섞이는 이펙트(채널 차이 0.02 + 5% 이하, 예: 알파 2% 연기)는 가렸다고 보지 않는다.
            #define RELATIVE_TOLERANCE 0.05
            #define ABSOLUTE_TOLERANCE 0.02

            bool Matches(float3 _actual, float3 _expected)
            {
                float3 tolerance = RELATIVE_TOLERANCE * max(_actual, _expected) + ABSOLUTE_TOLERANCE;
                return all(abs(_actual - _expected) <= tolerance);
            }

            half4 Frag(float4 _pos : SV_POSITION) : SV_Target
            {
                int2 px = int2(_pos.xy);

                // 캐릭터가 없는 칸, 반투명한 칸(무적 깜빡임)은 뒤 배경을 알 수 없으므로 판단하지 않는다.
                float4 expectedA = LOAD_TEXTURE2D(_ExpectedA, px);
                if (expectedA.a < 0.996) return 0;

                // UI(월드 UI·메인 카메라 HUD)는 가리는 것으로 보지 않고 그 칸은 건드리지 않는다.
                if (LOAD_TEXTURE2D(_UICoverage, px).a > 0.0001) return 0;

                float3 scene = LOAD_TEXTURE2D(_SceneColor, px).rgb;
                // 같은 정렬 값인 조각(몸통·얼굴 등)은 엔진이 앞뒤를 정하지 않으므로 두 순서 중 하나와 같으면 보이는 칸이다.
                if (Matches(scene, expectedA.rgb)) return 0;
                if (Matches(scene, LOAD_TEXTURE2D(_ExpectedB, px).rgb)) return 0;
                return 1;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Blend Off

            HLSLPROGRAM
            #pragma vertex VertQuad
            #pragma fragment Frag

            TEXTURE2D(_OccludedMask);
            half4 _SilhouetteColor;

            half4 Frag(float4 _pos : SV_POSITION) : SV_Target
            {
                if (LOAD_TEXTURE2D(_OccludedMask, int2(_pos.xy)).r < 0.5) discard;
                return _SilhouetteColor;
            }
            ENDHLSL
        }
    }
}
