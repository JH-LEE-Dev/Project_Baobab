Shader "Custom/VFX/NGPlusRobotShellChip"
{
    // 새 게임+ 벌목 로봇+ 포탄이 뚫은 나무에서 튀는 나뭇조각 한 알(NGPlusRobotShellDebris 프리팹의 ParticleSystem이 쓴다).
    // 월드 32PPU 격자에 찍는 짧고 뭉툭한 토막이 여덟 방향으로 끊어 돌며 날아간다. 갓 튀었을 때는 달아올라 있다가 나무 색으로 식고, 끝에 작아져 사라진다.
    // 파티클 색: r = 길이(픽셀 / 8), g = 0 속살 · 1 껍질, b = 도는 방향과 빠르기(0.5 = 멈춤), a = 스테이지(0, 1/3, 2/3, 1)
    // 정점 스트림(순서 고정): Position, Color, UV, Center, Velocity, AgePercent, StableRandom.x
    Properties
    {
        _ColorHot ("Hot (갓 튄 조각, a = 발광)", Color) = (1, 0.88, 0.3, 0.5)
        _ColorFire ("Fire (식는 중, a = 발광)", Color) = (1, 0.5, 0.1, 0.35)
        _ColorWood1 ("Wood 1 (속살, a = 발광)", Color) = (0.86, 0.66, 0.42, 0)
        _ColorBark1 ("Bark 1 (껍질, a = 발광)", Color) = (0.5, 0.34, 0.24, 0)
        _ColorWood2 ("Wood 2 (속살, a = 발광)", Color) = (0.86, 0.66, 0.42, 0)
        _ColorBark2 ("Bark 2 (껍질, a = 발광)", Color) = (0.5, 0.34, 0.24, 0)
        _ColorWood3 ("Wood 3 (속살, a = 발광)", Color) = (0.86, 0.66, 0.42, 0)
        _ColorBark3 ("Bark 3 (껍질, a = 발광)", Color) = (0.5, 0.34, 0.24, 0)
        _ColorWood4 ("Wood 4 (속살, a = 발광)", Color) = (0.86, 0.66, 0.42, 0)
        _ColorBark4 ("Bark 4 (껍질, a = 발광)", Color) = (0.5, 0.34, 0.24, 0)
        _GlowMax ("Glow Max", Float) = 2.6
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
            half4 _ColorHot;
            half4 _ColorFire;
            half4 _ColorWood1;
            half4 _ColorBark1;
            half4 _ColorWood2;
            half4 _ColorBark2;
            half4 _ColorWood3;
            half4 _ColorBark3;
            half4 _ColorWood4;
            half4 _ColorBark4;
            float _GlowMax;
            float _Ppu;
        CBUFFER_END

        struct ChipAttributes
        {
            float3 positionWS : POSITION;
            float4 color : COLOR;
            float4 uvCenter : TEXCOORD0;    // xy = uv, zw = 중심 xy
            float4 centerVel : TEXCOORD1;   // x = 중심 z, yzw = 속도
            float2 ageRandom : TEXCOORD2;   // x = 나이(0 ~ 1), y = 고정 난수
        };

        struct ChipVaryings
        {
            float4 positionHCS : SV_POSITION;
            float2 worldPos : TEXCOORD0;
            nointerpolation float2 center : TEXCOORD1;
            nointerpolation float2 ageRandom : TEXCOORD2;
            nointerpolation float4 info : TEXCOORD3;
        };

        ChipVaryings ChipVert(ChipAttributes input)
        {
            ChipVaryings o = (ChipVaryings)0;
            float3 world = TransformObjectToWorld(input.positionWS);
            o.positionHCS = TransformWorldToHClip(world);
            o.worldPos = world.xy;
            o.center = TransformObjectToWorld(float3(input.uvCenter.zw, input.centerVel.x)).xy;
            o.ageRandom = input.ageRandom;
            o.info = input.color;
            return o;
        }

        half4 Lit(half4 _color)
        {
            return half4((half3)(_color.rgb * lerp(1.0, _GlowMax, _color.a)), 1.0h);
        }

        half4 frag(ChipVaryings input) : SV_Target
        {
            float2 p = floor(input.worldPos * _Ppu) - floor(input.center * _Ppu);
            float age = input.ageRandom.x;
            float turn = floor(input.ageRandom.y * 8.0 + (input.info.z - 0.5) * 26.0 * age);
            float s, c;
            sincos(turn * 0.7853982, s, c);
            float2 r = float2(p.x * c + p.y * s, p.y * c - p.x * s);
            float2 q = abs(r);
            float shrink = 1.0 - smoothstep(0.75, 1.0, age);
            float halfLen = max(input.info.x * 4.0 * shrink, 0.5);
            // 한쪽 끝이 뾰족하게 갈라진 결 모양
            float halfWidth = min(halfLen, 1.6) * saturate(1.25 - 0.5 * (r.x / halfLen + 1.0) * 0.8);
            if (q.x > halfLen || q.y > max(halfWidth, 0.5)) discard;

            if (age < 0.14) return Lit(_ColorHot);
            if (age < 0.3 && q.x > halfLen - 1.2) return Lit(_ColorFire);
            // 속살과 껍질이 맞붙은 조각: 위를 향한 면은 속살, 아래 면은 껍질. 껍질 조각은 끝만 속살이 보인다.
            bool bBark = input.info.y > 0.5 ? q.x < halfLen - 1.0 || p.y < 0.0 : p.y < -0.5;
            int stage = (int)round(input.info.w * 3.0);
            half4 wood = stage == 0 ? _ColorWood1 : (stage == 1 ? _ColorWood2 : (stage == 2 ? _ColorWood3 : _ColorWood4));
            half4 bark = stage == 0 ? _ColorBark1 : (stage == 1 ? _ColorBark2 : (stage == 2 ? _ColorBark3 : _ColorBark4));
            return Lit(bBark ? bark : wood);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotShellChip2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex ChipVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotShellChipForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex ChipVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
