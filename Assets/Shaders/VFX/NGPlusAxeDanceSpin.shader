Shader "Custom/VFX/NGPlusAxeDanceSpin"
{
    // 새 게임+ 도끼군무의 도는 도끼. 옆모습 그림(scale2x로 8배 키운 것)을 회전면의 두 축에 눕혀 월드 32PPU 칸에 다시 찍는다.
    // 64x64칸 사각형. d0 = (자루→머리 축 x, y, 등→날 축 x, y) y 아래 좌표, d1.xy = 가운데(월드 픽셀).
    // 도끼 스프라이트처럼 2D 조명을 받는다. 1칸 아래에는 얇은 두께 그림자를 둔다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _EdgeColor ("Edge", Color) = (0.227, 0.063, 0.063, 1)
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

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            half4 _EdgeColor;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float4 d0 : TEXCOORD0;
            float4 d1 : TEXCOORD1;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 worldPos : TEXCOORD0;
            float4 d0 : TEXCOORD1;
            float4 d1 : TEXCOORD2;
            half2 lightingUV : TEXCOORD3;
        };

        Varyings vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            o.positionCS = TransformObjectToHClip(input.positionOS);
            o.worldPos = TransformObjectToWorld(input.positionOS).xy;
            o.lightingUV = half2(ComputeScreenPos(o.positionCS / o.positionCS.w).xy);
            o.d0 = input.d0;
            o.d1 = input.d1;
            return o;
        }

        // 칸의 가운데에서 잰 (x, y 아래)를 그림 자리로 되돌려 읽는다
        half4 ReadAxe(float2 offset, float4 axes)
        {
            float2 h = axes.xy;
            float2 b = axes.zw;
            float det = h.x * b.y - h.y * b.x;
            float u = (offset.x * b.y - offset.y * b.x) / det;
            float v = (h.x * offset.y - h.y * offset.x) / det;
            if (abs(u) > 15.5 || abs(v) > 15.5) return half4(0.0h, 0.0h, 0.0h, 0.0h);
            float2 texel = floor((float2(u, v) + 16.0) * 8.0) + 0.5;
            return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, float2(texel.x / 256.0, 1.0 - texel.y / 256.0), 0);
        }

        half4 AxeColor(Varyings input)
        {
            float2 cell = floor(input.worldPos * 32.0) + 0.5;
            float2 offset = float2(cell.x - input.d1.x, input.d1.y - cell.y);
            half4 color = ReadAxe(offset, input.d0);
            if (color.a >= 0.5h) return half4(color.rgb, 1.0h);
            half4 below = ReadAxe(offset - float2(0.0, 1.0), input.d0);
            if (below.a >= 0.5h) return half4(_EdgeColor.rgb, 1.0h);
            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusAxeDanceSpin2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            half4 frag(Varyings input) : SV_Target
            {
                half4 color = AxeColor(input);
                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(color.rgb, color.a, half4(1.0h, 1.0h, 1.0h, 1.0h), half3(0.0h, 0.0h, 1.0h), surfaceData);
                InitializeInputData(float2(0.0, 0.0), input.lightingUV, inputData);
                return CombinedShapeLightShared(surfaceData, inputData);
            }
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusAxeDanceSpinForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            half4 frag(Varyings input) : SV_Target
            {
                return AxeColor(input);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
