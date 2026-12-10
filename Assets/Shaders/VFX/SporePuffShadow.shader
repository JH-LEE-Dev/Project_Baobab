Shader "Custom/VFX/SporePuffShadow"
{
    // 작은 포자 폭발(SporeExplosionVFX) 연막의 디더링 그림자. 같은 스프라이트 프레임의 실루엣을 연막 아래로 조금 내려 그리고,
    // 월드 32PPU 격자 체커로 한 칸 걸러 아래 화면을 어둡게 곱한다(곱하기라 바닥색·조명을 그대로 따른다).
    // 연막 뒤(정렬 순서 -1)에 그려져 연막 아래 가장자리에만 그림자 띠가 드러나 입체감이 생긴다.
    // 텍스처는 연막과 같은 방식으로 픽셀 중심에 맞춰 읽어 실루엣이 뭉개지지 않는다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ShadowMul ("Shadow Multiply", Color) = (0.55, 0.6, 0.68, 1)
        _AlphaCut ("Alpha Cut", Range(0, 1)) = 0.5
        _Ppu ("Pixels Per Unit", Float) = 32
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

        Blend DstColor Zero
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            half4 _ShadowMul;
            float _AlphaCut;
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

        half4 frag(Varyings input) : SV_Target
        {
            float ppu = _Ppu;
            float2 worldPos = input.worldPos;

            // 연막 셰이더(Custom-Sprite-Default)와 같이 픽셀 중심으로 uv를 옮겨 읽는다.
            float2 snappedWorldPos = (floor(worldPos * ppu) + 0.5) / ppu;
            float2 worldDelta = snappedWorldPos - worldPos;
            float2 dx_wp = ddx(worldPos);
            float2 dy_wp = ddy(worldPos);
            float2 dx_uv = ddx(input.uv);
            float2 dy_uv = ddy(input.uv);
            float det = dx_wp.x * dy_wp.y - dx_wp.y * dy_wp.x;
            float2 uv = input.uv;
            if (abs(det) > 1e-8)
            {
                uv += (worldDelta.x * (dy_wp.y * dx_uv - dy_wp.x * dy_uv) +
                       worldDelta.y * (dx_wp.x * dy_uv - dx_wp.y * dx_uv)) / det;
            }

            half alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).a * input.color.a;
            clip(alpha - _AlphaCut);

            // 체커 디더: 월드 픽셀 격자에서 한 칸 걸러 그린다(회전·이동해도 격자가 흔들리지 않는다).
            float2 cell = floor(worldPos * ppu);
            clip(fmod(abs(cell.x + cell.y), 2.0) - 0.5);

            return half4(_ShadowMul.rgb, 1.0h);
        }
        ENDHLSL

        Pass
        {
            Name "SporePuffShadow2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "SporePuffShadowForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
