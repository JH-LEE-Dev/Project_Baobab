Shader "Custom/VFX/NGPlusFrontMask"
{
    // 새 게임+ 공중 이펙트(블랙홀)보다 앞에 선 나무·캐릭터의 윤곽을 스텐실 64번 비트로 찍는다(NGPlusFrontMask.cs). 색은 쓰지 않는다.
    // 이펙트 셰이더는 찍힌 칸을 건너뛰므로 그 자리에는 원래 화면이 그대로 남는다.
    // 64번은 반투명 나무의 밑동 가림(Custom-Sprite-Default-Tree)이 Objects 층에서만 쓰고 지운다. 이 셰이더는 그 뒤(FlyingItem 층)에 그린다.
    // 이펙트를 그린 다음에는 같은 셰이더(_Fill 1, _StencilRef 0)로 화면 전체의 64번을 지운다. 뒤에 그려지는 외곽선 셰이더들은 스텐실 전체를 견주기 때문이다.
    // 나무 셰이더와 같은 칸에 찍히도록 바람 흔들림과 픽셀 맞춤을 똑같이 계산한다. 흔들림 값은 원본 재질·속성 블록에서 온다.
    Properties
    {
        [NoScaleOffset] _MainTex ("Sprite", 2D) = "white" {}
        // 1이면 나무 셰이더처럼 월드 픽셀 칸 가운데의 그림을 읽는다
        _PixelSnap ("Pixel Snap", Float) = 0
        // 1이면 그림을 보지 않고 판 전체에 찍는다(지우기)
        _Fill ("Fill", Float) = 0
        _StencilRef ("Stencil Ref", Float) = 64
        _EnableWindSway ("Enable Wind Sway", Float) = 0
        _SwayPositionAmplitude ("Sway Position Amplitude", Float) = 0
        _SwayRotationAmplitude ("Sway Rotation Amplitude", Float) = 0
        _SwayMainSpeed ("Sway Main Speed", Float) = 0
        _SwayDetailSpeed ("Sway Detail Speed", Float) = 0
        _SwayDetailWeight ("Sway Detail Weight", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        ColorMask 0
        ZWrite Off
        ZTest Always
        Cull Off

        Stencil
        {
            Ref [_StencilRef]
            WriteMask 64
            Comp Always
            Pass Replace
        }

        Pass
        {
            Name "NGPlusFrontMask"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile _ SKINNED_SPRITE

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #include "../Include/TreeWindSway.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float _PixelSnap;
                float _Fill;
                float _StencilRef;
                float _EnableWindSway;
                float _SwayPositionAmplitude;
                float _SwayRotationAmplitude;
                float _SwayMainSpeed;
                float _SwayDetailSpeed;
                float _SwayDetailWeight;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 worldPos : TEXCOORD1;
                half alpha : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                float3 position = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                float3 pivot = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
                if (_PixelSnap > 0.5)
                {
                    position = ApplyWindSway(position, pivot, _EnableWindSway, _SwayPositionAmplitude, _SwayRotationAmplitude, _SwayMainSpeed, _SwayDetailSpeed, _SwayDetailWeight);
                }

                Varyings output;
                output.positionCS = TransformObjectToHClip(position);
                output.uv = input.uv;
                output.worldPos = TransformObjectToWorld(position).xy;
                output.alpha = input.color.a * unity_SpriteColor.a;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                if (_Fill > 0.5) return 0;

                float2 uv = input.uv;
                float2 dxWorld = ddx(input.worldPos);
                float2 dyWorld = ddy(input.worldPos);
                float2 dxUV = ddx(input.uv);
                float2 dyUV = ddy(input.uv);
                float det = dxWorld.x * dyWorld.y - dxWorld.y * dyWorld.x;
                if (_PixelSnap > 0.5 && abs(det) > 1e-8)
                {
                    // Custom-Sprite-Default-Tree의 픽셀 맞춤과 같은 식
                    float2 delta = (floor(input.worldPos * 32.0) + 0.5) / 32.0 - input.worldPos + (1.0 / 300.0) / 32.0;
                    uv += (delta.x * (dyWorld.y * dxUV - dyWorld.x * dyUV) + delta.y * (dxWorld.x * dyUV - dxWorld.y * dxUV)) / det;
                }

                // 뒤에 캐릭터가 있어 반투명해진 나무와 옅은 빛무늬는 가리지 않는 것으로 본다
                clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).a * input.alpha - 0.75);
                return 0;
            }
            ENDHLSL
        }
    }
}
