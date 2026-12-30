Shader "Custom/VFX/NGPlusRobotShellEmber"
{
    // 새 게임+ 벌목 로봇+ 포탄이 뚫은 나무에서 튀는 불붙은 조각 한 알(NGPlusRobotShellDebris 프리팹의 Embers가 쓴다).
    // 달아오른 2 ~ 3픽셀 토막이 포물선으로 떨어지고, 지나온 길을 따라 불빛이 섞인 도트 연기 꼬리가 남는다.
    // 꼬리는 지금 속도와 떨어지는 가속도로 되짚은 실제 궤적이다. 월드 32PPU 격자에 찍는다.
    // 파티클 색: r = 수명(초). 정점 스트림(순서 고정): Position, Color, UV, Center, Velocity, AgePercent, StableRandom.x
    Properties
    {
        _ColorWhite ("White (백열, a = 발광)", Color) = (1, 1, 0.9, 1)
        _ColorHot ("Hot (a = 발광)", Color) = (1, 0.88, 0.3, 0.5)
        _ColorFire ("Fire (a = 발광)", Color) = (1, 0.5, 0.1, 0.35)
        _ColorEmber ("Ember (a = 발광)", Color) = (0.75, 0.2, 0.08, 0.1)
        _ColorSmoke ("Smoke", Color) = (0.84, 0.81, 0.75, 0)
        _SmokeAlpha ("Smoke Alpha", Range(0, 1)) = 0.6
        _GlowMax ("Glow Max", Float) = 2.6
        _Gravity ("Gravity (C# gravity와 같게)", Float) = 14
        _TailTime ("Tail (지나온 길을 되짚는 시간, 초)", Float) = 0.17
        _TailMax ("Tail Max (월드, 쿼드 절반보다 짧게)", Float) = 0.95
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
            half4 _ColorHot;
            half4 _ColorFire;
            half4 _ColorEmber;
            half4 _ColorSmoke;
            float _SmokeAlpha;
            float _GlowMax;
            float _Gravity;
            float _TailTime;
            float _TailMax;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        static const int TAIL_STEPS = 7;

        struct EmberAttributes
        {
            float3 positionWS : POSITION;
            float4 color : COLOR;
            float4 uvCenter : TEXCOORD0;    // xy = uv, zw = 중심 xy
            float4 centerVel : TEXCOORD1;   // x = 중심 z, yzw = 속도
            float2 ageRandom : TEXCOORD2;   // x = 나이(0 ~ 1), y = 고정 난수
        };

        struct EmberVaryings
        {
            float4 positionHCS : SV_POSITION;
            float2 worldPos : TEXCOORD0;
            nointerpolation float4 centerVel : TEXCOORD1; // xy = 중심, zw = 속도
            nointerpolation float3 info : TEXCOORD2;      // x = 나이(0 ~ 1), y = 난수, z = 나이(초)
        };

        EmberVaryings EmberVert(EmberAttributes input)
        {
            EmberVaryings o = (EmberVaryings)0;
            float3 world = TransformObjectToWorld(input.positionWS);
            o.positionHCS = TransformWorldToHClip(world);
            o.worldPos = world.xy;
            o.centerVel = float4(TransformObjectToWorld(float3(input.uvCenter.zw, input.centerVel.x)).xy, input.centerVel.yz);
            o.info = float3(input.ageRandom, input.ageRandom.x * input.color.r);
            return o;
        }

        half4 Lit(half4 _color)
        {
            return half4((half3)(_color.rgb * lerp(1.0, _GlowMax, _color.a)), 1.0h);
        }

        half4 frag(EmberVaryings input) : SV_Target
        {
            float2 pix = floor(input.worldPos * _Ppu);
            float2 rel = pix - floor(input.centerVel.xy * _Ppu);
            float age = input.info.x;
            float rnd = input.info.y;
            float2 vel = input.centerVel.zw;

            // 토막: 떨어지며 식는다.
            float2 d = abs(rel - float2(0.5, 0.0));
            if (d.x < (age < 0.7 ? 1.6 : 0.6) && d.y < 1.1 && d.x + d.y < 2.1)
            {
                return Lit(age < 0.25 ? _ColorWhite : (age < 0.5 ? _ColorHot : (age < 0.8 ? _ColorFire : _ColorEmber)));
            }

            float reach = min(min(_TailTime, input.info.z), _TailMax / max(length(vel), 0.1));
            if (reach < 0.01) discard;
            float density = 0.0;
            float lit = 0.0;
            float back = 0.0;
            [loop] for (int i = 1; i <= TAIL_STEPS; i++)
            {
                float k = i / (float)TAIL_STEPS;
                float tau = reach * k;
                float2 c = (-vel * tau - float2(0.0, 0.5 * _Gravity * tau * tau)) * _Ppu;
                c += float2((NGPlusHash(i * 2.3 + rnd * 37.0) - 0.5) * 3.0 * k, 10.0 * tau);
                float r = lerp(2.0, 5.2, k);
                float w = NGPlusPuff(rel - c, r) * (1.0 - 0.45 * k);
                density += w;
                lit += w * (rel.y - c.y) / r;
                back += w * k;
            }
            back /= max(density, 1e-3);
            density *= 1.0 - smoothstep(0.72, 1.0, age);
            half4 smoke = NGPlusSmoke(density, lit * 2.0 / max(density, 1e-3), pix / 5.0 + rnd * 19.0, 0.25 + 0.6 * back, 0.02 + back * 0.17, _ColorFire.rgb, _ColorSmoke.rgb, pix);
            if (smoke.a <= 0.0h) discard;
            return half4(smoke.rgb, (half)(smoke.a * _SmokeAlpha));
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotShellEmber2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex EmberVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotShellEmberForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex EmberVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
