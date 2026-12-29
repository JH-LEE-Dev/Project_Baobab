Shader "Custom/VFX/NGPlusAxeDanceDrain"
{
    // 새 게임+ 도끼군무 액티브의 색 빼기. 화면을 덮는 단색 사각형으로, 아래 그려진 바닥을 _Tint에 맞춰 자른다.
    // _BlendOp는 VFX_NGPlusAxeDance가 사본마다 정한다: Min은 밝기의 위쪽을 자르고, Max는 아래쪽을 올린다. 알파는 건드리지 않는다.
    Properties
    {
        _Tint ("Tint (선형 색)", Vector) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.BlendOp)] _BlendOp ("Blend Op", Float) = 3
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

        BlendOp [_BlendOp]
        Blend One One
        ColorMask RGB
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
        CBUFFER_END

        float4 vert(float3 positionOS : POSITION) : SV_POSITION
        {
            return TransformObjectToHClip(positionOS);
        }

        half4 frag() : SV_Target
        {
            return _Tint;
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusAxeDanceDrain2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusAxeDanceDrainForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
