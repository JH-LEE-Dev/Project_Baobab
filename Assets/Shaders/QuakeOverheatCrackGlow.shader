// 지진(흑요 부적) 바닥 물결 틈 빛 전용(QuakeTileRipple.ApplyGlowMaterial이 물(용암) 복제층 재질 사본에 이 셰이더를 씌운다). WaterTilemapShader 사본에
// 틈에서 솟는 불길(QuakeOverheatGlow.hlsl)을 더했다. _QuakeLavaColor가 1(본편 지진)이면 틈 빛은 물 셰이더와 같은 색이고 불길은 용암 색,
// 0(새 게임+ 과열 지진)이면 마지막에 푸른 불꽃 띠로 다시 칠하고 불길도 푸르다. 본편 틈 빛이 물(용암) 층과 같게 보이려면 물 셰이더 첫 패스를 고칠 때 여기도 맞춘다.
Shader "Custom/QuakeOverheatCrackGlow"
{
       Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        // Legacy properties. They're here so that materials using this shader can gracefully fallback to the legacy sprite shader.
        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0

        [Header(HDR)]
        _HDRIntensity("HDR Intensity", Float) = 1

        // 1 = 본편 지진(용암 색), 0 = 새 게임+ 과열 지진(푸른 불꽃 색). QuakeTileRipple.ApplyGlowMaterial이 채운다.
        [HideInInspector] _QuakeLavaColor("Quake Lava Color", Float) = 0

        // 셰이더 타일 프레임 애니메이션(StageTileFrameAnimation이 켠 머티리얼 사본만 x = 1). 켜지 않으면 UV를 그대로 쓴다.
        [HideInInspector] _TileFrameGrid("Tile Frame Grid", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags {"Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex LitVertex
            #pragma fragment LitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color        : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color        : COLOR;
                float2 shimmerPositionWS : TEXCOORD5;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"
            #include "Include/WaterShimmer.hlsl"
            #include "Include/WaterSpores.hlsl"
            #include "Include/WaterBubbles.hlsl"
            #include "Include/WaterMagma.hlsl"
            #include "Include/WaterDepth.hlsl"
            #include "Include/TileFrameAnimation.hlsl"
            #include "Include/QuakeOverheatGlow.hlsl"

            // SRP Batcher가 이 셰이더를 묶을 수 있도록 _MainTex_TexelSize(재질 상수 버퍼 밖 값)를 선언하지 않고 텍스처에서 크기를 직접 읽는다.
            // 이 셰이더는 zw(텍스처 크기)만 써서 크기가 2의 거듭제곱이 아니어도 값이 정확히 같다.
            float4 MainTexTexelSize()
            {
                uint width;
                uint height;
                _MainTex.GetDimensions(width, height);
                return float4(1.0 / (float)width, 1.0 / (float)height, (float)width, (float)height);
            }

            // NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
            UNITY_INSTANCING_BUFFER_START(UnityPerMaterial)
                UNITY_DEFINE_INSTANCED_PROP(half4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _HDRIntensity)
                UNITY_DEFINE_INSTANCED_PROP(float, _QuakeLavaColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _TileFrameGrid)
            UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)

            Varyings LitVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonLitVertex(input);
                o.color = input.color * UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Color) * unity_SpriteColor;
                o.shimmerPositionWS = TransformObjectToWorld(input.positionOS).xy;

                return o;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                // 셰이더 타일 프레임 애니메이션(켠 머티리얼만): 지금 프레임 그림 자리로 UV를 옮긴 뒤 모든 계산에 쓴다.
                input.uv = TileFrameAnimationUV(input.uv, UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _TileFrameGrid));

                // 연출 판정에 쓰는 텍스처 색(정점색 곱하기 전). CommonLitFragment 안의 같은 읽기와 컴파일러가 하나로 합친다.
                float4 texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float hdr = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _HDRIntensity);
                bool bLava = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _QuakeLavaColor) > 0.5;

                // 틈 위 빈 줄(알파 0인 불길 자리): 불길. 조명을 받지 않는 스스로 빛나는 색이다.
                // CommonLitFragment는 알파 0 픽셀을 버리므로(discard) 그보다 먼저 판정해 돌려준다.
                float2 flameCenterWS = StageAmbienceTexelCenterWS(input.shimmerPositionWS, input.uv, MainTexTexelSize());
                half4 flame = QuakeCrackFlame(texel, floor(flameCenterWS * StageAmbiencePixelsPerUnit()), hdr, bLava);
                if (flame.a > 0.0) return half4(flame.rgb, flame.a * input.color.a);

                half4 color = CommonLitFragment(input, input.color);

                // 반짝임·포자·온도 무늬·거품은 모두 같은 텍스처 색(정점색 곱하기 전)으로 판정한다.
                bool shimmerOn = IsWaterShimmerEnabled();
                bool sporesOn = IsWaterSporesEnabled();
                bool magmaOn = IsWaterMagmaEnabled();
                bool bubblesOn = IsWaterBubblesEnabled();
                bool depthOn = IsWaterDepthEnabled();
                if (shimmerOn || sporesOn || magmaOn || bubblesOn || depthOn)
                {
                    float3 texColor = texel.rgb;
                    // 텍셀 중심 월드 위치와 텍셀 번호는 깊이·반짝임·포자가 같이 쓰므로 한 번만 구한다.
                    // 타일 텍셀 중심은 (정수 + 0.5) / ppu에 놓이므로 내림하면 텍셀 하나가 한 번호를 갖는다.
                    float2 centerWS = StageAmbienceTexelCenterWS(input.shimmerPositionWS, input.uv, MainTexTexelSize());
                    float2 texelId = floor(centerWS * StageAmbiencePixelsPerUnit());

                    // 물 깊이(꺼진 스테이지는 그대로). 반짝임·포자가 위에 그려지도록 먼저 칠한다.
                    if (depthOn)
                    {
                        color.rgb = ApplyWaterDepthAt(color.rgb, centerWS, texelId, texColor);
                    }

                    // 물 반짝임(꺼진 스테이지는 건너뛴다).
                    if (shimmerOn)
                    {
                        float4 shimmer = ComputeWaterShimmerAt(centerWS, texelId, texColor);
                        color.rgb = lerp(color.rgb, shimmer.rgb, shimmer.a);
                    }

                    // 물 위 포자(꺼진 스테이지는 그대로)
                    if (sporesOn)
                    {
                        float4 spores = ComputeWaterSporesAt(texelId, texColor);
                        color.rgb = lerp(color.rgb, spores.rgb, spores.a);
                    }

                    // 용암 속 온도 무늬(꺼진 스테이지는 그대로). 거품이 위에 그려지도록 거품보다 먼저 칠한다.
                    // 바다에 떠다니는 굳은 껍질 위에는 거품을 올리지 않는다.
                    bool onCrust = false;
                    if (magmaOn)
                    {
                        float4 magma = ComputeWaterMagma(input.uv, input.shimmerPositionWS, MainTexTexelSize(), texColor, onCrust);
                        color.rgb = lerp(color.rgb, magma.rgb, magma.a);
                    }

                    // 물(용암) 위 거품(꺼진 스테이지는 그대로)
                    if (bubblesOn && false == onCrust)
                    {
                        float4 bubbles = ComputeWaterBubbles(input.uv, input.shimmerPositionWS, MainTexTexelSize(), texColor);
                        color.rgb = lerp(color.rgb, bubbles.rgb, bubbles.a);
                    }
                }

                if (false == bLava) color.rgb = QuakeOverheatGlowRemap(color.rgb);
                color.rgb *= hdr;
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering"}

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex NormalsRenderingVertex
            #pragma fragment NormalsRenderingFragment

            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                float4 color        : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4   color           : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"
            #include "Include/TileFrameAnimation.hlsl"

            // NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
            UNITY_INSTANCING_BUFFER_START(UnityPerMaterial)
                UNITY_DEFINE_INSTANCED_PROP(half4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _HDRIntensity)
                UNITY_DEFINE_INSTANCED_PROP(float, _QuakeLavaColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _TileFrameGrid)
            UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonNormalsVertex(input);
                o.color = input.color * UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Color) * unity_SpriteColor;

                return o;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                // 셰이더 타일 프레임 애니메이션(켠 머티리얼만): 지금 프레임 그림 자리로 UV를 옮긴 뒤 모든 계산에 쓴다.
                input.uv = TileFrameAnimationUV(input.uv, UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _TileFrameGrid));
                return CommonNormalsFragment(input, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" "Queue"="Transparent" "RenderType"="Transparent"}

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
                float2 flamePositionWS : TEXCOORD5;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"
            #include "Include/TileFrameAnimation.hlsl"
            #include "Include/StageAmbienceCommon.hlsl"
            #include "Include/QuakeOverheatGlow.hlsl"

            float4 MainTexTexelSize()
            {
                uint width;
                uint height;
                _MainTex.GetDimensions(width, height);
                return float4(1.0 / (float)width, 1.0 / (float)height, (float)width, (float)height);
            }
          
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            // NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
            UNITY_INSTANCING_BUFFER_START(UnityPerMaterial)
                UNITY_DEFINE_INSTANCED_PROP(half4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _HDRIntensity)
                UNITY_DEFINE_INSTANCED_PROP(float, _QuakeLavaColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _TileFrameGrid)
            UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Color) * unity_SpriteColor;
                o.flamePositionWS = TransformObjectToWorld(input.positionOS).xy;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                // 셰이더 타일 프레임 애니메이션(켠 머티리얼만): 지금 프레임 그림 자리로 UV를 옮긴 뒤 모든 계산에 쓴다.
                input.uv = TileFrameAnimationUV(input.uv, UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _TileFrameGrid));
                half4 color = CommonUnlitFragment(input, input.color);
                float4 texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float hdr = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _HDRIntensity);
                bool bLava = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _QuakeLavaColor) > 0.5;
                if (false == bLava) color.rgb = QuakeOverheatGlowRemap(color.rgb);
                color.rgb *= hdr;

                float2 flameCenterWS = StageAmbienceTexelCenterWS(input.flamePositionWS, input.uv, MainTexTexelSize());
                half4 flame = QuakeCrackFlame(texel, floor(flameCenterWS * StageAmbiencePixelsPerUnit()), hdr, bLava);
                if (flame.a > 0.0) color = half4(flame.rgb, flame.a * input.color.a);
                return color;
            }
            ENDHLSL
        }
    }
}
