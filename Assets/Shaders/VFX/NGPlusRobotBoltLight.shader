Shader "Custom/VFX/NGPlusRobotBoltLight"
{
    // 새 게임+ 벌목 로봇+ 번개 창이 바로 아래 땅을 비추는 빛(NGPlusRobotBolt와 짝). 땅 그림의 색을 그대로 밝힌다. 빛의 색을 더하면 초록이 아닌 땅에서 뿌연 띠가 된다.
    // 거리는 땅 위에서 잰다(화면 세로 x 2). 그래서 웅덩이는 2:1로 눕고, 가로로 날 때 좁고 세로로 날 때 넓은 띠가 된다.
    // 1) 발사 순간 총구 아래 웅덩이 2) 창촉 아래를 따라가는 웅덩이 3) 지나간 줄기 아래 식어 가는 띠와 번개의 굽이가 비친 좁은 빛
    // 4) 땅으로 내리꽂힌 전기의 착지점. 단계 사이는 픽셀 디더로 거칠게 잇는다.
    // 쿼드: 번개와 같은 방향·길이로 평균 높이만큼 내려 깔고, 양 끝을 _PadPx만큼 더 늘려 놓는다.
    // SpriteRenderer.color는 번개와 같다: r = 탄두 위치(0 → 1), g = 도착 뒤 사라짐(0 → 1), b = 씨앗.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Strength ("Strength (땅이 밝아지는 비율, 1 = 두 배)", Float) = 0.65
        _Band ("Band (0/1, 각진 번개 NGPlusRobotBoltZigzag 아래에 쓸 때 1 = 꺾임 없이 부드러운 띠만)", Float) = 0
        _BandGlow ("Band Glow (띠의 밝기)", Float) = 1
        _BandRadius ("Band Radius (땅 위 픽셀)", Float) = 24
        _Tint ("Tint (빛에 곱하는 색. 아래가 OneMinusDstColor일 때 땅 색으로 둔다)", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend (DstColor = 땅 색대로 밝히기, OneMinusDstColor = 어두운 땅만 밝히기)", Float) = 2
        _PadPx ("End Pad (px, C# BoltLightPad x 32와 같게)", Float) = 48
        _Speed ("Speed (월드/초, NGPlusTuning.RobotBoltSpeed와 같게)", Float) = 48
        _FadeTime ("Fade Time (sec, C# BoltFadeDuration과 같게)", Float) = 0.52
        _Ppu ("Pixels Per Unit", Float) = 32
        _Overheat ("Overheat (0/1, 번개 재질과 같게)", Float) = 0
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

        // 결과 = 땅 x (1 + 빛). 땅의 색은 그대로 두고 밝기만 올린다.
        // 땅이 아주 어두운 4스테이지는 곱해도 밝아지지 않고 용암만 번쩍이므로, 재질에서 어두운 곳만 밝히는 쪽으로 바꾼다.
        Blend [_SrcBlend] One, Zero One
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Strength;
            float _Band;
            float _BandGlow;
            float _BandRadius;
            half4 _Tint;
            float _PadPx;
            float _Speed;
            float _FadeTime;
            float _Ppu;
            float _Overheat;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"
        #include "../Include/NGPlusRobotBoltPath.hlsl"

        static const float TRAIL_LIFE = 0.48;   // 줄기 아래 빛이 꺼지는 시간
        static const float TRAIL_RADIUS = 30.0; // 땅 위 픽셀
        static const float HEAD_RADIUS = 46.0;
        static const float MUZZLE_RADIUS = 52.0;
        static const float MUZZLE_TIME = 0.12;
        static const float BAND_LIFE = 0.30;    // 각진 번개가 한 자리에 남는 시간(본편 드론 레이저와 같다)
        static const float CORE_RADIUS = 11.0;  // 굽이를 따라 비친 좁은 빛
        static const float ARC_RADIUS = 20.0;   // 내리꽂힌 전기의 착지점
        static const float LEVELS = 5.0;        // 밝기 단계 수

        // 4x4 베이어 문턱값(0 ~ 1)
        float Bayer4(float2 _px)
        {
            float2 a = fmod(abs(_px), 4.0);
            float2 hi = floor(a * 0.5);
            float2 lo = a - hi * 2.0;
            float h = fmod(hi.x * 2.0 + hi.y * 3.0, 4.0);
            float l = fmod(lo.x * 2.0 + lo.y * 3.0, 4.0);
            return (l * 4.0 + h + 0.5) / 16.0;
        }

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

            // 땅 좌표(화면 세로 x 2)에서 재는 거리
            float2 g = float2(v.x, v.y * 2.0);
            float2 gDir = float2(dir.x, dir.y * 2.0);
            float s = clamp(dot(g, gDir) / dot(gDir, gDir), 0.0, head);
            float age = (head - s) / speedPx + fadeSec;
            float cool = pow(saturate(1.0 - age / TRAIL_LIFE), 2.2); // 번개 꼬리와 함께 천천히 꺼진다

            // 번개가 지직거리는 박자에 맞춰 자리마다 밝기가 달라 얼룩진다(고른 띠로 보이지 않게).
            float seed = prm.b * 41.0 + 1.0;
            float tick = floor(shotTime * 14.0);
            float cellPos = s / 26.0;
            float c0 = floor(cellPos);
            float patch = lerp(NGPlusHash(c0 * 3.1 + tick * 5.3 + seed), NGPlusHash((c0 + 1.0) * 3.1 + tick * 5.3 + seed), smoothstep(0.0, 1.0, cellPos - c0));
            cool *= lerp(1.0, 0.35 + 0.95 * patch, saturate(age / 0.05));

            float light;
            if (_Band > 0.5)
            {
                // 각진 번개 아래: 빛은 땅에 닿기 전에 퍼지므로 꺾임은 비치지 않는다. 번개와 띠 사이가 벌어진 만큼 높이로 읽힌다.
                // 탄두 바로 뒤가 가장 밝고, 번개가 가늘어져 꺼지는 것과 함께 좁고 어두워진다.
                float life = pow(saturate(1.0 - age / BAND_LIFE), 1.4) * lerp(0.85, 1.0, patch);
                light = _BandGlow * life * Pool(length(g - gDir * s), _BandRadius * lerp(0.4, 1.0, life));
            }
            else
            {
                light = 0.42 * cool * Pool(length(g - gDir * s), TRAIL_RADIUS);

                // 번개의 굽이가 땅에 그대로 비친 좁은 빛(높이 출렁임은 빠져서, 번개와 땅 사이가 벌어졌다 좁아졌다 한다).
                float shorten = NGPlusBoltShorten(dir);
                float slowTick = floor(shotTime * BOLT_TICK_FPS * 0.5);
                float lateral = dot(g, float2(-gDir.y, gDir.x) / length(gDir));
                float bent = NGPlusBoltPath(s, shorten, seed, slowTick, NGPlusBoltLive(age)).x * smoothstep(0.008, 0.09, age);
                light += 0.55 * cool * Pool(length(float2(lateral - bent, length(g - gDir * s) - abs(lateral))), CORE_RADIUS);

                // 땅으로 내리꽂힌 전기의 착지점: 작은 웅덩이와 밝은 심지
                float arcAt = floor(s * shorten / BOLT_ARC_PX);
                [loop] for (int a2 = -1; a2 <= 1; a2++)
                {
                    float4 arc = NGPlusBoltArc(arcAt + a2, shorten, seed, shotTime, _Overheat);
                    float arcAge = (head - arc.x) / speedPx + fadeSec;
                    if (arc.w < 0.5 || arcAge < 0.02 || arcAge > 0.17) continue;
                    float dist = length(g - gDir * arc.x - float2(arc.y, arc.z * 2.0));
                    light = max(light, (1.0 - arcAge * 4.0) * (1.0 - smoothstep(0.11, 0.17, arcAge)) * (Pool(dist, ARC_RADIUS) + 2.2 * Pool(dist, 5.0)));
                }
            }

            light = max(light, saturate(1.0 - fadeSec / 0.06) * Pool(length(g - gDir * head), HEAD_RADIUS));
            light = max(light, saturate(1.0 - shotTime / MUZZLE_TIME) * Pool(length(g), MUZZLE_RADIUS));

            float level = floor(light * LEVELS + Bayer4(pix)) / LEVELS;
            if (level <= 0.0) discard;
            return half4((half3)(level * _Strength * _Tint.rgb), 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotBoltLight2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotBoltLightForward"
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
