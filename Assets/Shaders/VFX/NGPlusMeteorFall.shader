Shader "Custom/VFX/NGPlusMeteorFall"
{
    // 새 게임+ 4스테이지 전리품 "운석"이 하늘에서 떨어지는 동안.
    //  1) 바위: 여러 면으로 깎인 울퉁불퉁한 덩어리. 떨어지는 쪽 면만 달아오르고 뒤쪽은 어두운 돌이며 틈으로 불빛이 샌다. 구르는 동작은 도트 애니처럼 끊는다.
    //  2) 불: 바위 앞에서 갈라져 옆으로 흐르고 뒤에서 혀처럼 찢긴다. 무늬는 공기에 붙어 있어 바위가 지나가면 저절로 뒤로 흐른다.
    //  3) 항적: 불이 식어 생긴 재 연기가 굽이치며 벌어졌다가 결대로 흩어진다. 부딪친 뒤에도 잠시 남는다.
    // 값은 모두 VFX_NGPlusMeteor가 넘긴다. 좌표는 월드 픽셀(1/32)이다.
    Properties
    {
        _ColorWhite ("White (백열, a = 발광)", Color) = (1, 0.98, 0.86, 1)
        _ColorHot ("Hot (a = 발광)", Color) = (1, 0.8, 0.28, 0.5)
        _ColorFire ("Fire (a = 발광)", Color) = (1, 0.43, 0.1, 0.32)
        _ColorEmber ("Ember (a = 발광)", Color) = (0.68, 0.16, 0.08, 0.08)
        _ColorSmoke ("Smoke (재 연기)", Color) = (0.42, 0.34, 0.34, 0)
        _ColorRockLight ("Rock Light (돌 윗면)", Color) = (0.52, 0.37, 0.33, 0)
        _ColorRock ("Rock (돌)", Color) = (0.36, 0.25, 0.25, 0)
        _ColorRockDark ("Rock Dark (돌 그늘)", Color) = (0.2, 0.13, 0.16, 0)
        _SmokeAlpha ("Smoke Alpha (연기가 가장 짙은 곳)", Range(0, 1)) = 0.7
        _GlowMax ("Glow Max", Float) = 2.4
        _Ppu ("Pixels Per Unit", Float) = 32
        [HideInInspector] _StartPx ("Start", Vector) = (0, 0, 0, 0)
        [HideInInspector] _EndPx ("End", Vector) = (0, 0, 0, 0)
        [HideInInspector] _T ("Time", Float) = 0
        [HideInInspector] _FallTime ("Fall Time", Float) = 1
        [HideInInspector] _RadiusPx ("Radius", Float) = 32
        [HideInInspector] _Seed ("Seed", Float) = 1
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
            half4 _ColorRockLight;
            half4 _ColorRock;
            half4 _ColorRockDark;
            float4 _StartPx;
            float4 _EndPx;
            float _SmokeAlpha;
            float _GlowMax;
            float _Ppu;
            float _T;
            float _FallTime;
            float _RadiusPx;
            float _Seed;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        struct MeteorAttributes { float3 positionOS : POSITION; };
        struct MeteorVaryings { float4 positionHCS : SV_POSITION; float2 worldPos : TEXCOORD0; };

        MeteorVaryings MeteorVert(MeteorAttributes input)
        {
            MeteorVaryings o = (MeteorVaryings)0;
            float3 world = TransformObjectToWorld(input.positionOS);
            o.positionHCS = TransformWorldToHClip(world);
            o.worldPos = world.xy;
            return o;
        }

        half4 Lit(half4 _color)
        {
            return half4((half3)(_color.rgb * lerp(1.0, _GlowMax, _color.a)), 1.0h);
        }

        // 식은 정도(0 = 백열 → 1 = 잉걸)에 맞는 불 색
        half4 Heat(float _cool)
        {
            return Lit(_cool < 0.25 ? _ColorWhite : (_cool < 0.5 ? _ColorHot : (_cool < 0.8 ? _ColorFire : _ColorEmber)));
        }

        static const float TRAIL_LIFE = 1.15;
        static const float SMOKE_FPS = 24.0;
        static const float ROCK_FPS = 15.0;
        static const int FACETS = 13;

        // 떨어진 비율 s(0 ~ 1)를 지난 시각(초). VFX_NGPlusMeteor.FallShare의 역함수다.
        float PassTime(float _s)
        {
            return (-0.5 + sqrt(0.25 + 2.0 * max(_s, 0.0))) * _FallTime;
        }

        // 바위. 밖이면 알파 0
        half4 Rock(float2 _v, float2 _dir, float _time, float2 _pix)
        {
            float turn = NGPlusStepTime(_time, ROCK_FPS) * 3.4 + _Seed;
            float2x2 roll = float2x2(cos(turn), sin(turn), -sin(turn), cos(turn));
            float2 q = mul(roll, _v);

            // 바깥 윤곽은 고르지 않은 여러 직선이 깎고, 안쪽 면은 같은 직선에서 얼마나 들어왔는지로 나눈다
            float outside = -1e4;
            float rise = 1e4;
            float next = 1e4; // 두 번째로 낮은 면. 둘이 비슷한 곳이 면이 꺾이는 모서리다.
            float2 face = float2(0.0, 0.0);
            [loop] for (int i = 0; i < FACETS; i++)
            {
                float a = (i + (NGPlusHash(i * 3.7 + _Seed) - 0.5) * 0.85) * TWO_PI / FACETS;
                float2 n = float2(cos(a), sin(a));
                float reach = _RadiusPx * lerp(0.78, 1.12, NGPlusHash(i * 5.3 + _Seed * 1.7));
                float d = dot(q, n) - reach;
                outside = max(outside, d);
                float slope = -d * lerp(0.55, 1.5, NGPlusHash(i * 7.1 + _Seed * 2.3));
                if (slope < rise) { next = rise; rise = slope; face = n; }
                else next = min(next, slope);
            }
            float chip = (NGPlusNoise2(q * 0.16 + _Seed * 3.0) - 0.5) * _RadiusPx * 0.16;
            if (outside + chip > 0.0) return half4(0.0h, 0.0h, 0.0h, 0.0h);

            float2 normal = mul(face, roll); // 면이 보는 쪽(화면)
            float top = saturate((rise - _RadiusPx * 0.44) / 5.0); // 가운데 넓은 면은 이쪽을 본다
            normal *= 1.0 - top;

            // 떨어지는 쪽일수록 뜨겁다. 면마다 꺾이고 돌결 따라 얼룩진다.
            float grain = NGPlusNoise2(q * 0.11 + _Seed);
            float front = dot(_v, _dir) / _RadiusPx * 0.62 + dot(normal, _dir) * 0.34 + (grain - 0.5) * 0.5;
            float dither = (NGPlusBayer4(_pix) - 0.5) * 0.09;
            float glow = front + dither;
            if (glow > 0.72) return Lit(_ColorWhite);
            if (glow > 0.5) return Lit(_ColorHot);
            if (glow > 0.3) return Lit(_ColorFire);
            if (glow > 0.17) return Lit(_ColorEmber);

            // 식은 뒤쪽은 면이 꺾이는 모서리를 따라 갈라져 군데군데 불빛이 샌다
            float seam = min(next - rise, abs(rise - _RadiusPx * 0.5) * 0.8);
            if (seam < 2.3 * saturate(grain * 2.1 - 0.86 + front * 0.45)) return Lit(grain > 0.55 && front > -0.45 ? _ColorFire : _ColorEmber);
            // 뒤로 흐르는 불에 가장자리가 물든다
            float rim = outside + chip + 2.6 + (grain - 0.5) * 3.0;
            if (rim > 0.0) return Lit(rim > 1.6 ? _ColorFire : _ColorEmber);

            // 거친 돌 면: 면의 방향 + 구르며 함께 도는 얽은 자국
            float rough = NGPlusNoise2(q * 0.19 + _Seed * 7.0);
            float pit = smoothstep(0.62, 0.72, NGPlusNoise2(q * 0.13 + _Seed * 9.0));
            float tone = 0.46 + dot(normal, float2(-0.3, 0.9)) * 0.42 + top * 0.12 + (rough - 0.5) * 0.85 - pit * 0.35 + dither * 1.6;
            return half4(tone > 0.66 ? _ColorRockLight.rgb : (tone > 0.38 ? _ColorRock.rgb : _ColorRockDark.rgb), 1.0h);
        }

        half4 frag(MeteorVaryings input) : SV_Target
        {
            float2 pix = floor(input.worldPos * _Ppu);
            float2 span = _EndPx.xy - _StartPx.xy;
            float whole = max(length(span), 1.0);
            float2 dir = span / whole;
            float2 v = pix + 0.5 - _StartPx.xy;
            float2 p = float2(dot(v, dir), v.y * dir.x - v.x * dir.y);
            float2 up = float2(dir.y, dir.x); // 화면 위쪽을 (진행, 옆)으로 옮긴 값

            bool bFalling = _T < _FallTime;
            float u = saturate(_T / _FallTime);
            float head = whole * u * (0.5 + 0.5 * u);
            float back = head - p.x; // 바위 가운데에서 뒤로 잰 거리
            float R = _RadiusPx;

            if (bFalling)
            {
                half4 rock = Rock(float2(v - dir * head), dir, _T, pix);
                if (rock.a > 0.0h) return rock;

                // 불. 앞에서는 바위를 얇게 감싸고, 뒤로 갈수록 찢기며 가늘어진다.
                float q = back + R * 1.22;
                float len = R * 6.4;
                if (q > 0.0 && q < len)
                {
                    float k = q / len;
                    // 진행 방향으로 늘인 무늬 두 겹. 자리에 붙어 있고 잔 무늬만 조금씩 바뀐다.
                    float wave = NGPlusNoise2(float2(p.x / (R * 1.5), p.y / (R * 0.42)) + _Seed);
                    float lick = NGPlusNoise2(float2(p.x / (R * 0.55) + _T * 5.0, p.y / (R * 0.2)) + _Seed * 2.0);
                    float edge = NGPlusNoise1(p.x / (R * 0.62) + (p.y > 0.0 ? 31.0 : 7.0) + _Seed);
                    float hw = R * 1.3 * sqrt(saturate(q / (R * 1.5))) * pow(saturate(1.0 - k), 0.75) * lerp(0.72, 1.22, edge);
                    float sway = (NGPlusNoise1(p.x / (R * 1.9) + _Seed * 4.0) - 0.5) * R * 1.1 * k;
                    float d = abs(p.y - sway) / max(hw, 0.6);
                    float torn = smoothstep(0.2, 0.95, k) * 0.72;
                    float body = 1.0 - d * d + (wave - 0.5) * 0.9 * k + (lick - 0.5) * 0.5;
                    if (d < 1.25 && body > 0.08 + torn * (1.0 - wave) * 1.3)
                    {
                        float cool = 0.1 + k * 0.85 + d * d * 0.42 + (0.5 - lick) * 0.42;
                        // 바위 앞을 스치는 얇은 불은 하얗게 달아 있다
                        if (q < R * 0.7) cool -= 0.25;
                        return Heat(cool + (NGPlusBayer4(pix) - 0.5) * 0.1);
                    }
                }
            }

            // 재 연기. 불꼬리가 식는 자리부터 이어진다.
            float age = _T - PassTime(p.x / whole);
            float grain = NGPlusNoise1(p.x / 47.0 + _Seed * 5.0);
            float life = TRAIL_LIFE * lerp(0.6, 1.1, grain);
            if (p.x > 0.0 && p.x < whole && age > 0.06 && age < life)
            {
                float st = max(NGPlusStepTime(age, SMOKE_FPS), 0.0);
                float open = 1.0 - exp(-st * 3.6);
                float bend = ((NGPlusNoise1(p.x / 61.0 + _Seed) - 0.5) * R * 1.3 + (NGPlusNoise1(p.x / 21.0 + _Seed * 3.0) - 0.5) * R * 0.45) * open;
                float2 q2 = p - float2(0.0, bend) - up * 15.0 * st;
                float cell = R * 0.85;
                float id0 = floor(p.x / cell);
                float half2 = R * lerp(0.4, 0.72, open) * lerp(0.4, 1.3, NGPlusNoise1(p.x / 33.0 + _Seed * 2.0));
                float density = 0.6 * saturate(1.0 - q2.y * q2.y / (half2 * half2));
                float lit = density * q2.y * up.y / half2;
                [loop] for (int c = -1; c <= 1; c++)
                {
                    float id = id0 + c;
                    float h1 = NGPlusHash(id * 1.7 + _Seed);
                    float h2 = NGPlusHash(id * 2.9 + _Seed * 1.9);
                    float r = R * lerp(0.35, 1.15, open) * lerp(0.3, 1.0, h1);
                    float2 d = float2(p.x - (id + 0.5 + (h2 - 0.5) * 0.8) * cell, q2.y - (h2 - 0.5) * R * 1.3 * open);
                    float w = NGPlusPuff(d, r);
                    density += w;
                    lit += w * dot(d, up) / r;
                }
                float ends = smoothstep(whole, whole - R * 1.5, p.x) ;
                half4 smoke = NGPlusSmoke(density * 0.8 * lerp(ends, 1.0, bFalling ? 1.0 : 0.0), lit * 2.0 / max(density, 1e-3), float2((p.x + st * 26.0) / 15.0 + _Seed, q2.y / 9.0 + _Seed * 1.7), age / life, age * 0.36, _ColorFire.rgb, _ColorSmoke.rgb, pix);
                if (smoke.a > 0.0h) return half4(smoke.rgb, (half)(smoke.a * _SmokeAlpha));
            }

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusMeteorFall2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex MeteorVert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusMeteorFallForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex MeteorVert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
