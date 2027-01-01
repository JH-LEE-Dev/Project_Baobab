Shader "Custom/VFX/NGPlusShockPulse"
{
    // 새 게임+ 벌목 로봇+ "감전 파동"의 조각들(VFX_NGPlusShockPulse). 좌표는 화면 칸(32칸 = 1유닛, y 아래)이고 월드로는 (x/32, -y/32)다.
    // 조각은 태어날 때 정점에 한 번만 쓰고, 그 뒤의 움직임·굵기·식는 색은 _Clock으로 여기서 정한다.
    // 파동이 커지면 꺾임은 반지름보다 천천히 커지고, 띠와 번개는 오히려 가늘어진다.
    //  - 충격(0): 꽉 찬 뾰족한 덩어리로 터져 밀려 나간다. 가운데가 비며 고리가 되고, 얇은 쪽부터 찢어져 초승달로 사라진다.
    //  - 번개(1): 뿌리가 굵고 끝이 뾰족한 꺾은 줄기. 머리가 먼저 달려 나가고 꼬리가 따라가며 사라진다.
    //  - 불티(2): 땅에서 튀어 한 번 더 튀는 토막. 빠를수록 길고 느려지면 한 칸이 된다.
    //    파동의 앞면은 끊기지 않은 테두리로 끝까지 밀려 나간 뒤에야 끊어지고, 그 안쪽 땅은 옅게 물들어 안팎이 갈린다.
    // 물든 땅 말고는 칸이 비어 있거나 가득 차고, 색은 팔레트 네 단계(흰 → 노랑 → 주황 → 빨강)뿐이다.
    Properties
    {
        _W ("White", Color) = (1, 1, 1, 1)
        _Y ("Yellow", Color) = (1, 0.956863, 0.376471, 1)
        _O ("Orange", Color) = (0.984314, 0.631373, 0.211765, 1)
        _R ("Red", Color) = (0.843137, 0.329412, 0.094118, 1)
        _Glow ("흰 속의 발광", Float) = 1.5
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
            half4 _W, _Y, _O, _R;
            float _Glow;
            float _Clock;
        CBUFFER_END

        // b = 태어난 때, 수명, 종류, 씨앗(정수)
        // 충격: a = 중심 x, y, 끝 반지름, 시작 비율 / c = 세로 눌림(땅 2, 서 있는 것 1), 두꺼운 쪽 각도, 띠 두께 비율, 감속 / d = 뿔 길이 비율, 띠와 뿔의 크기를 재는 반지름(칸), 둘레가 그보다 몇 배 긴가, 파동(0 = 그냥 충격, 1 = 앞면, 음수 = 앞면 안쪽의 물든 땅과 그 진하기)
        // 번개: a = x0, y0, x1, y1 / c = 가장 굵은 곳(칸), 꺾임 폭, 휨, 갈라지는 자리(0이면 없음) / d = 끝까지 달리는 시간, 꼬리가 떠나는 때, 가지 쪽(-/+)과 마디·가지가 커진 배수(1 = 기본)
        // 불티: a = x, y, vx, vy / c = 튀는 속도, 중력, 감속 / d = 식는 때 셋(초)
        struct Attributes
        {
            float4 a : TEXCOORD0;
            float4 b : TEXCOORD1;
            float4 c : TEXCOORD2;
            float4 d : TEXCOORD3;
            uint vid : SV_VertexID;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 cell : TEXCOORD0;
            nointerpolation float4 shape : TEXCOORD1; // 충격: 중심 x, y, 지금 반지름, 크기를 재는 반지름 / 나머지: 두 끝 칸
            nointerpolation float4 info : TEXCOORD2;  // 종류, 씨앗, 나이 비율, 불티 색 / 번개는 마지막이 굵기, 충격은 둘레 배수
            nointerpolation float4 more : TEXCOORD3;  // 충격: 눌림, 두꺼운 쪽, 띠 두께, 뿔 길이 / 번개: 꺾임, 휨, 갈라지는 자리, 가지 쪽과 배수
            nointerpolation float2 span : TEXCOORD4;  // 번개: 꼬리, 머리(0~1) / 충격: 파동, 늦게 식는 정도(0~1)
        };

        float2 Corner(uint k) { return float2(k == 1u || k == 2u, k > 1u); }
        float4 CellToClip(float2 s) { return TransformWorldToHClip(float3(s.x / 32.0, -s.y / 32.0, 0.0)); }

        float Hash(float2 p, float seed)
        {
            float3 v = frac(float3(p.xyx + seed * 0.317) * float3(0.1031, 0.1030, 0.0973));
            v += dot(v, v.yzx + 33.33);
            return frac((v.x + v.y) * v.z);
        }

        // 둘레를 knots개로 나눈 꺾은선(-1~1)
        float Jag(float angle, float knots, float seed)
        {
            float u = (angle / TWO_PI + 0.5) * knots, n = floor(u);
            return lerp(Hash(float2(n, 3.0), seed), Hash(float2(fmod(n + 1.0, knots), 3.0), seed), u - n) * 2.0 - 1.0;
        }

        // 좌우로 번갈아 꺾이는 줄기. x = 옆으로 벗어난 칸, y = 그 자리의 기울기
        float2 Zig(float s, float knots, float amp, float seed)
        {
            // 마디 길이가 저마다 다르게 밀고 당긴다(끝은 그대로)
            float pull = 0.5 * sin(s * PI) * sin(s * 4.0 + seed), slope = knots + 0.5 * (PI * cos(s * PI) * sin(s * 4.0 + seed) + 4.0 * sin(s * PI) * cos(s * 4.0 + seed));
            float u = clamp(s * knots + pull, 0.0, knots - 0.001), n = floor(u);
            float2 v = float2(Hash(float2(n, 7.0), seed), Hash(float2(n + 1.0, 7.0), seed)) * 0.85 + 0.15;
            v *= fmod(n, 2.0) < 0.5 ? float2(1.0, -1.0) : float2(-1.0, 1.0);
            if (n < 0.5) v.x = 0.0;
            if (n > knots - 1.5) v.y = 0.0;
            return amp * float2(lerp(v.x, v.y, u - n), (v.y - v.x) * slope);
        }

        // 긴 줄기가 팽팽한 줄로 보이지 않게 크게 휘청이는 폭(칸). 짧은 줄기는 0이다
        float Sway(float size, float bold) { return 9.0 * bold * saturate((size - 60.0) / 60.0); }

        // 줄기 하나: 큰 꺾임 위에 잔 꺾임을 얹고 전체를 살짝 휜다. x = 옆으로 벗어난 칸, y = 기울기
        float2 Strand(float s, float size, float knots, float amp, float bow, float seed, float bold)
        {
            float sway = Sway(size, bold);
            return (sway > 0.0 ? Zig(s, max(3.0, floor(size / (30.0 * bold))), sway, seed + 57.0) : 0.0) + Zig(s, knots, amp, seed) + Zig(s, floor(knots * 2.6), amp * 0.26, seed + 31.0) + bow * float2(sin(s * PI), PI * cos(s * PI));
        }

        half3 Tone(float t) { return t < 0.5 ? _W.rgb : t < 1.5 ? _Y.rgb : t < 2.5 ? _O.rgb : _R.rgb; }

        // 땅에서 뛴 높이. 한 번 튀고, 다음에는 낮게 튄다.
        float Hop(float t, float rise, float gravity)
        {
            float first = 2.0 * rise / gravity;
            if (t < first) return rise * t - 0.5 * gravity * t * t;
            t -= first;
            rise *= 0.45;
            return max(0.0, rise * t - 0.5 * gravity * t * t);
        }

        float2 SparkAt(float4 a, float4 c, float t)
        {
            t = max(t, 0.0);
            float2 p = a.xy + a.zw * (1.0 - exp(-c.z * t)) / c.z;
            p.y -= Hop(t, c.x, c.y);
            return floor(p + 0.5);
        }

        Varyings vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            float4 a = input.a, b = input.b, c = input.c, d = input.d;
            float age = _Clock - b.x;
            if (age < 0.0 || age >= b.y) { o.positionCS = float4(2.0, 2.0, 2.0, 1.0); return o; }
            float k = age / b.y;
            float2 lo, hi;

            if (b.z < 0.5)
            {
                // 확 밀려 나가다 잦아든다
                float grow = a.w + (1.0 - a.w) * (1.0 - exp(-c.w * age));
                float radius = a.z * grow;
                // 띠: 처음에는 반지름보다 두꺼워 꽉 차 있고, 가운데가 빠르게 비며 얇아진다
                // 넓은 파동의 앞면은 터질 때부터 얇다(c.z가 0.42보다 작은 만큼)
                float band = d.y * (1.1 * (d.w != 0.0 ? c.z / 0.42 : 1.0) * exp(-age * c.w * 1.9) + c.z * (1.0 - 0.35 * k));
                float horn = d.y * d.x * (0.3 + 0.7 * exp(-age * c.w));
                // 파동의 앞면은 뿔이 금세 잦아들어 매끈한 테두리가 된다
                if (d.w != 0.0) horn = d.y * d.x * (0.1 + 0.1 * saturate(d.z - 1.0) + 0.9 * exp(-age * c.w * 1.4));
                // 얇게 그린 넓은 파동일수록(0~1) 흰 속이 남고 끊어지는 때를 늦춰, 사라질 무렵에도 테두리가 땅에 묻히지 않게 한다. 기본 크기는 0이다
                o.span = float2(d.w, d.w != 0.0 ? saturate((1.0 - c.z / 0.42) * 2.0) : 0.0);
                float reach = radius + horn + 3.0;
                float2 extent = float2(reach, reach / c.x) + 2.0;
                lo = floor(a.xy - extent);
                hi = ceil(a.xy + extent);
                o.shape = float4(a.xy, radius, d.y);
                o.info = float4(0.0, b.w, k, d.z);
                o.more = float4(c.x, c.y, band, horn);
            }
            else if (b.z < 1.5)
            {
                float run = saturate(age / d.x), leave = saturate((age - d.y) / (b.y - d.y));
                o.span = float2(leave * leave * (1.6 - 0.6 * leave), 1.0 - (1.0 - run) * (1.0 - run));
                o.shape = a;
                o.info = float4(1.0, b.w, k, c.x * (1.0 - 0.45 * k));
                o.more = float4(c.y, c.z, c.w, d.z);
                float size = distance(a.xy, a.zw), pad = c.x + c.y * 1.7 + Sway(size, abs(d.z)) + abs(c.z) + (c.w > 0.0 ? 0.45 * min(size, 105.0 * abs(d.z)) : 0.0) + 3.0;
                lo = floor(min(a.xy, a.zw) - pad);
                hi = ceil(max(a.xy, a.zw) + pad);
            }
            else
            {
                float2 to = SparkAt(a, c, age), from = k > 0.75 ? to : SparkAt(a, c, age - 0.022);
                o.shape = float4(from, to);
                o.info = float4(2.0, b.w, k, age < d.x ? 0.0 : age < d.y ? 1.0 : age < d.z ? 2.0 : 3.0);
                lo = min(from, to) - 1.0;
                hi = max(from, to) + 2.0;
            }

            float2 cell = lerp(lo, hi, Corner(input.vid & 3u));
            o.positionCS = CellToClip(cell);
            o.cell = cell;
            return o;
        }

        half4 frag(Varyings i) : SV_Target
        {
            float2 cell = floor(i.cell);
            float seed = i.info.y, k = i.info.z;

            if (i.info.x < 0.5)
            {
                float2 p = cell + 0.5 - i.shape.xy;
                p.y *= i.more.x;
                float around = atan2(p.y, p.x), r = length(p);
                // 뿔: 사이 간격과 길이가 저마다 다르다. 퍼지면서 짧은 이빨이 된다
                float more = i.info.w, horns = floor(12.0 * lerp(1.0, more, 0.5) + 0.5);
                float u = (around / TWO_PI + 0.5) * horns + lerp(0.55, 1.6, saturate(more - 1.0)) * sin(around * 2.0 + seed) + lerp(0.35, 1.1, saturate(more - 1.0)) * sin(around * 3.0 - seed * 1.7);
                float n = floor(u), tip = 0.5 + 0.3 * (Hash(float2(fmod(n + horns, horns), 1.0), seed) * 2.0 - 1.0), f = u - n;
                float horn = f < tip ? f / tip : (1.0 - f) / (1.0 - tip);
                float size = Hash(float2(fmod(n + horns, horns), 5.0), seed);
                float edge = i.shape.z + i.more.w * horn * horn * (0.25 + 0.75 * size * size) + (i.span.x != 0.0 ? 0.085 : 0.05) * i.shape.w * Jag(around, floor(29.0 * more + 0.5), seed + 5.0);
                // 한쪽이 두껍고, 얇은 쪽부터 찢어진다. 큰 고리는 일찍부터 여러 토막의 호로 끊긴다
                float torn = saturate((more - 1.0) * 0.5) * smoothstep(-0.05, 0.2, k);
                float uneven = 0.95 + 0.25 * cos(around - i.more.y) + (0.35 + 0.5 * smoothstep(0.1, 0.35, k) + 0.55 * torn) * Jag(around, floor(6.0 * lerp(1.0, more, 0.7) + 0.5), seed + 3.0) - 0.25 * torn - 1.35 * k * k - 0.55 * k;
                float wave = i.span.x, late = i.span.y;
                if (wave != 0.0)
                {
                    // 앞면: 다 퍼질 때까지 둘레가 이어지고, 그 뒤에 한꺼번에 끊어진다
                    float cut = smoothstep(lerp(0.55, 0.66, late), 0.95, k);
                    float wider = saturate(more - 1.0), open = lerp(1.0, smoothstep(0.05, 0.3, k), wider); // 넓은 파동은 뚫린 뒤에야 굵기가 들쭉날쭉해진다
                    uneven = 1.0 + 0.42 * open * cos(around - i.more.y) + (0.3 * open + 0.9 * cut) * Jag(around, floor(6.0 * lerp(1.0, more, 0.7) + 0.5), seed + 3.0) + 0.22 * wider * open * Jag(around, floor(17.0 * more + 0.5), seed + 7.0) - 1.5 * cut;
                }
                // 찢어진 조각이 뭉툭한 마름모로 남지 않게 두께를 눌러 길쭉한 초승달로 만든다
                float thick = i.more.z * min(uneven, lerp(2.0, wave != 0.0 ? lerp(1.5, 0.45, smoothstep(lerp(0.55, 0.66, late), lerp(0.8, 0.88, late), k)) : 0.62, smoothstep(0.08, 0.34, k)) * (1.0 - 0.5 * k));
                float outer = edge - r, inner = r - (i.shape.z - thick);
                if (wave < 0.0)
                {
                    // 물든 땅: 앞면 바로 뒤가 진하고 안쪽으로 두 단계로 옅어진다. 식을 때도 단계로 꺼진다
                    float behind = (i.shape.z - r) / (i.shape.z * (0.75 + 0.35 * cos(around - i.more.y))) + 0.05 * Jag(around, floor(9.0 * lerp(1.0, more, 0.7) + 0.5), seed + 11.0);
                    float level = (behind < 0.17 ? 1.0 : behind < 0.34 ? 0.45 : 0.0) * (k < 0.34 ? 1.0 : k < 0.48 ? 0.65 : k < 0.62 ? 0.35 : 0.0);
                    if (outer < 0.0 || level <= 0.0) discard;
                    return half4(_Y.rgb, -wave * level);
                }
                if (outer < 0.0 || inner < 0.0 || thick < 0.0) discard;
                // 층: 바깥부터 주황 한 칸 → 노랑 → 흰 속. 식으면서 흰 속이 먼저 사라진다
                float2 way = r > 0.0 ? p / r : float2(1.0, 0.0);
                float squash = length(float2(way.x, way.y * i.more.x)); // 눌린 쪽은 한 칸이 더 멀다
                float deep = min(outer, inner) / squash, full = max(1.0, (edge - i.shape.z + thick) / squash);
                float tone = deep < 1.0 ? 2.0 : deep < 1.0 + full * lerp(0.08, 0.34, smoothstep(0.35, 0.75, k) * (1.0 - late)) ? 1.0 : 0.0;
                if (k > lerp(0.72, 0.88, late)) tone = min(3.0, tone + 1.0);
                return half4(Tone(tone) * (tone < 0.5 ? _Glow : 1.0), 1.0);
            }

            if (i.info.x < 1.5)
            {
                float2 axis = i.shape.zw - i.shape.xy, q = cell + 0.5 - i.shape.xy;
                float size = max(length(axis), 1.0);
                axis /= size;
                float s = dot(q, axis) / size, off = dot(q, float2(-axis.y, axis.x));
                float tail = i.span.x, head = i.span.y, bold = abs(i.more.w);
                if (s < tail || s > head) discard;
                // 마디 길이는 줄기마다 다르고, 마디가 길수록 크게 꺾인다
                float loose = Hash(float2(1.0, 2.0), seed), knots = max(3.0, floor(size / (bold * lerp(7.0, 13.0, loose)) + 0.5));
                float amp = i.more.x * lerp(0.75, 1.3, loose);
                float2 main = Strand(s, size, knots, amp, i.more.y, seed, bold);
                float x = (s - tail) / max(head - tail, 0.001);
                // 뿌리 쪽 삼분의 일이 가장 굵고 끝으로 갈수록 가늘다. 마디마다 굵기가 조금씩 다르다
                float wide = i.info.w * 0.5 * min(1.0, x * 5.0 + 0.25) * pow(saturate(1.0 - x), 0.75) * lerp(0.75, 1.2, Hash(float2(floor(s * knots * 1.5), 4.0), seed));
                float deep = max(wide, 0.6) - abs(off - main.x) / sqrt(1.0 + pow(main.y / size, 2.0));

                // 잔가지: 줄기 중간에서 번갈아 반대쪽으로 갈라진다. 길이와 벌어짐이 저마다 다르고, 긴 줄기일수록 여럿이다
                int twigs = i.more.z <= 0.0 ? 0 : size < 70.0 * bold ? 2 : size < 110.0 * bold ? 3 : 5;
                [loop] for (int b = 0; b < twigs; b++)
                {
                    float cut = b == 0 ? i.more.z : b == 1 ? i.more.z * lerp(0.4, 0.7, loose) + 0.05 : lerp(0.12, 0.75, (b - 2 + Hash(float2(b, 9.0), seed)) / 3.0);
                    float reach = lerp(0.2, 0.42, Hash(float2(b, 6.0), seed)) * (b == 0 ? 1.0 : 0.7) * min(1.0, 105.0 * bold / size);
                    if (s <= cut || s >= cut + reach) continue;
                    float y = (s - cut) / reach, lean = ((b & 1) == 0 ? 1.0 : -1.0) * sign(i.more.w) * lerp(0.45, 1.05, Hash(float2(b, 8.0), seed));
                    float2 twig = Zig(y, max(3.0, floor(reach * size / (9.0 * bold))), amp * 0.5, seed + 9.0 + b);
                    float slip = abs(off - Strand(cut, size, knots, amp, i.more.y, seed, bold).x - lean * (s - cut) * size - twig.x) / sqrt(1.0 + pow(lean + twig.y / (reach * size), 2.0));
                    deep = max(deep, max(0.55, i.info.w * (b == 0 ? 0.3 : 0.2) * (1.0 - y)) - slip);
                }
                if (deep < 0.0) discard;
                float tone = deep < 1.0 || i.info.w < 2.8 ? 1.0 : 0.0; // 가는 줄기는 흰 실로 보이지 않게 노랑으로만
                if (k > 0.62) tone += 1.0;
                if (k > 0.86) tone += 1.0;
                return half4(Tone(tone) * (tone < 0.5 ? _Glow : 1.0), 1.0);
            }

            // 불티: 긴 축을 따라 한 칸씩 짚는다. 도트가 끊기거나 겹치지 않는다
            float2 from = i.shape.xy, d = i.shape.zw - from, q = cell - from;
            bool bWide = abs(d.x) >= abs(d.y);
            float span = bWide ? d.x : d.y, at = bWide ? q.x : q.y, other = bWide ? q.y : q.x, slope = bWide ? d.y : d.x;
            if (at * (span < 0.0 ? -1.0 : 1.0) < 0.0 || abs(at) > abs(span)) discard;
            if (other != floor((abs(span) < 0.5 ? 0.0 : slope * at / span) + 0.5)) discard;
            return half4(Tone(i.info.w), 1.0);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusShockPulse2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusShockPulseForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
