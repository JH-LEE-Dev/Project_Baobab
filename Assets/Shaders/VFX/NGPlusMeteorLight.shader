Shader "Custom/VFX/NGPlusMeteorLight"
{
    // 새 게임+ 운석의 불빛이 둘레의 땅과 나무를 비춘다. 이미 그려진 화면에 밝기를 곱해 더하므로(원래 색 x 빛) 땅과 나무의 무늬가 그대로 살아난 채 달아오른다.
    // 거리는 세로를 늘려 바닥에 깔린 타원으로 재고, 밝기는 몇 단계로 끊어 경계만 디더로 푼다.
    Properties
    {
        _Tint ("Tint", Color) = (1, 0.6, 0.28, 0)
        _Ppu ("Pixels Per Unit", Float) = 32
        [HideInInspector] _CenterPx ("Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SizePx ("Reach", Float) = 100
        [HideInInspector] _Power ("Power", Float) = 0
        [HideInInspector] _Seed ("Seed", Float) = 1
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

        Blend DstColor One, Zero One
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float4 _CenterPx;
            float _Ppu;
            float _SizePx;
            float _Power;
            float _Seed;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        struct MeteorAttributes { float3 positionOS : POSITION; };
        struct MeteorVaryings { float4 positionHCS : SV_POSITION; float2 worldPos : TEXCOORD0; };

        MeteorVaryings MeteorVert(MeteorAttributes input)
        {
            MeteorVaryings o = (MeteorVaryings)0;
            float3 world = TransformObjectToWorld(input.positionOS);
            o.positionHCS = TransformWorldToHClip(world);
            o.worldPos = world.xy;
            return o;
        }

        static const float LEVELS = 9.0;

        half4 frag(MeteorVaryings input) : SV_Target
        {
            float2 pix = floor(input.worldPos * _Ppu);
            float2 v = pix + 0.5 - _CenterPx.xy;
            float f = saturate(1.0 - length(float2(v.x, v.y * 1.6)) / _SizePx);
            float level = floor(f * f * LEVELS + NGPlusBayer4(pix)) / LEVELS;
            if (level <= 0.0) discard;
            return half4((half3)(_Tint.rgb * (level * _Power)), 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusMeteorLight2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex MeteorVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusMeteorLightForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex MeteorVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
