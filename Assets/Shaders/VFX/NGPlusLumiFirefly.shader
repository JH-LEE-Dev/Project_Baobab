Shader "Custom/VFX/NGPlusLumiFirefly"
{
    // 32PPU 격자에서 발광 구체의 음영과 가장자리의 픽셀 농도를 계산한다.
    // _Body = (중심 x, y, 밝기, 반지름), _BodyShape = (회전 cos, sin, 늘어남, 비대칭).
    // _Cells[i] = (잔상 중심 x, y, 경과 시간 비율, 본체와의 거리 비율).
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorBody ("Body", Color) = (1, 0.94, 0.66, 1)
        _ColorWhite ("Highlight", Color) = (1, 0.98, 0.9, 1)
        _ColorTrail ("Trail Gold", Color) = (1, 0.81, 0.51, 1)
        _BodyGlow ("Body Glow (HDR)", Float) = 3.6
        _TrailGlow ("Trail Glow (HDR)", Float) = 2.7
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

        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        #define MAX_CELLS 16

        CBUFFER_START(UnityPerMaterial)
            half4 _ColorBody;
            half4 _ColorWhite;
            half4 _ColorTrail;
            float _BodyGlow;
            float _TrailGlow;
            float _Ppu;
        CBUFFER_END

        // 렌더러별 값(MaterialPropertyBlock)
        float4 _Body;
        float4 _BodyShape;
        float4 _Cells[MAX_CELLS];
        float _CellCount;

        #include "../Include/NGPlusPixelFx.hlsl"

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            if (_Body.w <= 0.0) return 0.0h;

            float2 pixelCenter = floor(input.worldPos * _Ppu) + 0.5;
            float2 offset = (pixelCenter - _Body.xy) / _Body.w;
            float2 axis = _BodyShape.xy;
            float2 local = float2(dot(offset, axis), dot(offset, float2(-axis.y, axis.x)));
            // 아주 작은 비대칭과 타원 변형을 회전시켜 외곽이 한쪽씩 부드럽게 일렁인다.
            local.x -= _BodyShape.w * local.y * local.y;
            local *= float2(1.0 - _BodyShape.z, 1.0 + _BodyShape.z);
            float radiusSq = dot(local, local);
            float coverage = 1.0 - smoothstep(0.50, 1.61, radiusSq);
            float halo = (1.0 - smoothstep(0.85, 3.15, radiusSq)) * 0.18;

            // 위쪽에서 비추는 구면의 법선을 사용해 심지와 가장자리 사이에 얕은 명암을 준다.
            float surfaceZ = sqrt(saturate(1.0 - radiusSq));
            float light = saturate(dot(float3(offset, surfaceZ), float3(-0.32, 0.40, 0.86)));
            float highlight = light * light;
            half3 body = lerp(_ColorBody.rgb, _ColorWhite.rgb, 0.16 + 0.64 * highlight);
            half3 bodyEmission = (body * (coverage * lerp(0.77, 1.0, light)) + _ColorBody.rgb * halo) * (_BodyGlow * _Body.z);

            // 잔상은 작은 원형 빛을 겹쳐 그리고, 겹친 곳에서는 가장 밝은 표본을 쓴다.
            float trail = 0.0;
            half3 trailColor = 0.0h;
            [loop] for (int i = 0; i < (int)_CellCount; i++)
            {
                float4 stamp = _Cells[i];
                float progress = max(stamp.z, stamp.w);
                float fade = 1.0 - smoothstep(0.02, 1.0, progress);
                float size = lerp(0.78, 1.58, fade);
                float2 delta = (pixelCenter - stamp.xy) / size;
                float strength = fade * (1.0 - smoothstep(0.06, 1.0, dot(delta, delta)));
                if (strength > trail)
                {
                    trail = strength;
                    trailColor = lerp(_ColorTrail.rgb, _ColorWhite.rgb, 0.68 * fade);
                }
            }

            half3 emission = bodyEmission + trailColor * (trail * _TrailGlow * (1.0 - coverage));
            float opacity = coverage + (1.0 - coverage) * max(halo * 0.4, trail * 0.32);
            return half4(emission, opacity);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusLumiFirefly2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusLumiFireflyForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
