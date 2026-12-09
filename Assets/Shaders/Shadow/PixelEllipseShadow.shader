Shader "Custom/Shadow/PixelEllipseShadow"
{
    // 날아가는 작은 물체(마을 동전) 아래 땅에 지는 작은 타원 그림자. 32PPU 격자에서 픽셀 중심이 타원 안이면 그림자색으로 칠한다.
    // 색·블렌드·스텐실은 다른 그림자(IsometricShadowURP·CharacterShadowURP·Shadow_LogItem)와 같다 - 겹쳐도 두 번 어두워지지 않는다.
    // 타원 중심 = 쿼드 중심(C#이 홀수 폭이면 픽셀 중심, 짝수 폭이면 픽셀 경계에 맞춰 둔다), SpriteRenderer.color: r = 가로 반지름 / 4, g = 세로 반지름 / 4(픽셀).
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
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Ppu;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 worldPos : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                o.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                o.worldPos = TransformObjectToWorld(input.positionOS.xyz).xy;
                o.color = input.color * unity_SpriteColor;
                return o;
            }

            // 렌더러 색으로 넘긴 값은 선형 색 공간 프로젝트에서 sRGB → 선형으로 바뀌어 들어온다. 넘긴 그대로의 값으로 되돌린다.
            float3 DecodeParams(float3 _c)
            {
            #if defined(UNITY_COLORSPACE_GAMMA)
                return _c;
            #else
                float3 lo = _c * 12.92;
                float3 hi = 1.055 * pow(max(_c, 0.0), 1.0 / 2.4) - 0.055;
                return lerp(hi, lo, step(_c, 0.0031308));
            #endif
            }

            half4 frag(Varyings input) : SV_Target
            {
                // 묶여 그려지면 오브젝트 행렬이 단위 행렬이라 쿼드의 월드 축은 화면 미분으로 구한다.
                float2 dUVx = ddx(input.uv);
                float2 dUVy = ddy(input.uv);
                float2 dWx = ddx(input.worldPos);
                float2 dWy = ddy(input.worldPos);
                float det = dUVx.x * dUVy.y - dUVy.x * dUVx.y;
                det = abs(det) > 1e-12 ? det : 1e-12;
                float2 axisU = (dWx * dUVy.y - dWy * dUVx.y) / det;
                float2 axisV = (dWy * dUVx.x - dWx * dUVy.x) / det;

                float2 center = input.worldPos - axisU * (input.uv.x - 0.5) - axisV * (input.uv.y - 0.5);
                // C#이 중심을 픽셀 중심 또는 픽셀 경계에 맞춰 두므로 반 픽셀 단위로 되찾는다.
                float2 centerPx = round(center * _Ppu * 2.0) * 0.5;
                float2 radius = DecodeParams(input.color.rgb).rg * 4.0;
                float2 pixelCenter = floor(input.worldPos * _Ppu) + 0.5;
                float2 d = (pixelCenter - centerPx) / max(radius, 0.001);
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
