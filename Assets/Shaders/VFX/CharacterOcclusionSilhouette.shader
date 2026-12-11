// 옵션 "캐릭터 강조 표시 - 실루엣"용(CharacterOcclusionSilhouettePass가 쓴다. 스프라이트에 붙이는 셰이더가 아니다).
// 캐릭터가 물체(나무·바위·건물·차량 등)에 가려진 픽셀에만 한 가지 색을 칠한다.
// 세 패스 모두 캐릭터 둘레 월드 사각형(_QuadRect, _QuadZ) 하나만 그린다(정점 버퍼 없이 정점 번호로 사각형을 만든다).
// 읽는 텍스처는 모두 그리는 대상과 크기가 같아 같은 픽셀 좌표로 바로 읽는다(LOAD, 뒤집힘·필터 없음).
//   0 Clear    : 사각형 안을 (0,0,0,0)으로 지운다(풀에서 받은 텍스처의 옛 내용 제거).
//   1 Mask     : 캐릭터 그림이 있고 그 앞 물체 그림도 있는 칸에 캐릭터 그림의 불투명도를 쓴다. UI가 덮은 칸은 0.
//   2 Composite: 그 값만큼 _SilhouetteColor를 섞어 칠한다(무적 깜빡임으로 캐릭터가 옅으면 실루엣도 같이 옅다).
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
            Name "Mask"
            Blend Off

            HLSLPROGRAM
            #pragma vertex VertQuad
            #pragma fragment Frag

            TEXTURE2D(_CharacterCoverage);
            TEXTURE2D(_OccluderCoverage);
            TEXTURE2D(_UICoverage);

            // 물체 그림의 가장자리 반투명 칸(안티에일리어싱·부드러운 테두리)은 절반 넘게 덮을 때만 가린 것으로 본다.
            #define OCCLUDER_THRESHOLD 0.5
            // 캐릭터 그림이 거의 없는 칸(가장자리 찌꺼기)은 칠하지 않는다.
            #define CHARACTER_THRESHOLD 0.02

            half4 Frag(float4 _pos : SV_POSITION) : SV_Target
            {
                int2 px = int2(_pos.xy);

                float character = LOAD_TEXTURE2D(_CharacterCoverage, px).a;
                if (character < CHARACTER_THRESHOLD) return 0;
                if (LOAD_TEXTURE2D(_OccluderCoverage, px).a < OCCLUDER_THRESHOLD) return 0;

                // UI(월드 UI·메인 카메라 HUD)는 가리는 것으로 보지 않고 그 칸은 건드리지 않는다.
                if (LOAD_TEXTURE2D(_UICoverage, px).a > 0.0001) return 0;
                return saturate(character);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Blend SrcAlpha OneMinusSrcAlpha, Zero One

            HLSLPROGRAM
            #pragma vertex VertQuad
            #pragma fragment Frag

            TEXTURE2D(_OccludedMask);
            half4 _SilhouetteColor;

            half4 Frag(float4 _pos : SV_POSITION) : SV_Target
            {
                half amount = LOAD_TEXTURE2D(_OccludedMask, int2(_pos.xy)).r;
                if (amount <= 0.0) discard;
                return half4(_SilhouetteColor.rgb, amount);
            }
            ENDHLSL
        }
    }
}
