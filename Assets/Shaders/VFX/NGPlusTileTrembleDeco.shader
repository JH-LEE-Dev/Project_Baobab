Shader "Custom/VFX/NGPlusTileTrembleDeco"
{
    // 새 게임+ 블랙홀이 떠는 바닥 장식의 사본(NGPlusTileTremble.cs)에만 쓴다. 장식마다 제 박자로 밝아지는 본편 셰이더 세 가지를 한데 옮겼다.
    //   _Kind 1: BloomDecoBreath(4스테이지 불씨 장식), 2: BloomDecoTwinkle(2·3스테이지 빛나는 장식), 3: DecoCrystalBreathLit(2스테이지 결정 장식)
    // 원본은 박자를 "그려지는 자리 - UV × 그림 크기"로 뽑는다. 사본은 그림이 모음 그림에 들어 있고 박자마다 높이가 바뀌어 그 값이 계속 튄다.
    // 그래서 들리기 전 자리를 메쉬에서 따로 받아(TEXCOORD1) 원래 장식과 같은 박자를 잇는다. 색과 조명 계산은 원본과 같다(원본을 고치면 여기도 맞춘다).
    Properties
    {
        _MainTex ("Diffuse", 2D) = "white" {}
        _MaskTex ("Mask", 2D) = "white" {}
        _NormalMap ("Normal Map", 2D) = "bump" {}
        _Kind ("Kind", Float) = 1
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(HDR)]
        _HDRIntensity ("HDR Intensity", Float) = 1
        _HDRGlowOnly ("HDR Glow Only", Float) = 0
        _HDRGlowRange ("HDR Glow Range", Vector) = (0.2, 0.6, 0, 0)

        [Header(Breath)]
        _BreathAmount ("Breath Amount", Float) = 0.35
        _BreathSpeed ("Breath Speed", Float) = 1.2
        _BreathSharpness ("Breath Sharpness", Float) = 2
        _DecoSpriteWorldSize ("Deco Sprite World Size", Vector) = (1, 1, 0, 0)
        _SteamFlashAmount ("Steam Flash Amount", Float) = 0.8
        _SteamFlashRadius ("Steam Flash Radius", Float) = 0.25

        [Header(Twinkle)]
        _TwinkleAmount ("Twinkle Amount", Float) = 0.6
        _TwinkleSpeed ("Twinkle Speed", Float) = 0.9
        _TwinkleScale ("Twinkle Scale", Float) = 3
        _TwinkleSharpness ("Twinkle Sharpness", Float) = 10

        [Header(Crystal)]
        _CrystalBreathAmount ("Crystal Amount", Float) = 0.8
        _CrystalBreathPeriodMin ("Crystal Period Min", Float) = 4
        _CrystalBreathPeriodMax ("Crystal Period Max", Float) = 7
        _CrystalBreathSharpness ("Crystal Sharpness", Float) = 3
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex LitVertex
            #pragma fragment LitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                float3 rest : TEXCOORD1; // 들리기 전 그림 왼쪽 아래(월드) xy, 들린 높이(월드) z
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color : COLOR;
                nointerpolation float3 rest : TEXCOORD5;
                nointerpolation half boost : TEXCOORD6;
                float2 worldPos : TEXCOORD7;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"
            #include "../Include/BloomDecoBreath.hlsl"
            #include "../Include/BloomDecoTwinkle.hlsl"
            #include "../Include/ForestBreath.hlsl"

            #define PPU 32.0
            #define IS_BREATH (_Kind < 1.5)
            #define IS_CRYSTAL (_Kind > 2.5)

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _HDRGlowRange;
                float4 _DecoSpriteWorldSize;
                float _Kind;
                float _HDRIntensity;
                float _HDRGlowOnly;
                float _BreathAmount;
                float _BreathSpeed;
                float _BreathSharpness;
                float _SteamFlashAmount;
                float _SteamFlashRadius;
                float _TwinkleAmount;
                float _TwinkleSpeed;
                float _TwinkleScale;
                float _TwinkleSharpness;
                float _CrystalBreathAmount;
                float _CrystalBreathPeriodMin;
                float _CrystalBreathPeriodMax;
                float _CrystalBreathSharpness;
            CBUFFER_END

            Varyings LitVertex(Attributes input)
            {
                Varyings o = CommonLitVertex(input);
                o.color = input.color * _Color;
                o.worldPos = TransformObjectToWorld(input.positionOS).xy;
                o.rest = input.rest;
                o.boost = 1.0h;
                if (IS_BREATH)
                {
                    o.boost = BloomDecoBreathBoost(0.0, input.rest.xy, _DecoSpriteWorldSize.xy, _BreathAmount, _BreathSpeed, _BreathSharpness, _SteamFlashAmount, _SteamFlashRadius);
                }
                return o;
            }

            // DecoCrystalBreathLit와 같은 식
            float CrystalBreathHash(float2 _p, float _salt)
            {
                float3 p3 = frac(float3(_p.xyx) * 0.1031 + _salt);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            half CrystalBreathMask(half3 _srgb)
            {
                half cyan = smoothstep(0.105h, 0.135h, _srgb.g - _srgb.r);
                half tip = step(0.9h, min(_srgb.r, min(_srgb.g, _srgb.b))) * step(_srgb.r, _srgb.g + 0.005h) * step(_srgb.r, _srgb.b + 0.005h);
                return max(cyan, tip);
            }

            half CrystalBoost(half4 _texel, float2 _rest)
            {
                if (_CrystalBreathAmount <= 0.0 || _texel.a <= 0.5h) return 1.0h;

                half3 srgb = _texel.rgb;
            #if !defined(UNITY_COLORSPACE_GAMMA)
                srgb = pow(max(srgb, 0.0h), 1.0h / 2.2h);
            #endif
                half crystal = CrystalBreathMask(srgb);
                if (crystal <= 0.0h) return 1.0h;

                float2 tileId = floor(_rest * PPU + 0.5);
                float minPeriod = max(0.5, min(_CrystalBreathPeriodMin, _CrystalBreathPeriodMax));
                float maxPeriod = max(minPeriod, max(_CrystalBreathPeriodMin, _CrystalBreathPeriodMax));
                float period = lerp(minPeriod, maxPeriod, CrystalBreathHash(tileId, 0.29));
                float phase = (_Time.y / period + CrystalBreathHash(tileId, 0.71)) * 6.2831853;
                float glow = pow(max(0.0, sin(phase)), max(1.0, _CrystalBreathSharpness));
                return (half)(1.0 + _CrystalBreathAmount * glow * crystal);
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                float2 snapped = (floor(input.worldPos * PPU) + 0.5) / PPU;
                float2 dxWorld = ddx(input.worldPos);
                float2 dyWorld = ddy(input.worldPos);
                float2 dxUV = ddx(input.uv);
                float2 dyUV = ddy(input.uv);
                float det = dxWorld.x * dyWorld.y - dxWorld.y * dyWorld.x;
                // 결정 장식의 원본은 픽셀 맞춤을 하지 않는다
                if (!IS_CRYSTAL && abs(det) > 1e-8)
                {
                    float2 delta = snapped - input.worldPos + (1.0 / 300.0) / PPU;
                    input.uv += (delta.x * (dyWorld.y * dxUV - dyWorld.x * dyUV) + delta.y * (dxWorld.x * dyUV - dxWorld.y * dxUV)) / det;
                }

                half4 color = CommonLitFragment(input, input.color);
                half4 texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                if (IS_CRYSTAL)
                {
                    color.rgb *= CrystalBoost(texel, input.rest.xy);
                    return color;
                }

                clip(color.a - 0.01);
                float intensity = _HDRIntensity * input.boost;
                if (IS_BREATH && _HDRGlowOnly > 0.5)
                {
                    half3 albedo = texel.rgb * input.color.rgb;
                    half brightness = max(albedo.r, max(albedo.g, albedo.b));
                    half weight = saturate((brightness - _HDRGlowRange.x) / max(_HDRGlowRange.y - _HDRGlowRange.x, 0.0001));
                    color.rgb = lerp(color.rgb, albedo * intensity, weight);
                    return color;
                }

                color.rgb *= intensity;
                if (!IS_BREATH)
                {
                    float2 restPos = snapped - float2(0.0, input.rest.z);
                    color.rgb = ApplyBloomDecoTwinkle(color.rgb, restPos, _TwinkleAmount, _TwinkleSpeed, _TwinkleScale, _TwinkleSharpness);
                    if (IsForestBreathActive()) color.rgb *= 1.0h + (half)(_ForestBreathC.x * SampleForestBreath(restPos));
                }
                return color;
            }
            ENDHLSL
        }
    }
}
