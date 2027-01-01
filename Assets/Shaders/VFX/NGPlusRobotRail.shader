Shader "Custom/VFX/NGPlusRobotRail"
{
    // 새 게임+ 벌목 로봇+ 레일포의 입자·연기·장전 입자·섬광. 좌표는 화면 칸(32칸 = 1유닛, y 아래)이고 월드로는 (x/32, -y/32)다.
    //  - NG_RAIL_BORN(기본): 태어날 때 한 번 쓴 입자(. + x)와 연기 덩어리(원·초승달). _Clock으로 나이를 센다.
    //  - NG_RAIL_CHARGE: 장전. 1칸 입자가 포구로 모이고 빛 덩어리가 커진다. 자리·진행은 렌더러 속성으로 받는다.
    //  - NG_RAIL_SPRITE: 섬광 시트를 색 이름대로 이 재질의 팔레트로 칠한다(과열이면 파랑).
    // 색은 모두 1.0을 넘지 않는 불투명 단색이다. 칸은 비어 있거나 가득 찬다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _W ("White", Color) = (1, 1, 1, 1)
        _Y ("Yellow", Color) = (1, 0.956863, 0.376471, 1)
        _O ("Orange", Color) = (0.984314, 0.631373, 0.211765, 1)
        _R ("Red", Color) = (0.843137, 0.329412, 0.094118, 1)
        _A ("Amber", Color) = (0.984314, 0.8, 0.211765, 1)
        _V ("Vermilion", Color) = (0.984314, 0.505882, 0.211765, 1)
        _Dust0 ("Dust Light", Color) = (0.933333, 0.894118, 0.807843, 1)
        _Dust1 ("Dust Mid", Color) = (0.839216, 0.784314, 0.690196, 1)
        _Dust2 ("Dust Dark", Color) = (0.721569, 0.666667, 0.596078, 1)
        // 섬광 시트에 찍힌 색(바꾸지 않는다)
        _KeyW ("Sheet White", Color) = (1, 1, 1, 1)
        _KeyY ("Sheet Yellow", Color) = (1, 0.956863, 0.376471, 1)
        _KeyA ("Sheet Amber", Color) = (0.984314, 0.8, 0.211765, 1)
        _KeyV ("Sheet Vermilion", Color) = (0.984314, 0.505882, 0.211765, 1)
        _KeyR ("Sheet Red", Color) = (0.741176, 0.298039, 0.082353, 1)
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

        half4 _W, _Y, _O, _R, _A, _V, _Dust0, _Dust1, _Dust2;

        // 색 번호: 1 W, 2 Y, 3 O, 4 R, 5 A, 6 V, 8~10 먼지
        half4 Pal(int c)
        {
            half3 rgb = c <= 1 ? _W.rgb : c == 2 ? _Y.rgb : c == 3 ? _O.rgb : c == 4 ? _R.rgb : c == 5 ? _A.rgb : c == 6 ? _V.rgb
                : c == 8 ? _Dust0.rgb : c == 9 ? _Dust1.rgb : _Dust2.rgb;
            return half4(rgb, 1.0h);
        }

        float2 Corner(uint k) { return float2(k == 1u || k == 2u, k > 1u); }
        float4 CellToClip(float2 s) { return TransformWorldToHClip(float3(s.x / 32.0, -s.y / 32.0, 0.0)); }
        float4 HiddenClip() { return float4(2.0, 2.0, 2.0, 1.0); }
        float Round(float v) { return floor(v + 0.5); }

        // 지름 d칸 원 안의 칸인가(q = 왼쪽 위에서 센 칸)
        bool InDisc(float2 q, float d)
        {
            float r = d * 0.5;
            float k = d < 5.0 ? r * r + 0.05 : (r - 0.12) * (r - 0.12) + 0.3;
            float2 v = q + 0.5 - r;
            return q.x >= 0.0 && q.y >= 0.0 && q.x < d && q.y < d && dot(v, v) <= k;
        }

        // 1칸 굵기의 . + x (q = 가운데에서 센 칸, shape 0 . / 1 + / 2 x, n = 팔 길이)
        bool InMark(float2 q, int shape, float n)
        {
            float2 a = abs(q);
            if (shape == 0 || n < 0.5) return a.x + a.y < 0.5;
            if (shape == 1) return min(a.x, a.y) < 0.5 && max(a.x, a.y) < n + 0.5;
            return abs(a.x - a.y) < 0.5 && a.x < n + 0.5;
        }

        #if defined(NG_RAIL_SPRITE)

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);
        half4 _KeyW, _KeyY, _KeyA, _KeyV, _KeyR;

        struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

        Varyings vert(Attributes input)
        {
            Varyings o;
            o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            o.uv = input.uv;
            return o;
        }

        void Nearest(half3 c, half4 key, int index, inout half best, inout int picked)
        {
            half3 d = c - key.rgb;
            half dist = dot(d, d);
            if (dist < best) { best = dist; picked = index; }
        }

        half4 frag(Varyings i) : SV_Target
        {
            half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
            if (t.a < 0.5h) discard;
            half best = 100.0h;
            int picked = 1;
            Nearest(t.rgb, _KeyW, 1, best, picked);
            Nearest(t.rgb, _KeyY, 2, best, picked);
            Nearest(t.rgb, _KeyA, 5, best, picked);
            Nearest(t.rgb, _KeyV, 6, best, picked);
            Nearest(t.rgb, _KeyR, 4, best, picked);
            return Pal(picked);
        }

        #elif defined(NG_RAIL_CHARGE)

        float _Charge;  // 장전 진행(0~1)
        float4 _Muzzle; // xy = 빛이 모이는 칸
        float _Seed;
        float _Anim;    // 깜박임 시계(초)

        // 게임 C#·시안과 같은 정수 섞기
        float Hash(int a, int b, int c)
        {
            uint h = (uint)(a + 1) * 0x9e3779b9u + (uint)(b + 7) * 0x7feb352du + (uint)(c + 3) * 0x51ed270bu;
            h = (h ^ (h >> 16)) * 0x7feb352du;
            h = (h ^ (h >> 15)) * 0x846ca68bu;
            return (float)((h ^ (h >> 16)) >> 8) * (1.0 / 16777216.0);
        }

        struct Attributes { float2 id : TEXCOORD0; uint vid : SV_VertexID; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 local : TEXCOORD0;
            nointerpolation int3 p : TEXCOORD1; // 종류(0 입자, 1 덩어리), 모양 또는 반지름, 색
        };

        Varyings vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            int i = (int)input.id.x;
            float u = _Charge;
            float2 c = _Muzzle.xy;
            if (u <= 0.0) { o.positionCS = HiddenClip(); return o; }

            if (i < 34)
            {
                int seed = (int)round(_Seed);
                float b = 0.8 * sqrt(Hash(i, seed, 4));
                float k = (u - b) / 0.4;
                if (u >= 1.0 || k < 0.0 || k > 1.0) { o.positionCS = HiddenClip(); return o; }
                float r = lerp(10.0, 19.0, Hash(i, 5, 0)) * (1.0 - pow(abs(k), 2.2));
                float a = i * 2.39996;
                float2 pos = c + float2(cos(a), sin(a)) * r;
                float2 corner = Corner(input.vid & 3u) * 3.0;
                o.positionCS = CellToClip(floor(pos + 0.5) - 1.0 + corner);
                o.local = corner;
                o.p = int3(0, r < 8.0 ? 0 : (int)fmod(i + floor(_Anim * 11.0), 3.0), i % 3 != 0 ? 2 : 3);
                return o;
            }

            // 빛 덩어리(u가 0.62를 넘으면 스프라이트가 대신한다)
            if (u > 0.62) { o.positionCS = HiddenClip(); return o; }
            float odd = fmod(floor(_Anim * 12.0), 2.0);
            int radius = (int)Round(lerp(2.0, 5.0, u / 0.62)) + (odd > 0.5 && u > 0.3 ? 1 : 0);
            float2 box = Corner(input.vid & 3u) * 16.0;
            o.positionCS = CellToClip(c - 8.0 + box);
            o.local = box - 8.0;
            o.p = int3(1, radius, 0);
            return o;
        }

        half4 frag(Varyings i) : SV_Target
        {
            float2 q = floor(i.local);
            if (i.p.x == 0)
            {
                if (!InMark(q - 1.0, i.p.y, 1.0)) discard;
                return Pal(i.p.z);
            }
            // q = 가운데 칸 기준. 원의 왼쪽 위 칸은 floor(c - d/2 + 0.5)
            int r = i.p.y;
            float d = r * 2 - 4;
            if (r > 2 && InDisc(q - floor(0.5 - d * 0.5), d)) return Pal(1);
            d = r * 2 - 1;
            if (r > 1 && InDisc(q - floor(0.5 - d * 0.5), d)) return Pal(2);
            d = r * 2 + 1;
            if (InDisc(q - floor(0.5 - d * 0.5), d)) return Pal(3);
            discard;
            return 0;
        }

        #else

        float _Clock;

        // a = x, y, vx, vy / b = 태어난 때, 수명, 감속, 중력(아래로) / c = 색 바뀌는 때 셋, 정보(종류 + 모양 x 2 + 색 x 8)
        // d = 입자: 흔들 폭, 흔들 빠르기, 위상, 크기 / 연기: 파먹고 남는 방향 x, y, 파먹기 시작(-1 없음), 지름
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
            float2 local : TEXCOORD0;
            nointerpolation int4 p : TEXCOORD1;    // 종류, 모양, 색, 팔 길이 또는 지름
            nointerpolation float4 moon : TEXCOORD2; // 파먹는 원의 중심(칸, 왼쪽 위 기준), 반지름, 켜짐
        };

        Varyings vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            float4 a = input.a, b = input.b, c = input.c, d = input.d;
            float age = _Clock - b.x;
            float life = b.y;
            if (age < 0.0 || age >= life) { o.positionCS = HiddenClip(); return o; }
            float k = age / life;
            int info = (int)round(c.w);
            int kind = info & 1;
            int shape = (info >> 1) & 3;
            int color = info >> 3;
            float e = b.z > 0.0 ? (1.0 - exp(-b.z * age)) / b.z : age;
            float2 pos = a.xy + a.zw * e;
            pos.y += 0.5 * b.w * age * age;

            if (kind == 0)
            {
                if (d.x != 0.0) pos.x += sin(age * d.y + d.z) * d.x * min(1.0, age * 4.0);
                if (color == 0) color = age < c.x ? 1 : age < c.y ? 2 : age < c.z ? 3 : 4;
                // 굵기는 늘 1칸이고 팔 길이만 0~2칸이다. 사각형은 팔 길이에 맞춘다
                float n = k > 0.72 ? 0.0 : min(2.0, Round(d.w * (1.0 - k * k)));
                float2 corner = Corner(input.vid & 3u) * (n * 2.0 + 1.0);
                o.positionCS = CellToClip(floor(pos + 0.5) - n + corner);
                o.local = corner;
                o.p = int4(0, shape, color, (int)n);
                return o;
            }

            if (age < c.x) color = 2;
            else if (age < c.y) color = 3;
            bool bSmoke = (shape & 1) != 0;
            float g = d.w * min(1.0, (bSmoke ? 0.42 : 0.62) + age * (bSmoke ? 7.0 : 9.0));
            bool bMoon = d.z >= 0.0 && k > d.z;
            float size = bMoon || d.z >= 0.0 ? g : g * (1.0 - pow(abs(k), 2.2));
            size = min(34.0, Round(size));
            if (size < 1.0) { o.positionCS = HiddenClip(); return o; }
            float2 origin = floor(pos - size * 0.5 + 0.5);
            if (bMoon)
            {
                float t = (k - d.z) / (1.0 - d.z);
                float r = size * 0.5;
                float shift = lerp(1.9 * r, 0.12 * r, t);
                o.moon = float4(r - d.x * shift, r - d.y * shift, r * lerp(0.86, 1.02, t), 1.0);
            }
            float2 box = Corner(input.vid & 3u) * size;
            o.positionCS = CellToClip(origin + box);
            o.local = box;
            o.p = int4(1, shape, color, (int)size);
            return o;
        }

        half4 frag(Varyings i) : SV_Target
        {
            float2 q = floor(i.local);
            if (i.p.x == 0)
            {
                if (!InMark(q - i.p.w, i.p.y, i.p.w)) discard;
                return Pal(i.p.z);
            }
            if (!InDisc(q, i.p.w)) discard;
            if (i.moon.w > 0.5)
            {
                float2 v = q + 0.5 - i.moon.xy;
                if (dot(v, v) <= i.moon.z * i.moon.z) discard;
            }
            return Pal(i.p.z);
        }

        #endif
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotRail2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local NG_RAIL_BORN NG_RAIL_CHARGE NG_RAIL_SPRITE
            #pragma target 3.5
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotRailForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local NG_RAIL_BORN NG_RAIL_CHARGE NG_RAIL_SPRITE
            #pragma target 3.5
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
