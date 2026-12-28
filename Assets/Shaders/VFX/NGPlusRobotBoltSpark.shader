Shader "Custom/VFX/NGPlusRobotBoltSpark"
{
    // 새 게임+ 벌목 로봇+ "번개 창"에서 튀는 파티클 한 알(NGPlusRobotBoltSparks 프리팹의 ParticleSystem이 쓴다).
    // 파티클은 자유롭게 움직이지만 그림은 월드 32PPU 격자에 찍는다(본편 픽셀 그림과 격자가 어긋나지 않는다). 출력은 불투명 + 발광 배율.
    // - 불꽃(색 r = 0): 속도 방향으로 늘어난 1픽셀 선. 앞 끝이 가장 뜨겁고 꼬리로 갈수록 식는다. 몇 알은 갓 튀었을 때 '+'로 번쩍인다.
    // - 전기 알갱이(색 r = 1): 제자리에서 깜박이는 1픽셀 점. 가끔 짧은 전기 토막(꺾인 3픽셀)으로 튄다.
    // 정점 스트림(순서 고정): Position, Color, UV, Center, Velocity, AgePercent, StableRandom.x
    Properties
    {
        _ColorWhite ("White", Color) = (1, 1, 0.92, 1)
        _ColorLight ("Light", Color) = (1, 0.96, 0.55, 1)
        _ColorMid ("Mid", Color) = (1, 0.84, 0.18, 1)
        _ColorDark ("Dark", Color) = (0.86, 0.52, 0.08, 1)
        _ColorAccent ("Accent (과열 끝색)", Color) = (0.86, 0.52, 0.08, 1)
        _GlowMin ("Glow Min", Float) = 1.0
        _GlowMax ("Glow Max", Float) = 2.6
        _StreakTime ("Streak (속도 x 이 값 = 선 길이, 초)", Float) = 0.05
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
            half4 _ColorWhite;
            half4 _ColorLight;
            half4 _ColorMid;
            half4 _ColorDark;
            half4 _ColorAccent;
            float _GlowMin;
            float _GlowMax;
            float _StreakTime;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        struct SparkAttributes
        {
            float3 positionWS : POSITION;
            float4 color : COLOR;
            float4 uvCenter : TEXCOORD0;    // xy = uv, zw = 중심 xy
            float4 centerVel : TEXCOORD1;   // x = 중심 z, yzw = 속도
            float2 ageRandom : TEXCOORD2;   // x = 나이(0 ~ 1), y = 고정 난수
        };

        struct SparkVaryings
        {
            float4 positionHCS : SV_POSITION;
            float2 worldPos : TEXCOORD0;
            nointerpolation float4 centerVel : TEXCOORD1; // xy = 중심, zw = 속도
            nointerpolation float3 info : TEXCOORD2;      // x = 나이, y = 난수, z = 종류
        };

        SparkVaryings SparkVert(SparkAttributes input)
        {
            SparkVaryings o = (SparkVaryings)0;
            float3 world = TransformObjectToWorld(input.positionWS);
            o.positionHCS = TransformWorldToHClip(world);
            o.worldPos = world.xy;
            o.centerVel = float4(TransformObjectToWorld(float3(input.uvCenter.zw, input.centerVel.x)).xy, input.centerVel.yz);
            o.info = float3(input.ageRandom, input.color.r);
            return o;
        }

        half4 Output(half4 _color, float _glow)
        {
            float glow = lerp(_GlowMin, _GlowMax, saturate(_glow));
            return half4((half3)(_color.rgb * glow), 1.0h);
        }

        half4 frag(SparkVaryings input) : SV_Target
        {
            float2 pix = floor(input.worldPos * _Ppu);
            float2 rel = pix - floor(input.centerVel.xy * _Ppu);
            float2 d = abs(rel);
            float age = input.info.x;
            float rnd = input.info.y;
            float blink = floor(age * 14.0 + rnd * 9.0);

            if (input.info.z > 0.5)
            {
                // 전기 알갱이
                float roll = NGPlusHash(blink * 3.7 + rnd * 53.0);
                if (roll < 0.25 + 0.4 * age) discard;
                if (roll > 0.88 && age < 0.6)
                {
                    float2 flip = float2(NGPlusHash(blink + rnd * 7.0) > 0.5 ? 1.0 : -1.0, 1.0);
                    float2 r = rel * flip;
                    if ((r.x == -1.0 && r.y == 1.0) || (r.x == 0.0 && r.y == 0.0) || (r.x == 1.0 && r.y == 0.0) || (r.x == 2.0 && r.y == -1.0)) return Output(_ColorLight, 0.5);
                }
                if (d.x + d.y > 0.5) discard;
                return age < 0.4 ? Output(_ColorLight, 0.35) : (age < 0.75 ? Output(_ColorMid, 0.0) : Output(_ColorAccent, 0.0));
            }

            // 불꽃: 꺼지기 직전 깜박인다.
            if (age > 0.72 && NGPlusHash(blink * 5.1 + rnd * 31.0) < 0.45) discard;
            float2 vel = input.centerVel.zw * _Ppu * _StreakTime;
            float len = min(length(vel), 7.0) * (1.0 - 0.6 * age);
            float2 tail = -normalize(vel + float2(1e-4, 0.0)) * len;
            float heat = age * 1.15 + (rnd - 0.5) * 0.3;
            if (rnd > 0.8 && age < 0.16)
            {
                if (d.x + d.y < 0.5) return Output(_ColorWhite, 1.0);
                if (min(d.x, d.y) < 0.5 && max(d.x, d.y) < 2.5) return Output(_ColorLight, 0.5);
            }
            float k = len < 1.0 ? (d.x + d.y < 0.5 ? 0.0 : -1.0) : NGPlusLinePx(rel, float2(0.0, 0.0), round(tail), 0.5);
            if (d.x + d.y < 0.5) k = 0.0;
            if (k < 0.0) discard;
            heat += k * 0.45;
            if (heat < 0.22) return Output(_ColorWhite, 0.8);
            if (heat < 0.5) return Output(_ColorLight, 0.35);
            if (heat < 0.85) return Output(_ColorMid, 0.0);
            return Output(heat < 1.05 ? _ColorDark : _ColorAccent, 0.0);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotBoltSpark2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex SparkVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotBoltSparkForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex SparkVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
