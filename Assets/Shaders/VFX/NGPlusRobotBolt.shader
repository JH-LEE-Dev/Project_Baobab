Shader "Custom/VFX/NGPlusRobotBolt"
{
    // 새 게임+ 벌목 로봇+ 관통 투사체 "번개 창". 창촉이 꿰뚫고 간 자리에 거친 번개가 남아 지직거리다 알갱이로 부스러진다.
    // 1) 총구 섬광: 앞으로 찢어지는 들쭉날쭉한 불꽃 다섯 줄기 + 흰 심지
    // 2) 창촉: 뾰족한 흰 끝. 겉면이 뜯겨 나가고 양옆으로 짧은 미늘 불꽃이 흩날린다.
    // 3) 줄기: 땅 위 옆 위치와 높이를 따로 가진 입체 경로(NGPlusRobotBoltPath)를 화면에 비춘다. 보는 쪽으로 나온 마디는 굵고 뜨겁다.
    //    자리마다 식는 속도가 다르고, 전류가 창을 뒤쫓아 달리며 지나는 자리를 다시 달군다.
    //    꼬리는 떨림이 잦아들며 가는 실이 됐다가, 1픽셀 알갱이로 부스러져 조금씩 흩어지며 하나둘 꺼진다.
    // 4) 잔가닥: 줄기 앞으로 넘어왔다 뒤로 넘어가는 1픽셀 전기  5) 가지: 갈라져 가늘어지고 곁가지가 한 번 더 난다.
    // 6) 땅으로 내리꽂히는 전기: 줄기에서 갈라져 바로 아래 땅에 닿는다. 번개가 떠 있는 높이가 보인다.
    // 옆으로 벌어지는 폭은 땅 위에서 잡아 아이소메트릭으로 비춘다(가로로 날면 눌리고, 세로로 날면 마디가 짧다).
    // 튀는 불꽃은 파티클(NGPlusRobotBoltSpark), 아래 땅을 비추는 빛은 NGPlusRobotBoltLight가 따로 그린다.
    // 과열(_Overheat = 1)이면 가지와 재점화가 늘고 가지 끝과 잔불이 라일락이 된다.
    // 쿼드는 회전해 있어도 픽셀은 월드 32PPU 격자에 찍는다(본편 픽셀 그림과 격자가 어긋나지 않는다). 출력은 발광 배율, 꺼지는 가지만 옅어진다.
    // 쿼드: SpriteRenderer(1유닛 정사각 FullRect)를 (길이, 폭)으로 늘려 출발점 ~ 화면 끝 사이에 놓는다.
    // SpriteRenderer.color: r = 탄두 위치(0 → 1, 길이 비율), g = 도착 뒤 사라짐(0 → 1), b = 무늬 씨앗, a = 땅까지의 높이(월드 / 4).
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorWhite ("White", Color) = (1, 1, 0.92, 1)
        _ColorLight ("Light", Color) = (1, 0.96, 0.55, 1)
        _ColorMid ("Mid", Color) = (1, 0.84, 0.18, 1)
        _ColorDark ("Dark", Color) = (0.86, 0.52, 0.08, 1)
        _ColorAccent ("Accent (과열 가지 끝·잔불)", Color) = (0.86, 0.52, 0.08, 1)
        _GlowMin ("Glow Min", Float) = 1.0
        _GlowMax ("Glow Max", Float) = 2.6
        _Overheat ("Overheat (0/1)", Float) = 0
        _Speed ("Speed (월드/초, NGPlusTuning.RobotBoltSpeed와 같게)", Float) = 48
        _FadeTime ("Fade Time (sec, C# BoltFadeDuration과 같게)", Float) = 0.52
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

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            half4 _ColorWhite;
            half4 _ColorLight;
            half4 _ColorMid;
            half4 _ColorDark;
            half4 _ColorAccent;
            float _GlowMin;
            float _GlowMax;
            float _Overheat;
            float _Speed;
            float _FadeTime;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"
        #include "../Include/NGPlusRobotBoltPath.hlsl"

        static const float LIFE = 0.52;         // 줄기 한 점이 완전히 꺼지는 시간(_FadeTime과 같게. 더 길면 끝이 툭 끊긴다)
        static const float COOL_TIME = 0.23;    // 줄기가 다 식어 가늘어지는 시간
        static const float CRUMBLE_MIN = 0.13;  // 줄기가 알갱이로 부서지기 시작하는 시간(가장 이른 자리 ~ 가장 늦은 자리)
        static const float CRUMBLE_MAX = 0.24;
        static const float GRAIN_LIFE = 0.28;   // 알갱이가 남는 가장 긴 시간(CRUMBLE_MAX와 더해 LIFE)
        static const float CORE_PX = 0.36;      // 줄기가 식어도 끝까지 남는 흰 심지의 반폭
        static const float GRAIN_GLOW = 0.26;   // 부서진 알갱이의 번짐(본편 레이저가 점으로 흩어질 때와 같은 밝기)
        static const float FORK_PX = 48.0;      // 가지가 돋는 간격
        static const float MUZZLE_AHEAD = 5.0;  // 총구 섬광 중심(출발점에서 앞으로, 픽셀)

        half4 Output(half4 _color, float _glow)
        {
            float glow = lerp(_GlowMin, _GlowMax, saturate(_glow));
            return half4((half3)(_color.rgb * glow), 1.0h);
        }

        half4 Output(half4 _color, float _glow, float _alpha)
        {
            half4 c = Output(_color, _glow);
            c.a = (half)saturate(_alpha);
            return c;
        }

        // 4x4 베이어(0 ~ 1). 색이 바뀌는 자리를 픽셀 결로 섞는다.
        float Bayer4(float2 _px)
        {
            float2 a = fmod(abs(_px), 4.0);
            float2 b = floor(a / 2.0);
            float2 c = fmod(a, 2.0);
            float lo = c.x * 2.0 + c.y * 3.0 - 4.0 * c.x * c.y;
            float hi = b.x * 2.0 + b.y * 3.0 - 4.0 * b.x * b.y;
            return (lo * 4.0 + hi + 0.5) / 16.0;
        }

        #define Kink NGPlusBoltKink

        // 줄기 가운데의 화면 옆 어긋남(픽셀): 땅 위 옆 위치와 높이를 화면에 비추고, 박자마다 튀는 잔 톱니를 얹는다.
        float Channel(float2 _path, float2 _amp, float _x, float _seed, float _tick, float _live)
        {
            return _path.x * _amp.x + _path.y * _amp.y + lerp(Kink(_x / 6.0, _seed * 2.3) * 1.3, Kink(_x / 5.0, _seed * 2.3 + _tick * 5.9), _live) * 0.55;
        }

        // 진행 거리 x의 줄기가 알갱이로 부서지는 때(지나간 뒤 초). 총구 쪽은 더 일찍 부서진다.
        float CrumbleTime(float _x, float _shorten, float _seed)
        {
            float hold = 0.62 * (0.5 + 0.5 * Kink(_x / 30.0 * _shorten, _seed * 5.3)) + 0.38 * (0.5 + 0.5 * Kink(_x / 9.0, _seed * 4.7));
            return lerp(CRUMBLE_MIN, CRUMBLE_MAX, hold * lerp(0.3, 1.0, saturate(_x / 60.0)));
        }

        // 지나간 뒤 시간에 따른 흐트러짐(0 ~ 1). 창 바로 뒤는 곧다.
        float Loosen(float _age)
        {
            return smoothstep(0.008, 0.09, _age);
        }

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            float2 axisU, axisV;
            NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
            float ppu = _Ppu;
            float lenPx = length(axisU) * ppu;
            float2 dir = axisU / max(length(axisU), 1e-5);
            float2 nrm = float2(-dir.y, dir.x);

            // 출발점(쿼드 왼쪽 끝 가운데, 픽셀 좌표)과 이 픽셀 중심의 진행·옆 거리
            float2 originPx = (input.worldPos - axisU * input.uv.x - axisV * (input.uv.y - 0.5)) * ppu;
            float2 pix = floor(input.worldPos * ppu);
            float2 v = pix + 0.5 - originPx;
            float2 p = float2(dot(v, dir), dot(v, nrm));

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float head = saturate(prm.r) * lenPx;
            float fade = saturate(prm.g);
            float seed = prm.b * 41.0 + 1.0;
            float speedPx = _Speed * ppu;
            float fadeSec = fade * _FadeTime;
            float shotTime = head / speedPx + fadeSec;
            float tick = floor(shotTime * BOLT_TICK_FPS);
            float slowTick = floor(shotTime * BOLT_TICK_FPS * 0.5); // 가지와 잔가닥은 두 박자씩 머문다
            bool bHot = _Overheat > 0.5;
            float bp = head - p.x; // 창끝에서 몇 픽셀 뒤인가
            float dither = Bayer4(pix) - 0.5;

            // 아이소메트릭: 땅 위 옆 방향을 화면에 비춘 벡터(세로가 절반으로 눌린다). amp = 땅 위 옆 1, 높이 1이 화면 옆으로 보이는 양.
            float2 g = normalize(float2(dir.x, dir.y * 2.0));
            float2 gs = float2(-g.y, g.x * 0.5);
            float2 amp = float2(dot(gs, nrm), dir.x);
            float sideScale = abs(amp.x);
            float shorten = NGPlusBoltShorten(dir);
            float bend = BOLT_BEND_PX / shorten;
            float upSign = dir.x;                    // 옆 좌표에서 화면 위쪽(윗면이 밝다)
            float altitude = input.color.a * 4.0 * ppu; // 번개 아래 땅까지의 높이(픽셀)

            // ── 1) 총구 섬광: 진행 방향으로 찢어지는 들쭉날쭉한 불꽃 다섯 줄기 + 흰 심지
            if (shotTime < 0.1)
            {
                float2 m = float2(p.x - MUZZLE_AHEAD, p.y);
                float grow = 1.0 - shotTime / 0.1;
                if (dot(m, m) < 22.0 * grow * grow) return Output(_ColorWhite, 1.0);
                [loop] for (int j = 0; j < 5; j++)
                {
                    float h = NGPlusHash(j * 3.7 + seed + tick * 1.3);
                    float ang = (j - 2.0) * 0.62 + (h - 0.5) * 0.5;
                    float2 rd = float2(cos(ang), sin(ang) * lerp(0.65, 1.0, sideScale));
                    float reach = (9.0 + 13.0 * h) * grow * (abs(j - 2.0) < 0.5 ? 0.6 : 1.0);
                    float k = dot(m, rd) / max(dot(rd, rd), 1e-3);
                    float off = abs(m.x * rd.y - m.y * rd.x) / max(length(rd), 1e-3);
                    if (k > 0.0 && k < reach && off < lerp(1.5, 0.55, k / reach)) return Output(k < reach * 0.6 ? _ColorLight : _ColorMid, k < reach * 0.6 ? 0.6 : 0.1);
                }
            }

            if (p.x < 0.0 || bp < 0.0) discard;
            float age = bp / speedPx + fadeSec;
            if (age >= LIFE) discard;

            // ── 2) 창촉(날아가는 동안만): 뾰족한 끝 뒤로 겉면이 뜯겨 나가고, 양옆으로 짧은 미늘 불꽃이 뒤로 흩날린다.
            if (fade <= 0.0 && bp < 32.0)
            {
                float tipLen = 17.0 / shorten;
                float s = p.y >= 0.0 ? 1.0 : -1.0;
                float torn = Kink(bp / 4.0 - tick * 1.7, seed + s * 5.0 + tick);
                float hw = bp < tipLen ? 3.6 * pow(saturate(bp / tipLen), 0.8) : lerp(3.6, 2.4, (bp - tipLen) / (32.0 - tipLen));
                hw += torn * 1.1 * saturate((bp - 5.0) / 8.0);
                float rim = abs(p.y);
                if (rim < max(hw, 0.6))
                {
                    float q2 = rim / max(hw, 0.6) - 0.22 * p.y * upSign / max(hw, 1.0) + dither * 0.3 + bp * 0.006;
                    if (bp < 6.0 || q2 < 0.6) return Output(_ColorWhite, 1.0);
                    return q2 < 0.92 ? Output(_ColorLight, 1.0) : Output(_ColorMid, 1.0);
                }
                float barb = 1.6 + (bp - 6.0) * (0.2 + 0.18 * sideScale) + Kink(bp / 3.0, tick * 2.1 + s) * 0.7;
                float barbLife = saturate((bp - 6.0) / 24.0);
                if (bp > 6.0 && abs(rim - barb) < 0.6 && NGPlusHash(floor(bp / 4.0) * 2.9 + tick * 4.3 + s + seed) > 0.25 + 0.6 * barbLife)
                    return Output(barbLife < 0.45 ? _ColorLight : _ColorMid, barbLife < 0.45 ? 0.3 : 0.0);
                if (bp < tipLen) discard;
            }

            float loose = Loosen(age);
            float live = NGPlusBoltLive(age);
            float2 path = NGPlusBoltPath(p.x, shorten, seed, slowTick, live);
            float center = Channel(path, amp, p.x, seed, tick, live) * loose;
            float side = p.y - center;
            float d = abs(side);
            // 보는 쪽(땅에서 화면 아래쪽)으로 나온 마디는 1, 뒤로 물러난 마디는 0. 앞은 굵고 뜨겁고, 뒤는 가늘고 먼저 식는다.
            float nearness = lerp(0.5, saturate(0.5 - path.x * sign(gs.y) * 0.16), loose);

            // 자리마다 다르게 식는다. 얇은 데는 먼저 꺼지고 굵은 매듭은 오래 버틴다.
            float grain = 0.5 + 0.5 * Kink(p.x / 9.0, seed * 3.1);
            float cool = saturate(age / COOL_TIME * (0.7 + 0.45 * grain + 0.35 * (1.0 - nearness)));

            // 재점화: 전류가 창을 뒤쫓아 줄기를 타고 달리며, 지나는 자리만 잠깐 다시 하얗게 달군다. 굵기는 부풀지 않는다.
            float surgeSpan = 74.0;
            float surgeAt = (p.x - shotTime * speedPx * 0.62) / surgeSpan + seed;
            float surgeW = frac(surgeAt);
            float surge = NGPlusHash(floor(surgeAt) * 6.1 + seed) < (bHot ? 0.75 : 0.6) ? smoothstep(0.35, 0.95, surgeW) * (1.0 - smoothstep(0.95, 1.0, surgeW)) : 0.0;
            surge *= smoothstep(0.05, 0.09, age) * (1.0 - smoothstep(0.13, 0.2, age));
            float heatCool = lerp(cool, cool * 0.25, surge);

            // ── 4) 잔가닥: 줄기에 느슨하게 감겨 앞으로 넘어왔다 뒤로 넘어간다. 앞에 나온 토막은 줄기를 덮고, 뒤로 간 토막은 가려지고 어둡다.
            float strandBack = 0.0;
            if (age > 0.012 && age < 0.18)
            {
                [loop] for (int s2 = 0; s2 < 2; s2++)
                {
                    float sd = seed * (1.3 + s2) + s2 * 17.0;
                    float away = (Kink(p.x / 17.0 * shorten, sd + slowTick * 1.9) * 7.5 + Kink(p.x / 6.0, sd + tick * 2.3) * 1.3) * lerp(0.75, 1.15, sideScale);
                    float lift = Kink(p.x / 24.0 * shorten + 0.4, sd * 1.9 + slowTick * 1.1); // 1 = 앞, -1 = 뒤
                    if (abs(p.y - center - away * loose) > 0.6) continue;
                    if (NGPlusHash(floor(p.x / 21.0) * 3.3 + slowTick * 2.9 + sd) < 0.3 + age * 4.0) continue; // 군데군데 끊긴다
                    if (lift > 0.0) return Output(lift > 0.35 && age < 0.1 ? _ColorWhite : _ColorLight, 0.35 * (1.0 - age * 4.0));
                    strandBack = 1.0;
                }
            }

            // ── 3-1) 줄기: 부서지기 전까지 또렷하다. 부서지는 때는 자리마다 이어진 곡선으로 달라 고르게 잘리지 않는다.
            float crumbleAt = CrumbleTime(p.x, shorten, seed);
            if (age < crumbleAt)
            {
                float hw = lerp(2.5, 0.95, cool) * (0.7 + 0.6 * (0.5 + 0.5 * lerp(Kink(p.x / 10.0, seed), Kink(p.x / 10.0, seed + slowTick * 2.7), live))) * lerp(0.72, 1.3, nearness);
                hw = max(hw * lerp(0.45, 1.0, saturate(p.x / 14.0)), 0.6 + 0.4 * saturate(surge * 2.0));
                hw = lerp(0.6, hw, saturate((crumbleAt - age) / 0.05)); // 부서지기 직전에는 가는 실이 된다
                if (d < hw)
                {
                    // 둥근 줄기: 가장 뜨거운 심지가 윗면에 앉고, 아랫면은 색이 짙다. 가는 줄기에는 명암을 넣지 않는다(얼룩져 보인다).
                    float thick = saturate((hw - 0.7) / 0.8);
                    float round = saturate(abs(side - upSign * hw * 0.28) / hw) * thick;
                    float heat = heatCool * 0.86 + round * 0.5 - 0.1 * side / hw * upSign * thick + (0.5 - nearness) * 0.25 * thick + dither * 0.18 * live;
                    // 번짐: 본편 레이저가 굵을 때·가늘어질 때·끝날 때 번지는 밝기에 맞춰 식으면서 줄인다(실측으로 맞춘 값).
                    float stemGlow = 1.0 - smoothstep(0.02, 0.105, age);
                    if (heat < 0.3 || d < CORE_PX) return Output(_ColorWhite, stemGlow); // 흰 심지는 부서질 때까지 남는다(본편 레이저와 같다)
                    if (heat < 0.6) return Output(_ColorLight, stemGlow);
                    return heat < 1.0 ? Output(_ColorMid, stemGlow) : Output(_ColorDark, stemGlow);
                }
            }

            // ── 3-2) 부스러기: 줄기가 진행 1픽셀마다 알갱이 하나로 끊어져, 제자리에서 조금씩 흩어지며 하나둘 꺼진다. 옅어지지 않고 또렷한 채로 듬성듬성해진다.
            if (age > CRUMBLE_MIN - 0.01 && abs(p.y - center) < 9.0)
            {
                [loop] for (int c = -3; c <= 3; c++)
                {
                    float gx = floor(p.x) + c + 0.5;
                    float gAge = (head - gx) / speedPx + fadeSec;
                    float since = gAge - CrumbleTime(gx, shorten, seed);
                    float h1 = NGPlusHash(gx * 1.71 + seed * 3.3);
                    float grainLife = lerp(0.06, GRAIN_LIFE, h1);
                    if (gx < 0.0 || since < 0.0 || since > grainLife) continue;
                    float h2 = NGPlusHash(gx * 2.93 + seed * 5.9) * 2.0 - 1.0;
                    float h3 = NGPlusHash(gx * 4.37 + seed * 7.7) * 2.0 - 1.0;
                    float spread = sqrt(since / GRAIN_LIFE);
                    float gLive = NGPlusBoltLive(gAge);
                    float gy = Channel(NGPlusBoltPath(gx, shorten, seed, slowTick, gLive), amp, gx, seed, tick, gLive);
                    float2 at = dir * (gx + h2 * 2.0 * spread) + nrm * (gy + h3 * (0.8 + 4.6 * h3 * h3) * spread); // 대부분은 줄기 곁에, 몇 알만 멀리
                    float2 off = pix - floor(originPx + at);
                    bool bWide = NGPlusHash(gx * 6.11 + seed) < 0.6 && since < grainLife * 0.65; // 절반 넘게는 두 픽셀 토막으로 끊겼다가 한 픽셀로 작아진다
                    float2 run2 = abs(dir.x) >= abs(dir.y) ? off : off.yx; // x = 줄기가 뻗은 쪽
                    if (run2.y != 0.0 || (run2.x != 0.0 && !(bWide && run2.x == 1.0))) continue;
                    float worn = since / grainLife;
                    // 토막은 흰 심지 한 칸 + 본색 한 칸, 홀로 남은 알갱이는 절반 넘게 흰색으로 버틴다.
                    if (worn < 0.8 && run2.x == 0.0 && (bWide || NGPlusHash(gx * 8.3 + seed) < 0.6)) return Output(_ColorWhite, GRAIN_GLOW);
                    return worn < 0.8 ? Output(_ColorMid, GRAIN_GLOW) : Output(bHot ? _ColorAccent : _ColorDark, 0.0);
                }
            }

            if (strandBack > 0.5) return Output(age < 0.08 ? _ColorMid : _ColorDark, 0.0);

            // ── 6) 땅으로 내리꽂히는 전기: 줄기에서 갈라져 바로 아래 땅 근처에 닿는다. 착지점의 빛은 땅 빛 셰이더가 그린다.
            float arcStep = BOLT_ARC_PX / shorten;
            float arcAt = floor(p.x / arcStep);
            [loop] for (int a2 = -1; a2 <= 1; a2++)
            {
                float4 arc = NGPlusBoltArc(arcAt + a2, shorten, seed, shotTime, _Overheat);
                float arcAge = (head - arc.x) / speedPx + fadeSec;
                if (arc.w < 0.5 || arcAge < 0.02 || arcAge > 0.17) continue;
                float2 arcPath = NGPlusBoltPath(arc.x, shorten, seed, slowTick, NGPlusBoltLive(arcAge));
                float2 top = dir * arc.x + nrm * (Channel(arcPath, amp, arc.x, seed, tick, NGPlusBoltLive(arcAge)) * Loosen(arcAge));
                float2 bottom = dir * arc.x + arc.yz - float2(0.0, altitude);
                float t = (top.y - v.y) / max(top.y - bottom.y, 1.0);
                if (t < 0.0 || t > 1.0) continue;
                float free = min(1.0, 4.0 * min(t, 1.0 - t));
                float cx = lerp(top.x, bottom.x, t) + (Kink(t * 4.0, (arcAt + a2) * 3.7 + seed + slowTick) * 4.0 + Kink(t * 9.0, (arcAt + a2) * 1.9 + tick) * 1.2) * free;
                if (abs(v.x - cx) > lerp(1.3, 0.8, t)) continue;
                float arcCool = arcAge * 4.0 + t * 0.35;
                float arcAlpha = 1.0 - smoothstep(0.11, 0.17, arcAge);
                return arcCool < 0.42 ? Output(_ColorWhite, 0.45, arcAlpha) : (arcCool < 0.7 ? Output(_ColorLight, 0.25, arcAlpha) : Output(bHot && t > 0.6 ? _ColorAccent : _ColorMid, 0.0, arcAlpha));
            }

            // ── 5) 가지: 마디에서 앞으로 갈라져 가늘어지고, 중간에 곁가지가 한 번 더 난다.
            if (age < 0.17)
            {
                float fork = FORK_PX / shorten;
                float kf = floor(p.x / fork);
                [loop] for (int b = -1; b <= 0; b++)
                {
                    float kb = kf + b;
                    float h1 = NGPlusHash(kb * 6.7 + slowTick * 1.9 + seed);
                    float h2 = NGPlusHash(kb * 8.3 + slowTick * 2.7 + seed);
                    float xk = (kb + 0.6 * NGPlusHash(kb * 3.9 + seed)) * fork;
                    float aAge = (head - xk) / speedPx + fadeSec;
                    if (h1 > (bHot ? 0.72 : 0.58) || xk < 20.0 || aAge < 0.012 || aAge > 0.13) continue;
                    float len = (24.0 + 26.0 * h2) / shorten * (1.0 - 0.4 * saturate(aAge / 0.13));
                    float forkAlpha = 1.0 - smoothstep(0.08, 0.13, aAge);
                    float run = p.x - xk;
                    if (run < 0.0 || run > len) continue;
                    float sg = NGPlusHash(kb * 4.4 + seed) > 0.5 ? 1.0 : -1.0;
                    float k = run / len;
                    float slope = sg * (0.36 + 0.36 * h1) * lerp(0.8, 1.3, sideScale);
                    float root = Channel(NGPlusBoltPath(xk, shorten, seed, slowTick, NGPlusBoltLive(aAge)), amp, xk, seed, tick, NGPlusBoltLive(aAge)) * Loosen(aAge);
                    float yb = root + slope * (run - 0.35 * run * k) + Kink(run / 5.0, kb * 7.7 + slowTick + seed) * 1.5 * saturate(run / 4.0);
                    if (abs(p.y - yb) < lerp(1.15, 0.6, saturate(k * 1.8)))
                        return k < 0.35 ? Output(_ColorWhite, 0.4, forkAlpha) : (k < 0.7 ? Output(_ColorLight, 0.25, forkAlpha) : Output(bHot ? _ColorAccent : _ColorMid, 0.05, forkAlpha));
                    float run2 = run - len * 0.4;
                    float y3 = root + slope * len * 0.34 + slope * (h2 > 0.5 ? 1.6 : -0.45) * run2 + Kink(run / 3.0, kb * 2.2 + tick) * 0.8;
                    if (run2 > 0.0 && k < 0.75 && abs(p.y - y3) < 0.65) return Output(bHot ? _ColorAccent : _ColorMid, 0.1, forkAlpha);
                }
            }

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotBolt2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotBoltForward"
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
