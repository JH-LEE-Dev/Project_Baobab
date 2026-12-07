// 바닥 · 물 타일 줄 메쉬(TileRowStripRenderer) 전용 셰이더. 물 타일 셰이더(WaterTilemapShader)와 숲별 바닥 타일 셰이더를 한 셰이더로 합친 것이다.
//
// [왜]
//   줄 메쉬는 화면 위쪽 줄부터 "바닥 줄 → 물 줄 → 바닥 줄 ..." 순서로 번갈아 그린다(그 순서가 그림에 필요하다). 바닥과 물의 셰이더가 다르면
//   물 줄 하나마다 셰이더를 두 번 갈아 끼워, 화면에 걸린 물 줄 약 50개에 전환 약 100번(주 스레드 0.2ms 안팎)이 매 프레임 들었다.
//   같은 셰이더(같은 키워드 조합)면 재질이 달라도 묶음 그리기(SRP 배처)가 끊기지 않는다.
//
// [어떻게]
//   - 재질 값 _TileStripIsWater(0 = 바닥, 1 = 물)로 조각 셰이더 본문을 가른다.
//   - 바닥 본문은 그 숲의 바닥 타일맵 셰이더에 맞춰 재질 키워드로 고른다(물 줄 재질도 같은 키워드를 켜야 같은 조합이 된다):
//       (키워드 없음)            Universal Render Pipeline/2D/Sprite-Lit-Default
//       _TILESTRIP_WINDGUST      Custom/2D/GroundWindGustLit
//       _TILESTRIP_FORESTBREATH  Custom/2D/GroundForestBreathLit
//       _TILESTRIP_LAVAGLOW      Custom/2D/GroundLavaGlowLit
//   - 둘째 · 셋째 패스는 물 셰이더 것 그대로다. 바닥 셰이더들의 그 패스는 Sprite-Lit-Default와 같고 물 것은 거기에 타일 프레임 UV와
//     HDR 세기만 더한 것이라, 바닥 재질에 _TileFrameGrid = 0 · _HDRIntensity = 1을 넣으면(TileRowStripRenderer가 넣는다) 같은 결과다.
//
// [주의 - 원본과 같이 고칠 것]
//   본문은 원본 셰이더(WaterTilemapShader, GroundWindGustLit, GroundForestBreathLit, GroundLavaGlowLit)의 첫 패스에서 그대로 옮긴 것이다
//   (바뀐 것은 월드 위치 보간 값의 이름 stripPositionWS뿐). 지진 복제층 · 로그라이크 · 마을은 원본 셰이더로 그리므로, 원본의 첫 패스를 고치면
//   여기도 똑같이 고쳐야 본편 숲의 바닥 · 물이 다른 곳과 같은 그림이 된다. 연출 계산 자체는 Include/*.hlsl에 있어 양쪽이 함께 바뀐다.
//   이 셰이더는 실행 중에 이름으로 찾아 쓰므로 프로젝트 설정의 항상 포함 셰이더(Always Included Shaders)에 들어 있어야 한다.
Shader "Custom/2D/TileRowStripMerged"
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

        // 0 = 바닥 줄, 1 = 물 줄(TileRowStripRenderer가 넣는다)
        [HideInInspector] _TileStripIsWater("Tile Strip Is Water", Float) = 0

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
            #include "Include/StageAmbienceCommon.hlsl"
            // 바닥 본문이 쓰는 숲 효과(원본 바닥 셰이더와 같은 자리에서 include 한다)
            #if defined(_TILESTRIP_WINDGUST)
            #include "Include/WindGust.hlsl"
            #elif defined(_TILESTRIP_FORESTBREATH)
            #include "Include/ForestBreath.hlsl"
            #elif defined(_TILESTRIP_LAVAGLOW)
            #include "Include/LavaGlow.hlsl"
            #endif

            #pragma vertex LitVertex
            #pragma fragment LitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE
            // 바닥 본문 고르기. 실행 중에 만든 재질만 켜므로 빌드에서 빠지지 않게 multi_compile로 둔다.
            #pragma multi_compile_local _ _TILESTRIP_WINDGUST _TILESTRIP_FORESTBREATH _TILESTRIP_LAVAGLOW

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
                float2 stripPositionWS : TEXCOORD5;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"
            #include "Include/WaterShimmer.hlsl"
            #include "Include/WaterSpores.hlsl"
            #include "Include/WaterBubbles.hlsl"
            #include "Include/WaterMagma.hlsl"
            #include "Include/WaterDepth.hlsl"
            #include "Include/TileFrameAnimation.hlsl"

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
                UNITY_DEFINE_INSTANCED_PROP(float4, _TileFrameGrid)
                UNITY_DEFINE_INSTANCED_PROP(float, _TileStripIsWater)
            UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)

            Varyings LitVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonLitVertex(input);
                o.color = input.color * UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Color) * unity_SpriteColor;
                o.stripPositionWS = TransformObjectToWorld(input.positionOS).xy;

                return o;
            }

            // 물 줄(원본: WaterTilemapShader의 LitFragment)
            half4 WaterFragment(Varyings input)
            {
                // 셰이더 타일 프레임 애니메이션(켠 머티리얼만): 지금 프레임 그림 자리로 UV를 옮긴 뒤 모든 계산에 쓴다.
                input.uv = TileFrameAnimationUV(input.uv, UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _TileFrameGrid));

                half4 color = CommonLitFragment(input, input.color);
                // 연출 판정에 쓰는 텍스처 색(정점색 곱하기 전). CommonLitFragment 안의 같은 읽기와 컴파일러가 하나로 합친다.
                float4 texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);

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
                    float2 centerWS = StageAmbienceTexelCenterWS(input.stripPositionWS, input.uv, MainTexTexelSize());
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
                        float4 magma = ComputeWaterMagma(input.uv, input.stripPositionWS, MainTexTexelSize(), texColor, onCrust);
                        color.rgb = lerp(color.rgb, magma.rgb, magma.a);
                    }

                    // 물(용암) 위 거품(꺼진 스테이지는 그대로)
                    if (bubblesOn && false == onCrust)
                    {
                        float4 bubbles = ComputeWaterBubbles(input.uv, input.stripPositionWS, MainTexTexelSize(), texColor);
                        color.rgb = lerp(color.rgb, bubbles.rgb, bubbles.a);
                    }
                }

                color.rgb *= UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _HDRIntensity);
                return color;
            }

            // 바닥 줄(원본: 그 숲 바닥 타일맵 셰이더의 LitFragment)
            #if defined(_TILESTRIP_WINDGUST)
            // 초록 풀 픽셀인가(흙·꽃·돌·절벽면 제외). 선형 색 기준.
            bool IsGrassColor(half3 _c)
            {
                return _c.g > _c.r * 1.25 && _c.g > _c.b * 1.6 && _c.g > 0.2;
            }

            half4 GroundFragment(Varyings input)
            {
                float2 sampleUV = input.uv;
                bool bent = false;

                if (IsWindGustEnabled())
                {
                    float2 texelCenterWS = StageAmbienceTexelCenterWS(input.stripPositionWS, input.uv, MainTexTexelSize());
                    float gust = SampleWindGustGrass(texelCenterWS);
                    if (gust > 0.0)
                    {
                        float2 texelId = floor(texelCenterWS * StageAmbiencePixelsPerUnit());

                        // 풀잎 = 세로 3텍셀 한 줄. 줄마다 세로 마디를 어긋나게 해서 가로로 줄지어 보이지 않게 한다.
                        float columnHash = WindGustHash21(float2(texelId.x, 17.3));
                        float bladeRow = floor((texelId.y + floor(columnHash * 3.0)) / 3.0);
                        float bladeHash = WindGustHash21(float2(texelId.x, bladeRow) + 31.7);

                        // 풀잎마다 눕기 시작하는 돌풍 세기가 달라, 돌풍이 다가오면 하나둘씩 눕고 지나가면 하나둘씩 일어선다.
                        float bendStart = _WindGustD.y + _WindGustD.z * bladeHash;
                        if (gust > bendStart)
                        {
                            // 누운 풀잎은 바람 위쪽 이웃 텍셀 그림을 가져와 1텍셀 바람 쪽으로 밀린 것처럼 보인다.
                            float2 centerUV = StageAmbienceTexelCenterUV(input.uv, MainTexTexelSize());
                            float windSide = _WindGustA.x >= 0.0 ? 1.0 : -1.0;
                            float2 sourceUV = centerUV - float2(MainTexTexelSize().x * windSide, 0.0);
                            half4 destination = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, centerUV);
                            half4 source = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sourceUV);
                            bool sourceOk = source.a < 0.5h || IsGrassColor(source.rgb);
                            bool destinationOk = destination.a < 0.5h || IsGrassColor(destination.rgb);
                            if (sourceOk && destinationOk)
                            {
                                sampleUV = sourceUV;
                                bent = true;
                            }
                        }
                    }
                }

                half4 main = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sampleUV);
                // 누운 풀잎은 빛을 받는 면이 보여 조금 밝아진다(풀색 자체의 무늬는 그대로).
                if (bent && main.a > 0.5h && IsGrassColor(main.rgb))
                {
                    main.rgb *= 1.0h + (half)_WindGustC.x;
                }

                // 이하 Lit2DCommon.CommonLitFragment와 같다(albedo만 위에서 바꾼 값을 쓴다).
                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;

                InitializeSurfaceData(main.rgb, main.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

            #if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                surfaceData.normalWS = input.normalWS;
            #endif

                return CombinedShapeLightShared(surfaceData, inputData);
            }
            #elif defined(_TILESTRIP_FORESTBREATH)
            half4 GroundFragment(Varyings input)
            {
                half4 main = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);

                // 이하 Lit2DCommon.CommonLitFragment와 같다.
                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;

                InitializeSurfaceData(main.rgb, main.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

            #if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                surfaceData.normalWS = input.normalWS;
            #endif

                half4 result = CombinedShapeLightShared(surfaceData, inputData);

                // 숲의 숨결(물결이 없으면 그대로). 조명이 끝난 색 위에 달빛을 더한다.
                if (IsForestBreathActive() && main.a > 0.5h)
                {
                    float ppu = StageAmbiencePixelsPerUnit();
                    float2 centerWS = StageAmbienceTexelCenterWS(input.stripPositionWS, input.uv, MainTexTexelSize());
                    // 땅 전체가 물결을 따라 아주 옅게 물든다.
                    result.rgb += (half3)(_ForestBreathColor.rgb * (SampleForestBreath(centerWS) * _ForestBreathE.z));
                    // 물결 앞머리를 따라 이슬 반짝임
                    if (_ForestBreathE.w > 0.0)
                    {
                        float2 glint = ForestBreathGlint(floor(centerWS * ppu), max(floor(_ForestBreathF.x), 4.0), ppu, _ForestBreathE.w, _ForestBreathF.y, 5.3);
                        if (glint.x > 0.0)
                        {
                            result.rgb = lerp(result.rgb, (half3)(_ForestBreathColor.rgb * lerp(1.0, _ForestBreathF.z, glint.x)), (half)glint.x);
                        }
                        else if (glint.y > 0.0)
                        {
                            result.rgb = lerp(result.rgb, (half3)_ForestBreathColor.rgb, (half)(glint.y * glint.y * 0.35));
                        }
                    }
                }

                return result;
            }
            #elif defined(_TILESTRIP_LAVAGLOW)
            half4 GroundFragment(Varyings input)
            {
                half4 main = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);

                // 이하 Lit2DCommon.CommonLitFragment와 같고, 조명까지 끝난 색에 용암 빛을 더한다.
                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;

                InitializeSurfaceData(main.rgb, main.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

            #if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                surfaceData.normalWS = input.normalWS;
            #endif

                half4 lit = CombinedShapeLightShared(surfaceData, inputData);
                if (IsLavaGlowEnabled())
                {
                    float2 texelCenterWS = StageAmbienceTexelCenterWS(input.stripPositionWS, input.uv, MainTexTexelSize());
                    lit.rgb = ApplyLavaGlow(lit.rgb, texelCenterWS);
                }
                return lit;
            }
            #else
            half4 GroundFragment(Varyings input)
            {
                return CommonLitFragment(input, input.color);
            }
            #endif

            half4 LitFragment(Varyings input) : SV_Target
            {
                if (UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _TileStripIsWater) > 0.5)
                {
                    return WaterFragment(input);
                }

                return GroundFragment(input);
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
                UNITY_DEFINE_INSTANCED_PROP(float4, _TileFrameGrid)
                UNITY_DEFINE_INSTANCED_PROP(float, _TileStripIsWater)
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
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"
            #include "Include/TileFrameAnimation.hlsl"
          
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            // NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
            UNITY_INSTANCING_BUFFER_START(UnityPerMaterial)
                UNITY_DEFINE_INSTANCED_PROP(half4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _HDRIntensity)
                UNITY_DEFINE_INSTANCED_PROP(float4, _TileFrameGrid)
                UNITY_DEFINE_INSTANCED_PROP(float, _TileStripIsWater)
            UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Color) * unity_SpriteColor;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                // 셰이더 타일 프레임 애니메이션(켠 머티리얼만): 지금 프레임 그림 자리로 UV를 옮긴 뒤 모든 계산에 쓴다.
                input.uv = TileFrameAnimationUV(input.uv, UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _TileFrameGrid));
                half4 color = CommonUnlitFragment(input, input.color);
                color.rgb *= UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _HDRIntensity);
                return color;
            }
            ENDHLSL
        }
    }
}
