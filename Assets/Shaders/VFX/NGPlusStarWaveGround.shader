Shader "Custom/VFX/NGPlusStarWaveGround"
{
    // 엔딩 오솔길 전환 물결(예전 새 게임+ 별빛 물결 유성우와 같이 쓰던 것) - 땅이 숲의 숨결(GroundForestBreathLit)을 직접 그리지 않는 스테이지(1·2·4)에서
    // 바닥 타일 위에 겹쳐, 물결을 따라 땅이 달빛으로 옅게 물들고 이슬 반짝임이 흩뿌려지게 한다.
    // 달빛·반짝임 식은 GroundForestBreathLit(TileRowStripMerged _TILESTRIP_FORESTBREATH)의 숨결 부분과 같고, 밤빛 가라앉힘(아래)만 더했다:
    //   result = lerp(바닥색, 밤빛, 세기 x _MoonShade) + 달빛 * 세기  →  반짝임 점은 lerp(result, 반짝임 색, g)
    // 겹쳐 그리기라 바닥색 대신 프리멀티플라이 합성(Blend One OneMinusSrcAlpha)으로 같은 결과를 낸다.
    // 물결 전역값(_ForestBreathA~F)은 StageForestBreath가 넘겨받아 쓴다(엔딩 전환 물결 - EndingStageAmbience). 물결이 없으면 아무것도 그리지 않는다.
    // 쿼드: MeshRenderer 사각형(월드 좌표). 화면 픽셀은 월드 32 PPU 텍셀 한가운데로 모아 계산한다.
    // 밝은 땅(풀빛너른숲 등)에서는 달빛을 더하기만 하면 거의 보이지 않아, 물결 세기만큼 땅을 푸른 밤빛으로 살짝 가라앉힌 뒤 달빛을 얹는다
    // (_MoonShade = 가장 진한 곳에서 바닥색이 줄어드는 몫, _MoonShadeColor = 그 자리에 들어가는 밤빛).
    Properties
    {
        _MoonShade ("Moon Shade", Range(0, 1)) = 0.3
        _MoonShadeColor ("Moon Shade Color", Color) = (0.08, 0.14, 0.32, 1)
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

        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../Include/StageAmbienceCommon.hlsl"
        #include "../Include/ForestBreath.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half _MoonShade;
            half4 _MoonShadeColor;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
        };

        struct Varyings
        {
            float4 positionHCS : SV_POSITION;
            float2 worldPos : TEXCOORD0;
        };

        Varyings vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            o.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
            o.worldPos = TransformObjectToWorld(input.positionOS.xyz).xy;
            return o;
        }

        half4 frag(Varyings input) : SV_Target
        {
            if (false == IsForestBreathActive())
            {
                return half4(0.0h, 0.0h, 0.0h, 0.0h);
            }

            float ppu = StageAmbiencePixelsPerUnit();
            if (ppu < 2.0)
            {
                ppu = 32.0;
            }
            float2 texelId = floor(input.worldPos * ppu);
            float2 centerWS = (texelId + 0.5) / ppu;

            // 땅이 물결을 따라 밤빛으로 살짝 가라앉고(알파만큼 바닥색이 줄고 밤빛이 들어간다) 그 위에 달빛이 옅게 더해진다.
            half breath = (half)SampleForestBreath(centerWS);
            half shade = saturate(breath) * _MoonShade;
            half3 add = (half3)(_ForestBreathColor.rgb * (breath * _ForestBreathE.z)) + _MoonShadeColor.rgb * shade;
            half4 result = half4(add, shade);

            // 물결 앞머리를 따라 이슬 반짝임(점은 반짝임 색으로 덮는다)
            if (_ForestBreathE.w > 0.0)
            {
                float2 glint = ForestBreathGlint(texelId, max(floor(_ForestBreathF.x), 4.0), ppu, _ForestBreathE.w, _ForestBreathF.y, 5.3);
                if (glint.x > 0.0)
                {
                    half g = (half)glint.x;
                    half3 c = (half3)(_ForestBreathColor.rgb * lerp(1.0, _ForestBreathF.z, glint.x));
                    result = half4(add * (1.0h - g) + c * g, g + shade * (1.0h - g));
                }
                else if (glint.y > 0.0)
                {
                    half g = (half)(glint.y * glint.y * 0.35);
                    result = half4(add * (1.0h - g) + (half3)_ForestBreathColor.rgb * g, g + shade * (1.0h - g));
                }
            }

            return result;
        }
        ENDHLSL

        Pass
        {
            Name "Universal2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
}
