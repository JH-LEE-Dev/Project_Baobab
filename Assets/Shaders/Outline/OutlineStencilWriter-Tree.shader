Shader "Custom/OutlineStencilWriter-Tree"
{
     Properties
    {
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        _OutlineColor("Outline Color", Color) = (0, 0, 0, 1)
        _OutlineWidth("Outline Width", Float) = 1
        _OutlineExpand("Outline Quad Expand (Pixels)", Float) = 1

        [Header(Wind Sway)]
        _EnableWindSway("Enable Wind Sway", Float) = 0
        _SwayPositionAmplitude("Sway Position Amplitude", Float) = 0.03
        _SwayRotationAmplitude("Sway Rotation Amplitude", Float) = 1.25
        _SwayMainSpeed("Sway Main Speed", Float) = 0.55
        _SwayDetailSpeed("Sway Detail Speed", Float) = 1.45
        _SwayDetailWeight("Sway Detail Weight", Float) = 0.35
    }

    SubShader
    {
        Tags 
        { 
            "RenderType" = "Transparent" 
            "Queue" = "Transparent" 
            "RenderPipeline" = "UniversalPipeline" 
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Stencil
        {
            Ref 32
            // 64번 비트(반투명 나무 밑동 가림 마스크)는 남긴다. 나머지 비트는 예전처럼 32로 덮어쓴다.
            WriteMask 191
            Comp Always
            Pass Replace
        }

        Pass
        {
            ColorMask 0

            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Include/PixelOutline.hlsl"
            #include "../Include/TreeWindSway.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float2 baseWorldPos : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            UNITY_INSTANCING_BUFFER_START(UnityPerMaterial)
                UNITY_DEFINE_INSTANCED_PROP(half4, _BaseColor)
                UNITY_DEFINE_INSTANCED_PROP(half4, _OutlineColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _OutlineWidth)
                UNITY_DEFINE_INSTANCED_PROP(float, _OutlineExpand)
                UNITY_DEFINE_INSTANCED_PROP(float, _EnableWindSway)
                UNITY_DEFINE_INSTANCED_PROP(float, _SwayPositionAmplitude)
                UNITY_DEFINE_INSTANCED_PROP(float, _SwayRotationAmplitude)
                UNITY_DEFINE_INSTANCED_PROP(float, _SwayMainSpeed)
                UNITY_DEFINE_INSTANCED_PROP(float, _SwayDetailSpeed)
                UNITY_DEFINE_INSTANCED_PROP(float, _SwayDetailWeight)
            UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                // 아트가 스프라이트 경계에 닿아 있어도 아웃라인이 잘리지 않도록 쿼드를 바깥으로 넓힌다.
                // 쿼드 확장을 먼저 하고 sway 를 둘 다에 같이 적용해야
                // 흔들려도 여백과 원본의 관계가 유지된다.
                float3 basePositionOS = IN.positionOS.xyz;
                float3 expandedPositionOS = ExpandOutlineQuad(
                    basePositionOS, UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _OutlineExpand));

                // Wind Sway 버텍스 변위
                float3 objectPivotWorldPos = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
                float enableWindSway = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _EnableWindSway);
                float swayPositionAmplitude = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _SwayPositionAmplitude);
                float swayRotationAmplitude = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _SwayRotationAmplitude);
                float swayMainSpeed = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _SwayMainSpeed);
                float swayDetailSpeed = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _SwayDetailSpeed);
                float swayDetailWeight = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _SwayDetailWeight);

                float3 swayedPos = ApplyWindSway(
                    expandedPositionOS, objectPivotWorldPos,
                    enableWindSway, swayPositionAmplitude, swayRotationAmplitude,
                    swayMainSpeed, swayDetailSpeed, swayDetailWeight);
                float3 swayedBasePos = ApplyWindSway(
                    basePositionOS, objectPivotWorldPos,
                    enableWindSway, swayPositionAmplitude, swayRotationAmplitude,
                    swayMainSpeed, swayDetailSpeed, swayDetailWeight);

                OUT.positionHCS = TransformObjectToHClip(swayedPos);
                OUT.worldPos = TransformObjectToWorld(swayedPos);
                OUT.baseWorldPos = TransformObjectToWorld(swayedBasePos).xy;
                OUT.uv = IN.uv; // 2D SRP Batcher 호환을 위해 TRANSFORM_TEX 제거
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float ppu = PIXEL_OUTLINE_PPU;
                float2 worldPos = IN.worldPos.xy;
                float2 baseWorldPos = IN.baseWorldPos;

                // 1. 월드 좌표 스냅 (IsometricShadowURP 방식)
                //    스냅은 실제 프래그먼트 위치 기준, UV 복원은 쿼드를 넓히기 전 좌표 기준이다.
                float2 snappedWorldPos = (floor(worldPos * ppu) + 0.5) / ppu;
                // 칸 중심이 텍셀 경계에 정확히 걸리는 자리(짝수 배율에서 반 칸에 놓인 스프라이트)에서도 한쪽 텍셀로 고르게 읽도록 1/300칸 비켜 읽는다.
                float2 worldDelta = snappedWorldPos - baseWorldPos + (1.0 / 300.0) / ppu;

                float2 dx_wp = ddx(baseWorldPos);
                float2 dy_wp = ddy(baseWorldPos);
                float2 dx_uv = ddx(IN.uv);
                float2 dy_uv = ddy(IN.uv);

                float det = dx_wp.x * dy_wp.y - dx_wp.y * dy_wp.x;
                float2 snappedUV = IN.uv;

                // 2. 결정자(det)를 이용한 UV 보정
                if (abs(det) > 1e-8)
                {
                    float2 uvDelta = (worldDelta.x * (dy_wp.y * dx_uv - dy_wp.x * dy_uv) +
                                      worldDelta.y * (dx_wp.x * dy_uv - dx_wp.y * dx_uv)) / det;
                    snappedUV += uvDelta;
                }

                // 3. 메인 컬러 샘플링
                half4 mainColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, snappedUV) * UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _BaseColor);

                // 넓혀서 생긴 여백은 텍스처 바깥이므로 비어 있는 것으로 취급한다.
                mainColor.a *= InsideSpriteUV(snappedUV);
                
                // 4. 아웃라인 로직 (PPU 단위의 인접 픽셀 샘플링)
                float2 uvOffset_X = 0;
                float2 uvOffset_Y = 0;

                if (abs(det) > 1e-8)
                {
                    float one_over_ppu = 1.0 / ppu;
                    // 월드 공간에서 1픽셀(1/ppu) 이동에 해당하는 UV 오프셋 계산
                    uvOffset_X = (one_over_ppu * (dy_wp.y * dx_uv - dy_wp.x * dy_uv)) / det;
                    uvOffset_Y = (one_over_ppu * (dx_wp.x * dy_uv - dx_wp.y * dx_uv)) / det;
                }

                float outlineWidth = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _OutlineWidth);
                float2 finalOffset_X = uvOffset_X * outlineWidth;
                float2 finalOffset_Y = uvOffset_Y * outlineWidth;

                half alphaUp = SampleOutlineAlpha(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), snappedUV + finalOffset_Y);
                half alphaDown = SampleOutlineAlpha(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), snappedUV - finalOffset_Y);
                half alphaLeft = SampleOutlineAlpha(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), snappedUV - finalOffset_X);
                half alphaRight = SampleOutlineAlpha(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), snappedUV + finalOffset_X);
                half alphaUpLeft = SampleOutlineAlpha(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), snappedUV + finalOffset_Y - finalOffset_X);
                half alphaUpRight = SampleOutlineAlpha(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), snappedUV + finalOffset_Y + finalOffset_X);
                half alphaDownLeft = SampleOutlineAlpha(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), snappedUV - finalOffset_Y - finalOffset_X);
                half alphaDownRight = SampleOutlineAlpha(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), snappedUV - finalOffset_Y + finalOffset_X);
                
                half outlineAlpha = max(max(max(alphaUp, alphaDown), max(alphaLeft, alphaRight)), 
                                        max(max(alphaUpLeft, alphaUpRight), max(alphaDownLeft, alphaDownRight)));

                if (mainColor.a < 0.1 && outlineAlpha > 0.1)
                {
                    return UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _OutlineColor);
                }

                discard;
                return half4(0, 0, 0, 0);
            }
            ENDHLSL
        }
    }
}
