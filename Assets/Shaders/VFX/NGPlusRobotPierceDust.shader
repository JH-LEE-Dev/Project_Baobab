Shader "Custom/VFX/NGPlusRobotPierceDust"
{
    // 새 게임+ 벌목 로봇+ 번개가 나무를 뚫고 나간 쪽으로 퍼지는 동그란 빛알 하나(NGPlusRobotPierceBurst 프리팹의 ParticleSystem이 쓴다).
    // 월드 32PPU 격자에 찍는다. 흰 알에 몸통 색 테두리이고, 깜박임 없이 작아지며 꺼진다(반투명 없음).
    // 파티클 색: r = 처음 지름(픽셀 / 8)
    // 정점 스트림(순서 고정): Position, Color, UV, Center, Velocity, AgePercent, StableRandom.x
    Properties
    {
        _ColorCore ("Core", Color) = (1, 0.9948, 0.9321, 1)
        _ColorBody ("Body", Color) = (1, 0.9647, 0.1319, 1)
        _ColorOuter ("Outer", Color) = (0.7354, 0.7089, 0.085, 1)
        _Boost ("Boost (발광, 번개보다 약하게)", Float) = 1.35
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
            half4 _ColorCore;
            half4 _ColorBody;
            half4 _ColorOuter;
            float _Boost;
            float _Ppu;
        CBUFFER_END

        struct DustAttributes
        {
            float3 positionWS : POSITION;
            float4 color : COLOR;
            float4 uvCenter : TEXCOORD0;    // xy = uv, zw = 중심 xy
            float4 centerVel : TEXCOORD1;   // x = 중심 z, yzw = 속도
            float2 ageRandom : TEXCOORD2;   // x = 나이(0 ~ 1), y = 고정 난수
        };

        struct DustVaryings
        {
            float4 positionHCS : SV_POSITION;
            float2 worldPos : TEXCOORD0;
            nointerpolation float2 center : TEXCOORD1;
            nointerpolation float2 info : TEXCOORD2; // x = 나이, y = 처음 지름(px / 8)
        };

        DustVaryings DustVert(DustAttributes input)
        {
            DustVaryings o = (DustVaryings)0;
            float3 world = TransformObjectToWorld(input.positionWS);
            o.positionHCS = TransformWorldToHClip(world);
            o.worldPos = world.xy;
            o.center = TransformObjectToWorld(float3(input.uvCenter.zw, input.centerVel.x)).xy;
            o.info = float2(input.ageRandom.x, input.color.r);
            return o;
        }

        half4 Lit(half4 _color)
        {
            return half4((half3)(_color.rgb * _Boost), 1.0h);
        }

        half4 frag(DustVaryings input) : SV_Target
        {
            float2 p = floor(input.worldPos * _Ppu) - floor(input.center * _Ppu);
            float age = input.info.x;

            // 지름이 한 픽셀씩 줄어든다. 3픽셀부터는 모서리를 깎아 동그랗게 찍는다.
            float size = max(ceil(input.info.y * 8.0 * (1.0 - age * age) - 0.01), 1.0);
            float2 q = p + floor((size - 1.0) * 0.5);
            if (q.x < 0.0 || q.y < 0.0 || q.x >= size || q.y >= size) discard;
            float2 edge = min(q, size - 1.0 - q); // 가장자리에서 몇 칸 안쪽인가
            if (size > 2.5 && edge.x + edge.y < 0.5) discard;

            // 테두리는 4픽셀부터. 그보다 작으면 흰 알만 남았다가 꺼지기 직전에 몸통 색으로 식는다.
            if (size > 3.5 && min(edge.x, edge.y) < 0.5) return Lit(_ColorBody);
            return Lit(age < 0.85 ? _ColorCore : _ColorBody);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotPierceDust2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex DustVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotPierceDustForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex DustVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
