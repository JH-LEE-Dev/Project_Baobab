Shader "Custom/VFX/NGPlusRobotShell"
{
    // 새 게임+ 벌목 로봇+ 관통 투사체 "포탄". 이어진 광선이 아니라 눈에 보이는 탄 한 발이 날아가고, 지나간 자리에는 연기만 잠깐 남는다.
    //  1) 포구: 앞으로 뿜는 불길과 양옆으로 새는 제퇴기 불길, 뒤이어 퍼지는 연기
    //  2) 탄: 백열한 앞머리 + 몸통 + 띠, 그 앞에서 갈라지는 공기 충격파, 짧은 불꼬리
    //  3) 항적: 불꼬리가 식어 생긴 연기가 굽이치며 벌어지고 군데군데 뭉쳤다가 흩어진다(고른 띠가 되지 않게 굵기와 굽이를 흩는다)
    // 쿼드: 포구 → 화면 끝 방향으로 놓고 양 끝을 _PadPx만큼 더 늘린다.
    // SpriteRenderer.color: r = 탄 앞 끝 위치(0 → 1), g = 화면 끝에 닿은 뒤 지난 시간(0 → 1), b = 씨앗
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorWhite ("White (백열, a = 발광)", Color) = (1, 1, 0.9, 1)
        _ColorHot ("Hot (a = 발광)", Color) = (1, 0.88, 0.3, 0.5)
        _ColorFire ("Fire (a = 발광)", Color) = (1, 0.5, 0.1, 0.35)
        _ColorEmber ("Ember (a = 발광)", Color) = (0.75, 0.2, 0.08, 0.1)
        _ColorSmoke ("Smoke", Color) = (0.84, 0.81, 0.75, 0)
        _SmokeAlpha ("Smoke Alpha (연기가 가장 짙은 곳)", Range(0, 1)) = 0.72
        _GlowMax ("Glow Max", Float) = 2.6
        _PadPx ("End Pad (px, C# ShellPad x 32와 같게)", Float) = 64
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
            float _GlowMax;
            float _SmokeAlpha;
            float _PadPx;
            float _Speed;
            float _FadeTime;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        static const float BODY_PX = 28.0;      // 탄 길이
        static const float BODY_HW = 5.0;       // 탄 반폭
        static const float FLAME_PX = 78.0;     // 불꼬리 길이
        static const float TRAIL_LIFE = 0.45;
        static const float TRAIL_STEP = 14.0;   // 항적 옆구리에 부푸는 뭉치 간격
        static const float SMOKE_FPS = 24.0;    // 연기 뭉치는 도트 애니처럼 끊어 움직인다
        static const float MUZZLE_SMOKE_LIFE = 0.32;
        static const float MUZZLE_SMOKE_THIN = 0.36; // 캐릭터 바로 옆이라 은은하게만

        half4 Lit(half4 _color)
        {
            return half4((half3)(_color.rgb * lerp(1.0, _GlowMax, _color.a)), 1.0h);
        }

        half4 Heat(float _cool)
        {
            return Lit(_cool < 0.34 ? _ColorWhite : (_cool < 0.6 ? _ColorHot : (_cool < 0.92 ? _ColorFire : _ColorEmber)));
        }

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            float2 axisU, axisV;
            NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
            float quadPx = length(axisU) * _Ppu;
            float lenPx = max(quadPx - _PadPx * 2.0, 1.0);
            float2 dir = axisU * _Ppu / max(quadPx, 1e-4);
            float2 nrm = float2(-dir.y, dir.x);
            float2 originPx = (input.worldPos - axisU * input.uv.x - axisV * (input.uv.y - 0.5)) * _Ppu + dir * _PadPx;
            float2 pix = floor(input.worldPos * _Ppu);
            float2 v = pix + 0.5 - originPx;
            float2 p = float2(dot(v, dir), dot(v, nrm));
            float ay = abs(p.y);

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float head = saturate(prm.r) * lenPx;
            float fade = saturate(prm.g);
            float speedPx = _Speed * _Ppu;
            float fadeSec = fade * _FadeTime;
            float shotTime = head / speedPx + fadeSec;
            float seed = floor(prm.b * 41.0 + 1.0);
            float tick = round(NGPlusStepTime(shotTime, 60.0) * 60.0);
            float bp = head + fadeSec * speedPx - p.x; // 탄 앞 끝에서 뒤로 잰 거리(화면 끝을 지난 뒤에도 계속 날아간 것으로 친다)

            if (p.x > -1.0)
            {
                // 탄 몸통
                if (bp >= 0.0 && bp < BODY_PX)
                {
                    float nose = 1.0 - saturate(bp / 13.0);
                    float hw = BODY_HW * sqrt(saturate(1.0 - nose * nose)) - (bp > BODY_PX - 4.0 ? 1.0 : 0.0);
                    if (ay < max(hw, 0.6))
                    {
                        if (bp > 17.0 && bp < 20.0) return Lit(_ColorFire);
                        return Lit(bp < 10.0 || ay < 1.6 ? _ColorWhite : _ColorHot);
                    }
                }

                // 탄 앞에서 갈라져 뒤로 젖혀지는 충격파. 뒤로 갈수록 성기게 끊긴다.
                float fp = bp + 6.0;
                if (fp >= 0.0 && fp < 40.0)
                {
                    float f = ay * ay / 17.0 - fp;
                    float dist = abs(f) / length(float2(ay / 8.5, 1.0));
                    float torn = NGPlusHash(floor(fp / 5.0) * 3.1 + tick * 1.7 + seed + (p.y > 0.0 ? 11.0 : 0.0));
                    if (dist < (fp < 12.0 ? 1.0 : 0.6) && torn > fp / 48.0) return Lit(fp < 16.0 ? _ColorWhite : _ColorHot);
                }

                // 불꼬리
                float q = bp - BODY_PX + 3.0;
                float len = FLAME_PX * (0.85 + 0.3 * NGPlusHash(tick * 2.3 + seed));
                if (q >= 0.0 && q < len)
                {
                    float u = q / len;
                    float wob = (NGPlusNoise1(p.x * 0.11 + seed) - 0.5) * 5.0 * u;
                    float hw = 4.6 * pow(1.0 - u, 0.7) * (0.7 + 0.6 * NGPlusNoise1(p.x * 0.23 + tick * 0.9 + (p.y > 0.0 ? 17.0 : 0.0)));
                    float d = abs(p.y - wob) / max(hw, 0.5);
                    if (d < 1.0) return Heat(0.12 + u * 0.72 + d * d * 0.42);
                }
            }

            // 포구 화염: 앞으로 길게, 옆으로 짧게 터진다.
            if (shotTime < 0.17)
            {
                float grow = 1.0 - pow(1.0 - saturate(shotTime / 0.045), 2.0);
                float burn = saturate((shotTime - 0.03) / 0.13);
                float dither = NGPlusBayer4(pix) - 0.5;
                float ball = length(p) / lerp(12.0, 6.0, saturate(shotTime / 0.05));
                if (shotTime < 0.05 && ball < 1.0) return Lit(ball + dither * 0.3 < 0.72 ? _ColorWhite : _ColorHot);
                float front = NGPlusBlast(p, 64.0 * grow, 14.0, burn, seed + 1.0);
                if (front >= 0.0) return Heat(front + 0.08 + dither * 0.16); // 심지만 희고 층 경계는 디더로 풀린다
                // 옆 불길은 포구에 붙은 채 가늘고 짧아지며 꺼진다(뿌리부터 끊으면 조각이 캐릭터 둘레에 떠 보인다).
                float gone = burn * 3.2;
                float side = 10.0;
                if (gone < 0.95)
                {
                    [loop] for (int j = 0; j < 4; j++)
                    {
                        float h = NGPlusHash(j * 3.1 + seed);
                        float ang = (j < 2 ? 1.05 : 2.0) + (h - 0.5) * 0.5;
                        float2 way = float2(cos(ang), sin(ang) * (j % 2 == 0 ? 1.0 : -1.0));
                        float jet = NGPlusBlast(float2(dot(p, way), p.y * way.x - p.x * way.y), (j < 2 ? 32.0 : 18.0) * lerp(0.7, 1.15, h) * grow * (1.0 - gone), (j < 2 ? 6.5 : 5.0) * (1.0 - 0.7 * gone), 0.0, seed + j * 5.0);
                        side = jet >= 0.0 ? min(side, jet + 0.08 + gone * 0.4) : side;
                    }
                }
                if (side < 9.0) return Heat(side + 0.1 + dither * 0.16);
            }

            // 포구 연기: 앞으로만 밀려 나가며 부푼다(뒤나 옆으로 퍼지면 캐릭터를 덮는다).
            if (shotTime > 0.02 && shotTime < MUZZLE_SMOKE_LIFE && p.x > -2.0 && length(p) < 76.0)
            {
                float st = NGPlusStepTime(shotTime, SMOKE_FPS);
                float push = 1.0 - exp(-st * 9.0);
                float2 up = float2(dir.y, dir.x); // 화면 위쪽을 진행 축으로 옮긴 값
                float density = 0.0;
                float lit = 0.0;
                [loop] for (int m = 0; m < 5; m++)
                {
                    float2 h = float2(NGPlusHash(m * 2.7 + seed), NGPlusHash(m * 4.3 + seed * 1.3));
                    float ang = (m - 2.0) * 0.2;
                    float r = lerp(6.0, 17.0, push) * lerp(0.7, 1.1, h.y);
                    float2 d = p - float2(cos(ang), sin(ang)) * lerp(14.0, 52.0, h.x) * push - up * 12.0 * st;
                    float w = NGPlusPuff(d, r);
                    density += w;
                    lit += w * dot(d, up) / r;
                }
                half4 smoke = NGPlusSmoke(density * smoothstep(-2.0, 18.0, p.x), lit * 2.2 / max(density, 1e-3), (v - dir * 26.0 * push) / 7.0 + seed, st / MUZZLE_SMOKE_LIFE, st, _ColorFire.rgb, _ColorSmoke.rgb, pix);
                if (smoke.a > 0.0h) return half4(smoke.rgb, (half)(smoke.a * _SmokeAlpha * MUZZLE_SMOKE_THIN));
            }

            // 항적 연기: 탄이 지나간 줄기가 굽이치며 벌어지고, 옆구리가 군데군데 뭉쳐 부풀다 결대로 흩어진다.
            float age = (head - p.x) / speedPx + fadeSec;
            float life = TRAIL_LIFE * lerp(0.7, 1.15, NGPlusNoise1(p.x / 31.0 + seed * 5.0));
            if (p.x > 4.0 && age > 0.03 && age < life)
            {
                float2 up = float2(dir.y, dir.x);
                float open = 1.0 - exp(-age * 6.0);
                float bend = ((NGPlusNoise1(p.x / 23.0 + seed) - 0.5) * 14.0 + (NGPlusNoise1(p.x / 9.0 + seed * 3.0) - 0.5) * 4.0) * open;
                float2 q2 = p - float2(0.0, bend) - up * 11.0 * age;
                float half2 = lerp(2.5, 6.5, open) * lerp(0.35, 1.35, NGPlusNoise1(p.x / 12.0 + seed * 2.0));
                float density = 0.7 * saturate(1.0 - q2.y * q2.y / (half2 * half2));
                float lit = density * q2.y * up.y / half2;
                float cell = floor(p.x / TRAIL_STEP);
                [loop] for (int c = -1; c <= 1; c++)
                {
                    float id = cell + c;
                    float h1 = NGPlusHash(id * 1.7 + seed);
                    float h2 = NGPlusHash(id * 2.9 + seed * 1.9);
                    float r = lerp(2.5, 14.0, open) * lerp(0.25, 1.0, h1);
                    float2 d = float2(p.x - (id + 0.5 + (h2 - 0.5) * 0.6) * TRAIL_STEP, q2.y - (h2 - 0.5) * 13.0 * open);
                    float w = NGPlusPuff(d, r);
                    density += w;
                    lit += w * dot(d, up) / r;
                }
                half4 smoke = NGPlusSmoke(density * 0.8 * smoothstep(4.0, 30.0, p.x), lit * 2.0 / max(density, 1e-3), float2((p.x + age * 40.0) / 11.0 + seed, q2.y / 6.0 + seed * 1.7), age / life, age, _ColorFire.rgb, _ColorSmoke.rgb, pix);
                if (smoke.a > 0.0h) return half4(smoke.rgb, (half)(smoke.a * _SmokeAlpha));
            }

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotShell2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotShellForward"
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
