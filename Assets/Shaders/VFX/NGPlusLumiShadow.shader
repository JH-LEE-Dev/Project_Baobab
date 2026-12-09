Shader "Custom/VFX/NGPlusLumiShadow"
{
    // 루미(발광 구체)·루미 화살 머리·벌목 로봇+ 투사체 탄두 아래 땅에 지는 작은 타원 그림자. 32PPU 격자에서 픽셀 중심이 타원 안이면 그림자색으로 칠한다.
    // 색·블렌드·스텐실은 다른 그림자(IsometricShadowURP·CharacterShadowURP)와 같다 - 캐릭터·나무 그림자와 겹쳐도 두 번 어두워지지 않는다.
    // 타원 중심 = 쿼드 중심(C#이 픽셀 중심 또는 픽셀 경계에 맞춰 둔다), SpriteRenderer.color: r = 가로 반지름 / 4, g = 세로 반지름 / 4(픽셀),
    // b = 타원 회전 / 180도(0이면 돌리지 않음 - 쿼드는 회전 없이 돌린 타원을 덮는 정사각으로 둔다).
    // 렌더러별 값은 색과 쿼드로만 받아 속성 블록 없이 함께 그려진다.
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

            #include "../Include/NGPlusPixelFx.hlsl"

            half4 frag(NGPlusVaryings input) : SV_Target
            {
                float2 axisU, axisV;
                NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
                float2 center = input.worldPos - axisU * (input.uv.x - 0.5) - axisV * (input.uv.y - 0.5);
                // C#이 중심을 픽셀 중심(홀수 폭) 또는 픽셀 경계(짝수 폭)에 맞춰 두므로 반 픽셀 단위로 되찾는다.
                float2 centerPx = round(center * _Ppu * 2.0) * 0.5;
                float3 prm = NGPlusDecodeParams(input.color.rgb);
                float2 radius = prm.rg * 4.0;
                float2 pixelCenter = floor(input.worldPos * _Ppu) + 0.5;
                float2 v = pixelCenter - centerPx;
                // b > 0이면 타원을 b x 180도 돌린다(가로 반지름 축이 그 방향). 루미·화살 그림자는 b = 0이라 돌리지 않는다.
                if (prm.b > 0.0)
                {
                    float s, c;
                    sincos(prm.b * PI, s, c);
                    v = float2(v.x * c + v.y * s, v.y * c - v.x * s);
                }
                float2 d = v / max(radius, 0.001);
                // 반지름이 0이면 아무것도 그리지 않는다.
                clip(min(radius.x, radius.y) - 0.001);
                clip(1.0 - dot(d, d));
                return _BaseColor;
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
