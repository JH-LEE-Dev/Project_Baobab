Shader "Custom/VFX/NGPlusExplosionGradient"
{
    // 새 게임+ 충격파+ 소형 폭발(ShockWaveExplosion 시트: 흰색 + 연회색 두 톤).
    // 빨강 채널(선형) 값을 0~1 열쇠로 펴고, 폭발이 진행될수록(나이) 열쇠를 낮춰
    // 흰 섬광 → 밝은 노랑 → 주황 → 짙은 주황으로 식어 가게 충격파 팔레트(어두움 → 중간 → 밝음 → 흰색)로 칠한다.
    // 밝은 칸만 HDR로 끌어올려 블룸이 터지게 한다.
    // SpriteRenderer.color로 연출 값을 받는다: r = 1 - 섬광(0이면 전체가 흰 섬광), g = 나이(0 첫 프레임 ~ 1 마지막 프레임), a = 투명도. b는 쓰지 않는다.
    // 렌더러 색은 SRP Batcher 묶음을 깨지 않으므로 폭발이 많아도 재질 하나로 묶여 그려진다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorDark ("Dark", Color) = (0.8392, 0.4706, 0.1569, 1)
        _ColorMid ("Mid", Color) = (1, 0.7608, 0.3216, 1)
        _ColorLight ("Light", Color) = (1, 0.9255, 0.698, 1)
        _ColorWhite ("White", Color) = (1, 1, 1, 1)
        _KeyMin ("Key Min (원본 빨강 선형값 → 0)", Float) = 0.33
        _MidStop ("Mid Stop", Range(0.01, 0.98)) = 0.39
        _LightStop ("Light Stop", Range(0.02, 0.99)) = 0.8
        _Glow ("Glow (밝은 칸 HDR 배율)", Float) = 2.2
        _GlowFrom ("Glow From (이 열쇠부터 빛남)", Range(0, 1)) = 0.7
        _Base ("Base (전체 밝기)", Float) = 1.15
        _AgeShift ("Age Shift (마지막 프레임에서 열쇠를 이만큼 낮춤)", Range(0, 1)) = 0.75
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

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            half4 _ColorDark;
            half4 _ColorMid;
            half4 _ColorLight;
            half4 _ColorWhite;
            float _KeyMin;
            float _MidStop;
            float _LightStop;
            float _Glow;
            float _GlowFrom;
            float _Base;
            float _AgeShift;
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
        };

        Varyings vert(Attributes input)
        {
            Varyings output = (Varyings)0;
            output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
            output.color = input.color * unity_SpriteColor; // Unity 6 URP: SpriteRenderer.color는 unity_SpriteColor로 들어온다
            output.uv = input.uv;
            return output;
        }

        // 렌더러 색으로 넘긴 연출 값은 선형 색 공간 프로젝트에서 sRGB → 선형으로 바뀌어 들어온다. 넘긴 그대로의 값으로 되돌린다.
        float3 DecodeParams(float3 _c)
        {
        #if defined(UNITY_COLORSPACE_GAMMA)
            return _c;
        #else
            // 표준 sRGB 인코딩(Color.hlsl을 끌어오지 않으려고 직접 적는다)
            float3 lo = _c * 12.92;
            float3 hi = 1.055 * pow(max(_c, 0.0), 1.0 / 2.4) - 0.055;
            return lerp(hi, lo, step(_c, 0.0031308));
        #endif
        }

        half3 Ramp(half _k)
        {
            half3 c = lerp(_ColorDark.rgb, _ColorMid.rgb, saturate(_k / _MidStop));
            c = lerp(c, _ColorLight.rgb, saturate((_k - _MidStop) / max(_LightStop - _MidStop, 0.001)));
            c = lerp(c, _ColorWhite.rgb, saturate((_k - _LightStop) / max(1.0 - _LightStop, 0.001)));
            return c;
        }

        half4 frag(Varyings input) : SV_Target
        {
            half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
            float3 param = DecodeParams(input.color.rgb);
            half key = saturate((tex.r - _KeyMin) / max(1.0 - _KeyMin, 0.001) - saturate(param.g) * _AgeShift);
            half3 c = Ramp(key);

            // 섬광: 렌더러 색 r이 낮을수록 흰색으로 덮고 더 밝게 띄운다(터지는 첫 프레임).
            half flash = saturate(1.0 - param.r);
            c = lerp(c, _ColorWhite.rgb, flash);

            half glow = lerp(1.0, (half)_Glow, saturate((key - _GlowFrom) / max(1.0 - _GlowFrom, 0.001)));
            glow = max(glow, lerp(1.0, (half)_Glow * 1.3, flash));
            c *= glow * (half)_Base;

            return half4(c, tex.a * input.color.a);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusExplosion2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusExplosionForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
