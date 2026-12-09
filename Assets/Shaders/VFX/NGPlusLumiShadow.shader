Shader "Custom/VFX/NGPlusLumiShadow"
{
    // 루미(발광 구체) 아래 땅에 지는 작은 타원 그림자. 32PPU 격자에서 픽셀 중심이 타원 안이면 그림자색으로 칠한다.
    // 색·블렌드·스텐실은 다른 그림자(IsometricShadowURP·CharacterShadowURP)와 같다 - 캐릭터 그림자와 겹쳐도 두 번 어두워지지 않는다.
    // _Shadow = (중심 x, y [월드 픽셀], 가로 반지름, 세로 반지름 [픽셀]). LumiCompanion이 매 프레임 속성 블록으로 넣는다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Shadow Color", Color) = (0, 0, 0, 0.45)
        _Ppu ("Pixels Per Unit", Float) = 32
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
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Ppu;
            CBUFFER_END

            // 렌더러별 값(MaterialPropertyBlock)
            float4 _Shadow;

            #include "../Include/NGPlusPixelFx.hlsl"

            half4 frag(NGPlusVaryings input) : SV_Target
            {
                float2 pixelCenter = floor(input.worldPos * _Ppu) + 0.5;
                float2 d = (pixelCenter - _Shadow.xy) / max(_Shadow.zw, 0.001);
                // 반지름이 0이면(값이 아직 안 들어옴) 아무것도 그리지 않는다.
                clip(min(_Shadow.z, _Shadow.w) - 0.001);
                clip(1.0 - dot(d, d));
                return _BaseColor;
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
