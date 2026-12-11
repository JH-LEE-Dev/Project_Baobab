Shader "Custom/VFX/CharacterHighlight"
{
    // 옵션 "캐릭터 강조 표시"용(CharacterHighlightOverlay). 캐릭터 스프라이트 모양(알파 0.5 이상인 칸)만 쓰고 원래 색은 쓰지 않는다
    // (캐릭터 그림 자체는 오버레이가 원본 재질로 따로 그린다).
    // 한 셰이더를 재질 값만 바꿔 네 역할로 쓴다(CharacterHighlightOverlay.CreateMaterials가 정한다).
    //   표시(Mask)    : 캐릭터 모양에 스텐실 128을 찍으면서 화면 색을 1 이하로 자른다(BlendOp Min, 흰색).
    //                   자르기는 반전 전에 필요하다(HDR 화면은 1을 넘을 수 있고 1 - 색이 음수가 된다).
    //   윤곽(Outline) : 1픽셀씩 밀린 사본 4장. 128이 없는 칸(캐릭터 바깥)에만 _Color를 칠한다.
    //   반전(Invert)  : 화면 색을 1 - 색으로 바꾼다(Blend OneMinusDstColor Zero). 128이 있는 칸만, 한 번만 하고 128을 지운다
    //                   (몸통·얼굴·도끼가 겹친 칸을 두 번 반전하면 원래 색으로 돌아오기 때문이다).
    //   지우기(Clear) : 화면 색은 그대로 두고(Blend Zero One) 캐릭터 모양의 128을 지운다(마지막).
    // 스텐실 비트 128은 다른 셰이더가 쓰지 않는다(나무 윤곽 32·64, 그림자 4, 물 1·2, 나무 표식 16).
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)

        [Enum(UnityEngine.Rendering.BlendOp)] _BlendOp ("Blend Op", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
        _ColorMask ("Color Mask", Float) = 14

        _StencilRef ("Stencil Ref", Float) = 0
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _StencilWriteMask ("Stencil Write Mask", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comp", Float) = 8
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilPass ("Stencil Pass", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "CanUseSpriteAtlas" = "True"
        }

        BlendOp [_BlendOp]
        Blend [_SrcBlend] [_DstBlend]
        ColorMask [_ColorMask]
        ZWrite Off
        ZTest Always
        Cull Off

        Stencil
        {
            Ref [_StencilRef]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
            Comp [_StencilComp]
            Pass [_StencilPass]
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionHCS : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        Varyings vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            SetUpSpriteInstanceProperties();
            input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

            Varyings output = (Varyings)0;
            output.positionHCS = TransformObjectToHClip(input.positionOS);
            output.uv = input.uv;
            return output;
        }

        half4 frag(Varyings input) : SV_Target
        {
            half alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
            clip(alpha - 0.5h);
            return _Color;
        }
        ENDHLSL

        Pass
        {
            Name "CharacterHighlight2D"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "CharacterHighlightForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
