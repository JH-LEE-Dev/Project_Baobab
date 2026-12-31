Shader "Custom/VFX/NGPlusMeteorChunk"
{
    // 새 게임+ 운석이 흘리는 불티와, 부딪칠 때 튀는 불붙은 돌·흙덩이. 메쉬는 떨어지기 시작할 때 한 번만 채우고 움직임은 시각만으로 계산한다.
    // 종류: 0 불붙은 돌(연기 꼬리를 끌고 날아가 한 번 튀고 식는다) / 1 불티(지나온 길만큼 짧은 줄) / 2 흙덩이
    Properties
    {
        _ColorWhite ("White (백열, a = 발광)", Color) = (1, 0.98, 0.86, 1)
        _ColorHot ("Hot (a = 발광)", Color) = (1, 0.8, 0.28, 0.5)
        _ColorFire ("Fire (a = 발광)", Color) = (1, 0.43, 0.1, 0.32)
        _ColorEmber ("Ember (a = 발광)", Color) = (0.68, 0.16, 0.08, 0.08)
        _ColorSmoke ("Smoke (재 연기)", Color) = (0.42, 0.34, 0.34, 0)
        _ColorRock ("Rock (돌)", Color) = (0.36, 0.25, 0.25, 0)
        _ColorRockDark ("Rock Dark (돌 그늘)", Color) = (0.2, 0.13, 0.16, 0)
        _SmokeAlpha ("Smoke Alpha", Range(0, 1)) = 0.62
        _GlowMax ("Glow Max", Float) = 2.4
        _Ppu ("Pixels Per Unit", Float) = 32
        [HideInInspector] _T ("Time", Float) = 0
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

        Blend SrcAlpha OneMinusSrcAlpha, Zero One
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ColorWhite;
            half4 _ColorHot;
            half4 _ColorFire;
            half4 _ColorEmber;
            half4 _ColorSmoke;
            half4 _ColorRock;
            half4 _ColorRockDark;
            float _SmokeAlpha;
            float _GlowMax;
            float _Ppu;
            float _T;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        half4 Lit(half4 _color)
        {
            return half4((half3)(_color.rgb * lerp(1.0, _GlowMax, _color.a)), 1.0h);
        }

        // 식은 정도(0 = 백열 → 1 = 잉걸)에 맞는 불 색
        half4 Heat(float _cool)
        {
            return Lit(_cool < 0.25 ? _ColorWhite : (_cool < 0.5 ? _ColorHot : (_cool < 0.8 ? _ColorFire : _ColorEmber)));
        }

        static const float GRAVITY = 560.0; // px/초^2
        static const float TAIL_TIME = 0.17;
        static const int TAIL_STEPS = 11;

        struct ChunkAttributes
        {
            float3 corner : POSITION;    // xy = 모서리(-1 ~ 1), z = 덮는 반지름(px)
            float4 move : TEXCOORD0;     // xy = 출발 자리(월드 px), zw = 땅 위 속도(화면 px/초)
            float4 info : TEXCOORD1;     // x = 솟는 속도, y = 태어난 시각, z = 수명, w = 크기
            float2 extra : TEXCOORD2;    // x = 종류, y = 씨앗
        };

        struct ChunkVaryings
        {
            float4 positionHCS : SV_POSITION;
            float2 px : TEXCOORD0;
            nointerpolation float4 move : TEXCOORD1;
            nointerpolation float4 info : TEXCOORD2;
            nointerpolation float2 extra : TEXCOORD3;
        };

        // 태어난 뒤 _t초의 자리. 땅에 닿으면 한 번 낮게 튀고 멈춘다.
        float2 At(float4 _move, float _rise, float _t)
        {
            _t = max(_t, 0.0);
            float land = 2.0 * _rise / GRAVITY;
            if (_t < land) return _move.xy + _move.zw * _t + float2(0.0, _rise * _t - 0.5 * GRAVITY * _t * _t);

            float2 spot = _move.xy + _move.zw * land;
            float hop = _rise * 0.34;
            float airborne = 2.0 * hop / GRAVITY;
            float s = min(_t - land, airborne);
            return spot + _move.zw * 0.45 * s + float2(0.0, hop * s - 0.5 * GRAVITY * s * s);
        }

        ChunkVaryings ChunkVert(ChunkAttributes input)
        {
            ChunkVaryings o = (ChunkVaryings)0;
            float t = _T - input.info.y;
            if (t < 0.0 || t >= input.info.z)
            {
                o.positionHCS = float4(2.0, 2.0, 2.0, 1.0);
                return o;
            }
            float2 now = At(input.move, input.info.x, t);
            float2 was = At(input.move, input.info.x, t - (input.extra.x < 0.5 ? TAIL_TIME : 0.05));
            float2 lo = min(now, was) - input.corner.z;
            float2 hi = max(now, was) + input.corner.z;
            float2 px = lerp(lo, hi, input.corner.xy * 0.5 + 0.5);
            o.positionHCS = TransformWorldToHClip(float3(px / _Ppu, 0.0));
            o.px = px;
            o.move = input.move;
            o.info = input.info;
            o.extra = input.extra;
            return o;
        }

        half4 frag(ChunkVaryings input) : SV_Target
        {
            float2 pix = floor(input.px);
            float t = _T - input.info.y;
            float age = t / input.info.z;
            float seed = input.extra.y;
            float size = input.info.w;
            float2 now = At(input.move, input.info.x, t);

            if (input.extra.x > 0.5 && input.extra.x < 1.5)
            {
                // 불티
                float2 was = At(input.move, input.info.x, t - 0.028 * (1.0 - 0.6 * age));
                if (NGPlusLinePx(pix, floor(was), floor(now) + 0.01, size) < 0.0 && any(pix != floor(now))) discard;
                return Heat(age * 1.05 + (seed - 0.5) * 0.3);
            }

            // 돌: 구르는 모난 조각
            float2 d = pix + 0.5 - now;
            float turn = floor(t * 14.0) * (seed > 0.5 ? 0.9 : -0.7) + seed * 6.0;
            float2 q = float2(d.x * cos(turn) + d.y * sin(turn), d.y * cos(turn) - d.x * sin(turn));
            float shrink = input.extra.x < 0.5 ? 1.0 - 0.5 * smoothstep(0.7, 1.0, age) : 1.0 - smoothstep(0.75, 1.0, age);
            float s = size * shrink;
            float cut = max(max(abs(q.x) * lerp(0.8, 1.15, seed), abs(q.y) * 1.1), (abs(q.x + q.y * 0.4) + abs(q.y)) * 0.74);
            if (cut < s)
            {
                if (input.extra.x > 1.5) return half4(q.y > 0.0 ? _ColorRock.rgb : _ColorRockDark.rgb, 1.0h);
                float cool = age * 1.5 + cut / s * 0.3 + (NGPlusHash2(floor(q * 0.6)) - 0.5) * 0.4;
                if (cool > 1.0) return half4(d.y > 0.0 ? _ColorRock.rgb : _ColorRockDark.rgb, 1.0h);
                return Heat(cool);
            }
            if (input.extra.x > 0.5) discard;

            // 꼬리: 가까운 쪽은 불, 멀어지면 연기
            float density = 0.0;
            float lit = 0.0;
            float back = 0.0;
            float reach = min(TAIL_TIME, t);
            [loop] for (int i = 1; i <= TAIL_STEPS; i++)
            {
                float k = i / (float)TAIL_STEPS;
                float2 c = At(input.move, input.info.x, t - reach * k) + float2((NGPlusHash(i * 2.3 + seed * 37.0) - 0.5) * size * 1.1 * k, size * 1.5 * k);
                float r = size * lerp(1.15, 1.9, k) * lerp(0.7, 1.2, NGPlusHash(i * 4.1 + seed * 11.0));
                float w = NGPlusPuff(pix + 0.5 - c, r) * (1.0 - 0.5 * k);
                density += w * 0.75;
                lit += w * (pix.y - c.y) / r;
                back += w * k;
            }
            back /= max(density, 1e-3);
            density *= 1.0 - smoothstep(0.55, 0.95, age);
            float grain = NGPlusHash2(floor(pix / 2.0));
            float burn = back * 1.7 + age * 1.5 + (grain - 0.5) * 0.35;
            if (burn < 0.85 && density > 0.3) return Heat(burn * 0.9 + 0.2);
            half4 smoke = NGPlusSmoke(density, lit * 2.0 / max(density, 1e-3), pix / 6.0 + seed * 19.0, 0.2 + 0.6 * back, 0.05 + back * 0.17, _ColorFire.rgb, _ColorSmoke.rgb, pix);
            if (smoke.a <= 0.0h) discard;
            return half4(smoke.rgb, (half)(smoke.a * _SmokeAlpha));
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusMeteorChunk2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex ChunkVert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusMeteorChunkForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex ChunkVert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
