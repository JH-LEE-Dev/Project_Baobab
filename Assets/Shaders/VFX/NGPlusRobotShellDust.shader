Shader "Custom/VFX/NGPlusRobotShellDust"
{
    // 새 게임+ 벌목 로봇+에 쓰러진 1스테이지 나무의 밑동에서 이는 도트 연기 먼지(본편 쓰러짐 이펙트의 흰 원·고리 대신).
    // 바닥(가로 : 세로 = 2 : 1)을 따라 둥글게 밀려 나가며 살짝 떠오르다 결대로 흩어진다. 쿼드는 돌리지 않는다.
    // SpriteRenderer.color: r = 진행(0 → 1), g = 씨앗. 쿼드 중심 = 밑동.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorFire ("Fire (갓 일 때 비치는 불빛)", Color) = (1, 0.5, 0.1, 0.35)
        _ColorSmoke ("Smoke", Color) = (0.84, 0.81, 0.75, 0)
        _SmokeAlpha ("Smoke Alpha", Range(0, 1)) = 0.66
        _Duration ("Duration (sec, C# ImpactDuration과 같게)", Float) = 0.42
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

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ColorFire;
            half4 _ColorSmoke;
            float _SmokeAlpha;
            float _Duration;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        static const int PUFFS = 8;
        static const float SMOKE_FPS = 24.0;

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            float2 axisU, axisV;
            NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
            float2 pix = floor(input.worldPos * _Ppu);
            float2 v = pix - NGPlusCenterPx(input.uv, input.worldPos, axisU, axisV, _Ppu);
            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float seed = floor(prm.g * 61.0 + 1.0);
            float st = NGPlusStepTime(saturate(prm.r) * _Duration, SMOKE_FPS) + 0.02;
            float push = 1.0 - exp(-st * 9.0);

            float density = 0.0;
            float lit = 0.0;
            [loop] for (int m = 0; m < PUFFS; m++)
            {
                float2 h = float2(NGPlusHash(m * 2.7 + seed), NGPlusHash(m * 4.3 + seed * 1.3));
                float ang = (m + h.x * 0.8) * 0.7853982;
                float r = lerp(4.0, 12.0, push) * lerp(0.6, 1.1, h.y);
                float2 c = float2(cos(ang), sin(ang) * 0.5) * lerp(14.0, 33.0, h.x) * push + float2(0.0, 4.0 + (10.0 + 18.0 * h.y) * st);
                float2 d = (v - c) * float2(1.0, 1.25);
                float w = NGPlusPuff(d, r);
                density += w;
                lit += w * d.y / r;
            }
            half4 smoke = NGPlusSmoke(density, lit * 2.2 / max(density, 1e-3), v / 6.5 / lerp(0.8, 1.2, push) + seed, st / (_Duration + 0.02), st + 0.03, _ColorFire.rgb, _ColorSmoke.rgb, pix);
            if (smoke.a <= 0.0h) discard;
            return half4(smoke.rgb, (half)(smoke.a * _SmokeAlpha));
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotShellDust2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotShellDustForward"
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
