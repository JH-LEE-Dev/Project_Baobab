// 원목(LogItem)의 몸통과 외곽선 고리가 함께 쓰는 셰이더. 몸통 셰이더(Custom-Sprite-Default_LogItem)에 고리 셰이더(OutlineRing_LogItem)의
// 그리기를 재질 값으로 켜는 가지로 넣은 것이다. 본편에서만 쓴다(LogItem.ApplyRingMergeMaterials가 재질을 바꿔 끼운다).
//
// [왜]
//   원목 하나는 고리 렌더러(몸통보다 정렬 순서 한 칸 앞)와 몸통 렌더러를 차례로 그린다. 두 셰이더가 달라 원목마다 셰이더를 두 번 갈아
//   끼워, 원목이 수백 개 깔린 프레임에는 그리기 사건의 70 ~ 80%가 이 번갈아 그리기였다. 같은 셰이더면 재질이 달라도 묶음 그리기(SRP 배처)가
//   끊기지 않는다.
//
// [어떻게]
//   - 재질 값 _LogRing(0 = 몸통, 1 = 고리)으로 첫 패스(Universal2D)의 본문을 가른다. 고리는 조명 없이 외곽선 색을 그대로 칠한다
//     (원본 고리 셰이더는 조명 태그가 없는 패스라 2D 렌더러가 같은 차례에 조명 없이 그렸다).
//   - 고리 재질은 정점에서 스프라이트 뒤집기를 적용하지 않는다(원본 고리 셰이더와 같게).
//   - 스텐실은 몸통 것 그대로다(32번 비트를 0으로). 재질마다 스텐실 상태를 다르게 주면 묶음이 끊기므로 고리 픽셀도 그 비트를 지운다.
//     원본 고리 셰이더는 스텐실을 건드리지 않았으므로, 스텐실 방식 외곽선(OutlineWriter 계열)이 켜진 다른 물체와 원목 고리가 겹치고
//     정렬 값이 맞물릴 때 그 물체의 외곽선이 고리 픽셀 위에 덧칠되지 않게 된다(몸통 자리에서는 원래도 덧칠되지 않는다).
//   - 둘째(NormalsRendering) · 셋째(UniversalForward) 패스에서 고리 재질은 아무것도 그리지 않는다(원본 고리 셰이더에 없는 패스).
//   - 세 패스의 재질 상수 묶음(UnityPerMaterial)은 같은 목록이어야 한다. 크기가 다르면 묶음 그리기를 타지 못한다.
//
// [주의 - 원본과 같이 고칠 것]
//   본문은 원본 셰이더 둘의 것을 그대로 옮긴 것이다(고리 쪽은 텍스처 이름 _BaseMap을 _MainTex로만 바꿈). 로그라이크와 재단용 원목은
//   원본 셰이더로 그리므로, 원본을 고치면 여기도 똑같이 고쳐야 본편 원목이 같은 그림이 된다.
//   이 셰이더는 실행 중에 이름으로 찾아 쓰므로 프로젝트 설정의 항상 포함 셰이더(Always Included Shaders)에 들어 있어야 한다.
Shader "Custom/2D/LogItemBodyRingMerged"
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

        [Header(Shiny Settings)]
        [HDR] _ShinyColor("Shiny Color", Color) = (1, 1, 1, 0.5)
        _ShinyWidth("Shiny Width", Range(0.01, 1.0)) = 0.2
        _ShinySoftness("Shiny Softness", Range(0.01, 1.0)) = 0.1
        _ShinyAngle("Shiny Angle", Range(0, 360)) = 45.0
        _ShinyDuration("Shiny Duration", Float) = 1.0
        _ShinyDelay("Shiny Delay", Float) = 0.5
        [MaterialToggle] _ShinyEnabled("Shiny Enabled", Float) = 0

        // 외곽선 고리(원본: OutlineRing_LogItem). _LogRing: 0 = 몸통, 1 = 고리
        [HideInInspector] _LogRing("Log Ring", Float) = 0
        _BaseColor("Ring Base Color", Color) = (1, 1, 1, 1)
        [HDR] _OutlineColor("Outline Color", Color) = (0, 0, 0, 1)
        _OutlineWidth("Outline Width", Float) = 1
    }

    SubShader
    {
        Tags {"Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        Stencil
        {
            Ref 0
            WriteMask 32
            Comp Always
            Pass Replace
        }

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
                float3 worldPos    : TEXCOORD7;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            // NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
            UNITY_INSTANCING_BUFFER_START(UnityPerMaterial)
                UNITY_DEFINE_INSTANCED_PROP(half4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(half4, _ShinyColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyWidth)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinySoftness)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyAngle)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyDuration)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyDelay)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyEnabled)
                UNITY_DEFINE_INSTANCED_PROP(float, _LogRing)
                UNITY_DEFINE_INSTANCED_PROP(half4, _BaseColor)
                UNITY_DEFINE_INSTANCED_PROP(half4, _OutlineColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _OutlineWidth)
            UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)

            Varyings LitVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                // 고리 셰이더는 스프라이트 뒤집기를 적용하지 않는다
                if (UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _LogRing) < 0.5)
                {
                    input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                }

                float3 pivotWorldPos = TransformObjectToWorld(float3(0,0,0));
                float floatingOffset = (pivotWorldPos.x + pivotWorldPos.y) * 10.0;
                float floatOffset = sin(_Time.y * 2.5 + floatingOffset) * (1.0 / 32.0);
                input.positionOS.y += floatOffset;

                Varyings o = CommonLitVertex(input);
                o.worldPos = TransformObjectToWorld(input.positionOS);
                o.color = input.color * UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Color) * unity_SpriteColor;

                return o;
            }

            // ---- 외곽선 고리(원본: OutlineRing_LogItem) ----
            // 주어진 행렬식으로 예전 셰이더와 같은 순서의 계산을 해서 (자기 알파, 둘레 여덟 칸의 최대 알파)를 돌려준다
            half2 SampleRing(float det, float2 uv, float2 worldDelta, float2 dx_wp, float2 dy_wp, float2 dx_uv, float2 dy_uv, half baseAlpha, float outlineWidth)
            {
                float ppu = 32.0;
                float2 snappedUV = uv;

                if (abs(det) > 1e-8)
                {
                    float2 uvDelta = (worldDelta.x * (dy_wp.y * dx_uv - dy_wp.x * dy_uv) +
                                      worldDelta.y * (dx_wp.x * dy_uv - dx_wp.y * dx_uv)) / det;
                    snappedUV += uvDelta;
                }

                half mainAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, snappedUV).a * baseAlpha;

                float2 uvOffset_X = 0;
                float2 uvOffset_Y = 0;

                if (abs(det) > 1e-8)
                {
                    float one_over_ppu = 1.0 / ppu;
                    uvOffset_X = (one_over_ppu * (dy_wp.y * dx_uv - dy_wp.x * dy_uv)) / det;
                    uvOffset_Y = (one_over_ppu * (dx_wp.x * dy_uv - dx_wp.y * dx_uv)) / det;
                }

                float2 finalOffset_X = uvOffset_X * outlineWidth;
                float2 finalOffset_Y = uvOffset_Y * outlineWidth;

                half alphaUp = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, snappedUV + finalOffset_Y).a;
                half alphaDown = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, snappedUV - finalOffset_Y).a;
                half alphaLeft = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, snappedUV - finalOffset_X).a;
                half alphaRight = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, snappedUV + finalOffset_X).a;
                half alphaUpLeft = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, snappedUV + finalOffset_Y - finalOffset_X).a;
                half alphaUpRight = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, snappedUV + finalOffset_Y + finalOffset_X).a;
                half alphaDownLeft = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, snappedUV - finalOffset_Y - finalOffset_X).a;
                half alphaDownRight = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, snappedUV - finalOffset_Y + finalOffset_X).a;

                half outlineAlpha = max(max(max(alphaUp, alphaDown), max(alphaLeft, alphaRight)),
                                        max(max(alphaUpLeft, alphaUpRight), max(alphaDownLeft, alphaDownRight)));

                return half2(mainAlpha, outlineAlpha);
            }

            half4 RingFragment(Varyings IN)
            {
                float ppu = 32.0;
                float2 worldPos = IN.worldPos.xy;

                float2 snappedWorldPos = (floor(worldPos * ppu) + 0.5) / ppu;
                // 칸 중심이 텍셀 경계에 정확히 걸리는 자리(짝수 배율에서 반 칸에 놓인 스프라이트)에서도 한쪽 텍셀로 고르게 읽도록 1/300칸 비켜 읽는다.
                float2 worldDelta = snappedWorldPos - worldPos + (1.0 / 300.0) / ppu;

                float2 dx_wp = ddx(worldPos);
                float2 dy_wp = ddy(worldPos);
                float2 dx_uv = ddx(IN.uv);
                float2 dy_uv = ddy(IN.uv);

                half baseAlpha = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _BaseColor).a;
                float outlineWidth = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _OutlineWidth);

                // 작성기(OutlineWriter_LogItem)의 행렬식 식. 둘째 항이 dx_wp.x 인 것까지 그대로 둔다(돌아간 원목에서 찍히던 자리를 맞추려고)
                float detWriter = dx_wp.x * dy_wp.y - dx_wp.y * dx_wp.x;
                // 외곽선 셰이더(OutlineShader_LogItem)와 몸통의 행렬식 식
                float detOutline = dx_wp.x * dy_wp.y - dx_wp.y * dy_wp.x;

                half2 writer = SampleRing(detWriter, IN.uv, worldDelta, dx_wp, dy_wp, dx_uv, dy_uv, baseAlpha, outlineWidth);
                half2 outline = SampleRing(detOutline, IN.uv, worldDelta, dx_wp, dy_wp, dx_uv, dy_uv, baseAlpha, outlineWidth);

                bool bWriterRing = writer.x < 0.1 && writer.y > 0.1;
                bool bOutlineRing = outline.x < 0.1 && outline.y > 0.1;
                // 몸통은 알파 0.01 이상인 자리에 그려지며 예전에는 그 자리의 스텐실을 지웠다
                bool bBodyCovers = outline.x >= 0.01;

                if (bWriterRing && bOutlineRing && false == bBodyCovers)
                {
                    return UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _OutlineColor);
                }

                discard;
                return half4(0, 0, 0, 0);
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                if (UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _LogRing) > 0.5)
                {
                    return RingFragment(input);
                }

                float ppu = 32.0;
                float2 worldPos = input.worldPos.xy;

                float2 snappedWorldPos = (floor(worldPos * ppu) + 0.5) / ppu;
                // 칸 중심이 텍셀 경계에 정확히 걸리는 자리(짝수 배율에서 반 칸에 놓인 스프라이트)에서도 한쪽 텍셀로 고르게 읽도록 1/300칸 비켜 읽는다.
                float2 worldDelta = snappedWorldPos - worldPos + (1.0 / 300.0) / ppu;

                float2 dx_wp = ddx(worldPos);
                float2 dy_wp = ddy(worldPos);
                float2 dx_uv = ddx(input.uv);
                float2 dy_uv = ddy(input.uv);

                float det = dx_wp.x * dy_wp.y - dx_wp.y * dy_wp.x;
                if (abs(det) > 1e-8)
                {
                    float2 uvDelta = (worldDelta.x * (dy_wp.y * dx_uv - dy_wp.x * dy_uv) +
                                      worldDelta.y * (dx_wp.x * dy_uv - dx_wp.y * dx_uv)) / det;
                    input.uv += uvDelta;
                }

                half4 color = CommonLitFragment(input, input.color);
                clip(color.a - 0.01);

                // Shiny effect (셰이더 내부 시간 기반, GPU 인스턴싱 호환)
                float shinyDuration = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyDuration);
                float shinyDelay = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyDelay);
                float totalCycle = shinyDuration + shinyDelay;
                float3 pivotPos = float3(UNITY_MATRIX_M[0][3], UNITY_MATRIX_M[1][3], UNITY_MATRIX_M[2][3]);
                float phaseOffset = frac((pivotPos.x + pivotPos.y) * 0.37);
                float shinyTime = fmod(_Time.y + phaseOffset * totalCycle, totalCycle);
                float shinyLocation = lerp(-1.0, 2.0, saturate(shinyTime / shinyDuration));

                float shinyAngle = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyAngle);
                float rad = shinyAngle * 0.01745329;
                float sinA = sin(rad);
                float cosA = cos(rad);
                float2 centeredUV = input.uv - 0.5;
                float2 rotatedUV = float2(centeredUV.x * cosA - centeredUV.y * sinA,
                                           centeredUV.x * sinA + centeredUV.y * cosA) + 0.5;
                float dist = abs(rotatedUV.x - shinyLocation);
                float shinyWidth = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyWidth);
                float shinySoftness = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinySoftness);
                float glow = smoothstep(shinyWidth, shinyWidth - shinySoftness, dist);
                half4 shinyColor = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyColor);
                float shinyEnabled = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyEnabled);
                color.rgb += shinyColor.rgb * glow * shinyColor.a * color.a * shinyEnabled;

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
                float3  worldPos        : TEXCOORD7;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            // NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
            UNITY_INSTANCING_BUFFER_START(UnityPerMaterial)
                UNITY_DEFINE_INSTANCED_PROP(half4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(half4, _ShinyColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyWidth)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinySoftness)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyAngle)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyDuration)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyDelay)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyEnabled)
                UNITY_DEFINE_INSTANCED_PROP(float, _LogRing)
                UNITY_DEFINE_INSTANCED_PROP(half4, _BaseColor)
                UNITY_DEFINE_INSTANCED_PROP(half4, _OutlineColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _OutlineWidth)
            UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                float3 pivotWorldPos = TransformObjectToWorld(float3(0,0,0));
                float floatingOffset = (pivotWorldPos.x + pivotWorldPos.y) * 10.0;
                float floatOffset = sin(_Time.y * 2.5 + floatingOffset) * (1.0 / 32.0);
                input.positionOS.y += floatOffset;

                Varyings o = CommonNormalsVertex(input);
                o.worldPos = TransformObjectToWorld(input.positionOS);
                o.color = input.color * UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Color) * unity_SpriteColor;

                return o;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                // 고리 재질은 이 패스에서 그리지 않는다(원본 고리 셰이더에 없는 패스)
                if (UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _LogRing) > 0.5)
                {
                    discard;
                }

                float ppu = 32.0;
                float2 worldPos = input.worldPos.xy;

                float2 snappedWorldPos = (floor(worldPos * ppu) + 0.5) / ppu;
                // 칸 중심이 텍셀 경계에 정확히 걸리는 자리(짝수 배율에서 반 칸에 놓인 스프라이트)에서도 한쪽 텍셀로 고르게 읽도록 1/300칸 비켜 읽는다.
                float2 worldDelta = snappedWorldPos - worldPos + (1.0 / 300.0) / ppu;

                float2 dx_wp = ddx(worldPos);
                float2 dy_wp = ddy(worldPos);
                float2 dx_uv = ddx(input.uv);
                float2 dy_uv = ddy(input.uv);

                float det = dx_wp.x * dy_wp.y - dx_wp.y * dy_wp.x;
                if (abs(det) > 1e-8)
                {
                    float2 uvDelta = (worldDelta.x * (dy_wp.y * dx_uv - dy_wp.x * dy_uv) +
                                      worldDelta.y * (dx_wp.x * dy_uv - dx_wp.y * dx_uv)) / det;
                    input.uv += uvDelta;
                }

                half4 color = CommonNormalsFragment(input, input.color);
                clip(color.a - 0.01);
                return color;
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
                float3 worldPos : TEXCOORD7;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"
          
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            // NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
            UNITY_INSTANCING_BUFFER_START(UnityPerMaterial)
                UNITY_DEFINE_INSTANCED_PROP(half4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(half4, _ShinyColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyWidth)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinySoftness)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyAngle)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyDuration)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyDelay)
                UNITY_DEFINE_INSTANCED_PROP(float, _ShinyEnabled)
                UNITY_DEFINE_INSTANCED_PROP(float, _LogRing)
                UNITY_DEFINE_INSTANCED_PROP(half4, _BaseColor)
                UNITY_DEFINE_INSTANCED_PROP(half4, _OutlineColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _OutlineWidth)
            UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                float3 pivotWorldPos = TransformObjectToWorld(float3(0,0,0));
                float floatingOffset = (pivotWorldPos.x + pivotWorldPos.y) * 10.0;
                float floatOffset = sin(_Time.y * 2.5 + floatingOffset) * (1.0 / 32.0);
                input.positionOS.y += floatOffset;

                Varyings o = CommonUnlitVertex(input);
                o.worldPos = TransformObjectToWorld(input.positionOS);
                o.color = input.color * UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Color) * unity_SpriteColor;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                // 고리 재질은 이 패스에서 그리지 않는다(원본 고리 셰이더에 없는 패스)
                if (UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _LogRing) > 0.5)
                {
                    discard;
                }

                float ppu = 32.0;
                float2 worldPos = input.worldPos.xy;

                float2 snappedWorldPos = (floor(worldPos * ppu) + 0.5) / ppu;
                // 칸 중심이 텍셀 경계에 정확히 걸리는 자리(짝수 배율에서 반 칸에 놓인 스프라이트)에서도 한쪽 텍셀로 고르게 읽도록 1/300칸 비켜 읽는다.
                float2 worldDelta = snappedWorldPos - worldPos + (1.0 / 300.0) / ppu;

                float2 dx_wp = ddx(worldPos);
                float2 dy_wp = ddy(worldPos);
                float2 dx_uv = ddx(input.uv);
                float2 dy_uv = ddy(input.uv);

                float det = dx_wp.x * dy_wp.y - dx_wp.y * dy_wp.x;
                if (abs(det) > 1e-8)
                {
                    float2 uvDelta = (worldDelta.x * (dy_wp.y * dx_uv - dy_wp.x * dy_uv) +
                                      worldDelta.y * (dx_wp.x * dy_uv - dx_wp.y * dx_uv)) / det;
                    input.uv += uvDelta;
                }

                half4 color = CommonUnlitFragment(input, input.color);

                // Shiny effect (셰이더 내부 시간 기반, GPU 인스턴싱 호환)
                float shinyDuration = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyDuration);
                float shinyDelay = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyDelay);
                float totalCycle = shinyDuration + shinyDelay;
                float3 pivotPos = float3(UNITY_MATRIX_M[0][3], UNITY_MATRIX_M[1][3], UNITY_MATRIX_M[2][3]);
                float phaseOffset = frac((pivotPos.x + pivotPos.y) * 0.37);
                float shinyTime = fmod(_Time.y + phaseOffset * totalCycle, totalCycle);
                float shinyLocation = lerp(-1.0, 2.0, saturate(shinyTime / shinyDuration));

                float shinyAngle = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyAngle);
                float rad = shinyAngle * 0.01745329;
                float sinA = sin(rad);
                float cosA = cos(rad);
                float2 centeredUV = input.uv - 0.5;
                float2 rotatedUV = float2(centeredUV.x * cosA - centeredUV.y * sinA,
                                           centeredUV.x * sinA + centeredUV.y * cosA) + 0.5;
                float dist = abs(rotatedUV.x - shinyLocation);
                float shinyWidth = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyWidth);
                float shinySoftness = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinySoftness);
                float glow = smoothstep(shinyWidth, shinyWidth - shinySoftness, dist);
                half4 shinyColor = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyColor);
                float shinyEnabled = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ShinyEnabled);
                color.rgb += shinyColor.rgb * glow * shinyColor.a * color.a * shinyEnabled;

                return color;
            }
            ENDHLSL
        }
    }
}