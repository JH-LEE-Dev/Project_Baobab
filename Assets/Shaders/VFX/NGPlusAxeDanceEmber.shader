Shader "Custom/VFX/NGPlusAxeDanceEmber"
{
    // 새 게임+ 도끼군무의 불 알갱이. 알갱이마다 CPU는 4바이트 번호(또는 태어날 때 한 번 쓴 값)만 넘기고, 자리와 크기는 정점 셰이더가 시간으로 계산한다.
    //  - 기본(키워드 없음): 초승달에서 피어오르는 알갱이. 표(_Tab)와 베기별 값(_Slash)으로 계산한다. _Band가 0이면 앞쪽, 1이면 나무 뒤쪽 알갱이만 낸다.
    //  - NG_EMBER_COLUMN: 나무에 붙은 불과 솟는 불길. 기둥별 값(_ColumnA, _ColumnB)으로 계산한다.
    //  - NG_EMBER_BORN: 태어날 때 한 번 쓴 불씨(불티·재·잔상 불씨). _Clock으로 나이를 센다.
    // 좌표는 시안과 같은 화면 칸(y 아래)이고 월드로는 (x/32, -y/32)다. 배열과 표는 실행 중에 만든 재질 사본에만 넣는다.
    // 재질 값을 CBUFFER에 담지 않아 SRP 배처를 쓰지 않는다(배열이 재질 사본별로 정확히 올라간다).
    Properties
    {
        _ColorWhite ("White (심지)", Color) = (1, 0.953, 0.824, 1)
        _ColorYellow ("Yellow (밝은 불)", Color) = (1, 0.604, 0.290, 1)
        _ColorOrange ("Orange (몸통)", Color) = (0.949, 0.165, 0.165, 1)
        _ColorRed ("Red (가장자리)", Color) = (0.588, 0.063, 0.227, 1)
        _WhiteGlow ("White Glow (심지 칸 HDR 배율)", Float) = 1.75
        _Band ("Band (0 앞, 1 뒤)", Float) = 0
        _Clock ("Clock", Float) = 0
        [NoScaleOffset] _Tab ("Grain Table", 2D) = "black" {}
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

        half4 _ColorWhite;
        half4 _ColorYellow;
        half4 _ColorOrange;
        half4 _ColorRed;
        float _WhiteGlow;
        float _Band;
        float _Clock;

        // 색 번호: 1 심지, 2 밝은 불, 3 몸통, 4 가장자리
        half4 Level(int c)
        {
            if (c <= 1) return half4(_ColorWhite.rgb * (half)_WhiteGlow, 1.0h);
            if (c == 2) return half4(_ColorYellow.rgb, 1.0h);
            if (c == 3) return half4(_ColorOrange.rgb, 1.0h);
            return half4(_ColorRed.rgb, 1.0h);
        }

        // C# 쪽 Hash와 같은 정수 섞기
        float Hash(int a, int b)
        {
            uint h = (uint)a * 374761393u + (uint)b * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return (float)((h ^ (h >> 16)) >> 8) * (1.0 / 16777216.0);
        }

        float4 ScreenToClip(float2 s) { return TransformObjectToHClip(float3(s.x / 32.0, -s.y / 32.0, 0.0)); }
        float4 HiddenClip() { return float4(2.0, 2.0, 2.0, 1.0); }
        float2 Corner(uint k) { return float2(k == 1u || k == 2u, k > 1u); }

        // 알갱이 도장: 1칸, 2x2, 십자, 4x4, 5x5, 6x6(모서리를 깎은 동그라미)
        int DotSize(float r) { return r < 0.8 ? 1 : r < 1.35 ? 2 : r < 1.9 ? 3 : r < 2.6 ? 4 : r < 3.4 ? 5 : 6; }
        bool DotCut(int2 q, int n) { return n > 2 && min(q.x, n - 1 - q.x) + min(q.y, n - 1 - q.y) < 1; }

        #if defined(NG_EMBER_COLUMN)

        float4 _ColumnA[640]; // x, 밑동 y, 높이, 폭
        float4 _ColumnB[640]; // 진행(0~1), 시간, 씨앗값, 안 씀

        struct Attributes { uint id : TEXCOORD0; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 local : TEXCOORD0;
            nointerpolation int2 c : TEXCOORD1; // 색, 크기
        };

        Varyings vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            uint column = input.id >> 8;
            int j = (int)((input.id >> 2) & 63u);
            float4 a = _ColumnA[column];
            float4 b = _ColumnB[column];
            float k = b.x;
            float t = b.y;
            int sd = (int)round(b.z);
            float x = a.x, by = a.y, h = a.z, w = a.w;

            float fadeK = saturate((k - 0.4) / 0.6);
            float fd = 1.0 - fadeK * fadeK * (3.0 - 2.0 * fadeK);
            int n = (int)floor(8.0 + h * 0.75 + 0.5);
            if (fd < 0.06 || j >= n) { o.positionCS = HiddenClip(); return o; }
            float rise = 1.0 - saturate(k * 3.2);
            float up = 1.0 - rise * rise * rise;
            float total = t * 2.1 + Hash(sd, 3);
            int first = (int)ceil((1.0 - frac(total)) * n) - 1;
            int i = first - j; // 먼저 태어난 것부터
            if (i < 0) i += n; // first와 j가 모두 0~n-1이라 한 번만 더하면 된다
            float ph0 = total + (float)i / n;
            float ph = frac(ph0);
            int cy = (int)floor(ph0);
            float ra = Hash(i + cy * 7, sd);
            float rb = Hash(i + cy * 13, sd + 4);
            float r = w * (0.3 + 0.5 * ra) * (1.0 - pow(abs(ph), 1.4)) * (0.35 + 0.65 * fd);
            float px = floor(x + (rb - 0.5) * w * 2.3 * (1.0 - ph * 0.6) + sin(ph * 6.0 + ra * 6.0) * 1.6 + 0.5);
            float py = floor(by - ph * h * up * (0.65 + 0.5 * ra) + 0.5);
            float q = ph + (rb - 0.5) * 0.16;
            int size = DotSize(r);
            float2 p = float2(px, py) - (size == 2 ? 0 : size >> 1);
            float2 corner = Corner(input.id & 3u) * size;
            o.positionCS = ScreenToClip(p + corner);
            o.local = corner;
            o.c = int2(q < 0.33 ? 2 : q < 0.64 ? 3 : 4, size);
            return o;
        }

        half4 frag(Varyings i) : SV_Target
        {
            int2 q = (int2)floor(i.local);
            if (DotCut(q, i.c.y)) discard;
            return Level(i.c.x);
        }

        #elif defined(NG_EMBER_BORN)

        // 불티(종류 6): a = x, y, vx, vy / b = 태어난 때, 수명, 끌림, 솟는 힘 / c = 6, 크기, 위상, 안 씀
        // 재(종류 7):   a = x, y, vx, vy / b = 태어난 때, 수명, 끌림, 솟는 힘 / c = 7, 모양, 위상, 안 씀
        // 잔상 불씨(8): a = x, y, 진행 방향 / b = 태어난 때, 수명, 난수 a, 난수 c / c = 8, 난수 b, 옆 퍼짐, 안 씀
        struct Attributes
        {
            float4 a : TEXCOORD0;
            float4 b : TEXCOORD1;
            float4 c : TEXCOORD2;
            uint vid : SV_VertexID;
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 local : TEXCOORD0;
            nointerpolation int4 p : TEXCOORD1; // 종류, 색, 모양 값, 꼬리 방향
        };

        Varyings vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            float4 a = input.a, b = input.b, c = input.c;
            float age = _Clock - b.x;
            float life = b.y;
            if (age < 0.0 || age >= life) { o.positionCS = HiddenClip(); return o; }
            float u = age / life;
            int kind = (int)round(c.x);
            float2 center;
            int color = 1;
            int shape = 0;
            int trail = 0;

            if (kind == 8)
            {
                float ea = b.z, ec = b.w, eb = c.y, wide = c.z;
                float e = 1.0 - exp(-5.0 * age);
                float off = (eb - 0.5) * (4.0 + 4.0 * ea) * wide + (eb - 0.5) * 13.0 * wide * e * (0.4 + ea);
                float back = -(4.0 + 14.0 * ec) * e * 0.5;
                float2 dir = a.zw;
                center.x = a.x - dir.y * off - dir.x * back + sin(age * 7.0 + ea * 9.0) * 2.2 * u;
                center.y = a.y + dir.x * off - dir.y * back + age * age * 30.0 * ec - age * (16.0 + 26.0 * ea);
                // 시안의 색 단계(4 심지 ~ 1 가장자리)를 그대로 넘기고 프래그먼트에서 번호를 바꾼다
                color = u < 0.16 && ea > 0.5 ? 4 : u < 0.42 ? 3 : u < 0.74 ? 2 : 1;
                float s = (1.0 - u) * (0.7 + 0.6 * ec);
                shape = (s > 0.42 ? 1 : 0) | (s > 0.62 ? 2 : 0) | (s > 0.95 && ea > 0.7 ? 4 : 0) | (ec > 0.5 ? 8 : 0) | (u > 0.3 ? 16 : 0);
            }
            else
            {
                float drag = max(0.001, b.z);
                float up = b.w;
                float ph = c.z;
                // 바람은 태어난 자리와 때로 한 번 정한다
                float weight = kind == 7 ? 210.0 : 90.0;
                float fx = (sin(a.y * 0.045 + b.x * 2.3 + ph * 0.25) + sin(a.x * 0.028 - b.x * 1.7)) * weight;
                float fy = sin(a.x * 0.05 + b.x * 2.9 + ph * 0.25) * weight * 0.45 - up;
                float decay = exp(-drag * age);
                float ed = (1.0 - decay) / drag;
                center.x = a.x + a.z * ed + fx * (age - ed) / drag;
                center.y = a.y + a.w * ed + fy * (age - ed) / drag;
                if (kind == 6)
                {
                    float r = c.y * (1.0 - pow(abs(u), 1.4));
                    shape = DotSize(r);
                    float q = u + ph * 0.022;
                    color = q < 0.4 ? 2 : q < 0.72 ? 3 : 4;
                }
                else
                {
                    color = u < 0.1 ? 1 : u < 0.42 ? 2 : u < 0.74 ? 3 : 4;
                    int full = (int)round(c.y);
                    shape = u < 0.4 ? full : u < 0.66 ? (full != 0 ? (full == 4 ? 1 : 3) : 0) : 0;
                    float vx = a.z * decay + fx * ed;
                    float vy = a.w * decay + fy * ed;
                    trail = abs(vx) >= abs(vy) ? (vx > 0.0 ? 0 : 1) : (vy > 0.0 ? 2 : 3);
                }
            }

            float2 cell = floor(center + 0.5);
            float2 corner = Corner(input.vid & 3u) * 7.0;
            o.positionCS = ScreenToClip(cell - 3.0 + corner);
            o.local = corner;
            o.p = int4(kind, color, shape, trail);
            return o;
        }

        half4 frag(Varyings i) : SV_Target
        {
            int2 q = (int2)floor(i.local) - 3; // 가운데 칸에서 떨어진 자리(y 아래)
            int kind = i.p.x;
            int color = i.p.y;
            int shape = i.p.z;

            if (kind == 6)
            {
                int2 d = q + (shape == 2 ? 0 : shape >> 1);
                if (any(d < 0) || any(d >= shape) || DotCut(d, shape)) discard;
                return Level(color);
            }

            if (kind == 7)
            {
                bool bOn = all(q == int2(0, 0));
                int2 aq = abs(q);
                if (shape == 1) bOn = bOn || aq.x + aq.y == 1;
                else if (shape == 2) bOn = bOn || (aq.x == 1 && aq.y == 1);
                else if (shape == 3)
                {
                    int2 tail = i.p.w == 0 ? int2(-1, 0) : i.p.w == 1 ? int2(1, 0) : i.p.w == 2 ? int2(0, -1) : int2(0, 1);
                    bOn = bOn || all(q == tail);
                }
                else if (shape == 4) bOn = all(q >= 0) && all(q <= 1);
                if (!bOn) discard;
                return Level(color);
            }

            // 잔상 불씨: 같은 칸이 겹치면 밝은 쪽이 이긴다
            int best = 0;
            int side = (shape & 8) != 0 ? 1 : -1;
            if (all(q == int2(0, 0))) best = color;
            if ((shape & 1) != 0 && all(q == int2(side, 0))) best = max(best, max(1, color - ((shape & 16) != 0 ? 1 : 0)));
            if ((shape & 2) != 0)
            {
                if (all(q == int2(0, 1))) best = max(best, color);
                if (all(q == int2(side, 1))) best = max(best, max(1, color - 1));
            }
            if ((shape & 4) != 0 && (all(q == int2(-1, 0)) || all(q == int2(0, -1)))) best = max(best, color - 1);
            if (best < 1) discard;
            return Level(5 - best);
        }

        #else

        float4 _Slash[512]; // 베기마다 네 칸: (가운데 x, y, 반지름, 장) (e1, e2) (크기, 두께, 표 줄, 0) (벤 자리 x, y, 눕힌 기울기, 0)
        Texture2D<float4> _Tab; // 줄 = 베기 모양, 두 칸이 알갱이 하나: (태어난 장, 수명, 각도, 안쪽 비율) (솟는 높이, 크기, 색 치우침, 흔들 위상)

        struct Attributes { uint id : TEXCOORD0; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 local : TEXCOORD0;
            nointerpolation int2 c : TEXCOORD1; // 색, 크기
        };

        Varyings vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            uint slot = input.id >> 11;
            int grain = (int)((input.id >> 2) & 511u);
            float4 s0 = _Slash[slot * 4];
            float4 s1 = _Slash[slot * 4 + 1];
            float4 s2 = _Slash[slot * 4 + 2];
            float4 s3 = _Slash[slot * 4 + 3];
            int row = (int)round(s2.z);
            float4 A = _Tab.Load(int3(grain * 2, row, 0));
            float4 C = _Tab.Load(int3(grain * 2 + 1, row, 0));
            float fr = s0.w;
            float t = (fr - A.x) / max(0.001, A.y);
            if (t <= 0.0 || t >= 1.0 || fr > 9.2) { o.positionCS = HiddenClip(); return o; }

            float r = s0.z - A.w * s2.y * 0.8;
            float su, cu;
            sincos(A.z, su, cu);
            float2 p = s0.xy + (r * su) * s1.xy + (r * cu) * s1.zw;
            float z = C.x * s2.x * pow(abs(t), 0.8);
            float rr = C.y * (1.0 - pow(abs(t), 1.5));
            float cc = t * 1.05 + C.z;
            p.x += sin(t * 5.0 + C.w) * 2.2;
            p.y -= z;
            int size = DotSize(rr);
            // 1칸으로 작아진 베기 알갱이는 그리지 않는다(시안과의 겹침이 더 높다)
            if (size == 1) { o.positionCS = HiddenClip(); return o; }
            p = floor(p + 0.5) - (size == 2 ? 0 : size >> 1);
            float2 middle = p + size * 0.5;
            float depth = (middle.y - s3.y) - s3.z * (middle.x - s3.x);
            if ((depth < -0.5) != (_Band > 0.5)) { o.positionCS = HiddenClip(); return o; }

            float2 corner = Corner(input.id & 3u) * size;
            o.positionCS = ScreenToClip(p + corner);
            o.local = corner;
            o.c = int2(cc < 0.27 ? 2 : cc < 0.62 ? 3 : 4, size);
            return o;
        }

        half4 frag(Varyings i) : SV_Target
        {
            int2 q = (int2)floor(i.local);
            if (DotCut(q, i.c.y)) discard;
            return Level(i.c.x);
        }

        #endif
        ENDHLSL

        Pass
        {
            Name "NGPlusAxeDanceEmber2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ NG_EMBER_COLUMN NG_EMBER_BORN
            #pragma target 3.5
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusAxeDanceEmberForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ NG_EMBER_COLUMN NG_EMBER_BORN
            #pragma target 3.5
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
