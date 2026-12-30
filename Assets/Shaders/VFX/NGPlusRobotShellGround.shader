Shader "Custom/VFX/NGPlusRobotShellGround"
{
    // 새 게임+ 벌목 로봇+ 포탄이 지나는 바로 아래 땅. 땅 그림의 색을 그대로 밝혀 그린다(어느 스테이지 땅에서도 색이 뜨지 않게).
    // 거리는 땅 위에서 잰다(화면 세로 x 2). 그래서 원은 2:1로 눕는다.
    //  1) 발사 순간 포구 아래 섬광 웅덩이와 은은하게 퍼지는 먼지 고리(캐릭터 둘레라 옅고 작게 둔다)
    //  2) 지나간 자리 양옆으로 갈라져 밀려나는 먼지 물결(배가 지나간 물결처럼 뒤로 갈수록 벌어지고 성기게 끊긴다)
    // 탄 바로 아래는 밝히지 않는다 - 그 자리에는 그림자(NGPlusRobotShellShadow)가 지고, 빛이 겹치면 그림자가 지워진다.
    // 쿼드: 포탄과 같은 방향·길이로 평균 높이만큼 내려 깔고, 양 끝을 _PadPx만큼 더 늘린다. SpriteRenderer.color는 포탄과 같다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Strength ("Strength (땅이 밝아지는 비율, 1 = 두 배)", Float) = 0.7
        _Tint ("Tint (빛에 곱하는 색. 아래가 OneMinusDstColor일 때 땅 색으로 둔다)", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend (DstColor = 땅 색대로 밝히기, OneMinusDstColor = 어두운 땅만 밝히기)", Float) = 2
        _PadPx ("End Pad (px, C# ShellGroundPad x 32와 같게)", Float) = 96
        _Speed ("Speed (월드/초, NGPlusTuning.RobotBoltSpeed와 같게)", Float) = 48
        _FadeTime ("Fade Time (sec, C# ShellFadeDuration과 같게)", Float) = 0.6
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

        Blend [_SrcBlend] One, Zero One
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Strength;
            half4 _Tint;
            float _PadPx;
            float _Speed;
            float _FadeTime;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        static const float WAKE_LIFE = 0.42;    // 먼지 물결이 남는 시간
        static const float WAKE_REACH = 34.0;   // 물결이 밀려나는 거리(땅 위 픽셀)
        static const float RING_LIFE = 0.26;    // 포구 먼지 고리
        static const float RING_REACH = 46.0;
        static const float RING_LIGHT = 0.35;
        static const float LEVELS = 5.0;

        float Pool(float _dist, float _radius)
        {
            float f = saturate(1.0 - _dist / _radius);
            return f * f * (3.0 - 2.0 * f);
        }

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            float2 axisU, axisV;
            NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
            float quadPx = length(axisU) * _Ppu;
            float lenPx = max(quadPx - _PadPx * 2.0, 1.0);
            float2 dir = axisU * _Ppu / max(quadPx, 1e-4);
            float2 startPx = (input.worldPos - axisU * input.uv.x - axisV * (input.uv.y - 0.5)) * _Ppu + dir * _PadPx;
            float2 pix = floor(input.worldPos * _Ppu);
            float2 v = pix + 0.5 - startPx;

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float head = saturate(prm.r) * lenPx;
            float fadeSec = saturate(prm.g) * _FadeTime;
            float speedPx = _Speed * _Ppu;
            float shotTime = head / speedPx + fadeSec;
            float seed = floor(prm.b * 41.0 + 1.0);

            float2 g = float2(v.x, v.y * 2.0);
            float2 gDir = float2(dir.x, dir.y * 2.0);
            float s = clamp(dot(g, gDir) / dot(gDir, gDir), 0.0, head);
            float age = (head - s) / speedPx + fadeSec;
            float off = length(g - gDir * s);
            float side = dot(g, float2(-gDir.y, gDir.x)) > 0.0 ? 19.0 : 0.0;

            // 양옆으로 밀려나는 먼지 물결. 자리마다 앞서거니 뒤서거니 하고 두께가 다르다.
            float light = 0.0;
            float k = age / WAKE_LIFE;
            if (k < 1.0 && s > 10.0)
            {
                float n = NGPlusNoise1(s / 13.0 + seed + side);
                float front = WAKE_REACH * (1.0 - exp(-age * 6.5)) * lerp(0.75, 1.15, n);
                float width = lerp(9.0, 5.0, k) * lerp(0.6, 1.2, NGPlusNoise1(s / 7.0 + seed * 1.7 + side));
                float body = saturate(1.0 - abs(off - front) / width);
                light = body * smoothstep(0.02, 0.05, age) * pow(1.0 - k, 0.8) * smoothstep(k * 0.75, k * 0.75 + 0.25, NGPlusNoise1(s / 9.0 + seed * 2.3 + side));
            }

            // 포구 먼지 고리
            float rk = shotTime / RING_LIFE;
            if (rk < 1.0)
            {
                float r = length(g);
                float a = atan2(g.y, g.x);
                float ring = RING_REACH * (1.0 - pow(1.0 - rk, 2.6)) * lerp(0.9, 1.08, NGPlusNoise1(a * 2.5 + seed + 40.0));
                light = max(light, saturate(1.0 - abs(r - ring) / lerp(10.0, 6.0, rk)) * pow(1.0 - rk, 0.7) * RING_LIGHT);
            }

            light = max(light, 0.8 * saturate(1.0 - shotTime / 0.1) * Pool(length(g), 70.0));

            float level = floor(light * LEVELS + NGPlusBayer4(pix)) / LEVELS;
            if (level <= 0.0) discard;
            return half4((half3)(level * _Strength * _Tint.rgb), 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotShellGround2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotShellGroundForward"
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
