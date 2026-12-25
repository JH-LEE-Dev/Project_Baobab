Shader "Custom/VFX/NGPlusAxeDanceFx"
{
    // 새 게임+ 도끼군무의 불꽃 모양. CPU(VFX_NGPlusAxeDance)는 모양을 감싸는 띠만 만들고, 칸마다 무슨 색인지는 여기서 계산한다.
    // 칸은 월드 32PPU 격자에 고정한다. 색은 뜨거운 순서로 네 가지(심지·밝은 불·몸통·가장자리)를 딱 끊어 불투명하게 찍고, 심지 칸만 블룸 문턱을 넘는다.
    // 색 이름은 예전 불꽃색(흰·노랑·주황·빨강)에서 왔고 지금 값은 진홍 불이다. 점으로 찍는 이펙트(VFX_NGPlusAxeDance)와 알갱이(NGPlusAxeDanceEmber)도 이 재질의 색을 읽는다.
    // d3.x = 모양: 0 초승달(굴러 베기), 3 날이 쓸고 간 면, 4 나무를 도는 초승달(회전 베기),
    //              5 잔상 띠, 6 감아 치기 초승달, 7 감아 치기의 바닥 비침, 8 벤 자리의 틈
    // 감아 치기와 틈은 시안과 같은 화면 칸(y 아래) 좌표를 받는다. _Core가 1이면 감아 치기와 틈의 심지·밝은 불만 한 번 더 찍는다(알갱이 위).
    Properties
    {
        _ColorWhite ("White (심지)", Color) = (1, 0.953, 0.824, 1)
        _ColorYellow ("Yellow (밝은 불)", Color) = (1, 0.604, 0.290, 1)
        _ColorOrange ("Orange (몸통)", Color) = (0.949, 0.165, 0.165, 1)
        _ColorRed ("Red (가장자리)", Color) = (0.588, 0.063, 0.227, 1)
        _WhiteGlow ("White Glow (흰 칸 HDR 배율)", Float) = 1.75
        _Core ("Core Only (0 모두, 1 심지와 밝은 불만)", Float) = 0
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
            half4 _ColorYellow;
            half4 _ColorOrange;
            half4 _ColorRed;
            float _WhiteGlow;
            float _Core;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float4 d0 : TEXCOORD0;
            float4 d1 : TEXCOORD1;
            float4 d2 : TEXCOORD2;
            float4 d3 : TEXCOORD3;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 worldPos : TEXCOORD0;
            float4 d0 : TEXCOORD1;
            float4 d1 : TEXCOORD2;
            float4 d2 : TEXCOORD3;
            float4 d3 : TEXCOORD4;
        };

        Varyings vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            o.positionCS = TransformObjectToHClip(input.positionOS);
            o.worldPos = TransformObjectToWorld(input.positionOS).xy;
            o.d0 = input.d0;
            o.d1 = input.d1;
            o.d2 = input.d2;
            o.d3 = input.d3;
            // 심지만 찍는 재질은 다른 모양을 아예 그리지 않는다
            int shape = (int)round(input.d3.x);
            if (_Core > 0.5 && shape != 6 && shape != 8) o.positionCS = float4(2.0, 2.0, 2.0, 1.0);
            return o;
        }

        // C# 쪽 Hash와 같은 정수 섞기
        float Hash(int a, int b)
        {
            uint h = (uint)a * 374761393u + (uint)b * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return (float)((h ^ (h >> 16)) >> 8) * (1.0 / 16777216.0);
        }

        float Smooth01(float t) { return t * t * (3.0 - 2.0 * t); }

        float Noise1(float x, int s)
        {
            float i = floor(x);
            return lerp(Hash((int)i, s), Hash((int)i + 1, s), Smooth01(x - i));
        }

        // 안쪽이 불꽃처럼 찢기는 톱니
        float Tongue(float z, int sd)
        {
            float i = floor(z);
            float f = z - i;
            float shape = f < 0.8 ? pow(abs(f / 0.8), 1.7) : Smooth01((1.0 - f) / 0.2);
            return (0.35 + 0.65 * Hash((int)i, sd)) * shape;
        }

        half4 Level(int c)
        {
            if (c <= 0) return half4(_ColorWhite.rgb * (half)_WhiteGlow, 1.0h);
            if (c == 1) return half4(_ColorYellow.rgb, 1.0h);
            if (c == 2) return half4(_ColorOrange.rgb, 1.0h);
            return half4(_ColorRed.rgb, 1.0h);
        }

        half4 Crescent(float2 cell, float4 d0, float4 d1, float4 d2, float4 d3)
        {
            float2 a = d1.xy;
            float2 b = d1.zw;
            float det = a.x * b.y - a.y * b.x;
            float2 dx = cell - d0.xy;
            float u = (dx.x * b.y - dx.y * b.x) / det;
            float v = (dx.y * a.x - dx.x * a.y) / det;
            float radius = d0.z;
            float halfAngle = d0.w;
            float thickness = d2.x;
            float thin = d2.y;
            float flow = d2.z;
            float lick = d2.w;
            int sd = (int)round(d3.y);

            float q = u * u + v * v;
            float inner = max(0.0, radius - thickness);
            clip(radius * radius - q);
            clip(q - inner * inner);
            if (u < 0.0 && halfAngle < 1.57) discard;
            float th = atan2(v, u);
            clip(halfAngle - abs(th));
            float shrink = thin * 0.3;
            float s = ((th / halfAngle + 1.0) * 0.5 - shrink) / (1.0 - 2.0 * shrink);
            if (s <= 0.0 || s >= 1.0) discard;
            float d = radius - sqrt(q);
            float p = pow(abs(sin(PI * s)), 0.8);
            float t = max(thickness * p * pow(abs(1.0 - thin), 1.25) * (1.0 - lick * Tongue(s * 8.0 + flow, sd)), min(1.2, p * 4.0));
            if (d >= t) discard;

            float l = d / t + thin * 0.25;
            int c = l < 0.15 ? 0 : (l < 0.42 ? 1 : (l < 0.74 ? 2 : 3));
            if (c > 1 && Noise1(s * 9.0 - flow * 2.2, (int)floor(d * 0.5) * 3 + sd) > 0.74) c -= 1;
            return Level(c);
        }

        // e = 날 바깥에서 안쪽으로 잰 거리, s = 날이 지나온 길이, A = 나이(0~1), len = 바깥에서 안쪽까지
        half4 Swath(float4 d0, float4 d1)
        {
            float e = d0.x;
            float s = d0.y;
            float age = d0.z;
            float len = d0.w;
            float width = d1.x;
            int sd = (int)round(d1.y);
            if (age >= 1.0) discard;
            age = max(age, 0.0);
            float k = 1.0 - age;

            float depth = len * width * min(1.0, 0.12 + age * 6.0) * pow(abs(k), 0.8) * (0.72 + 0.4 * Noise1(s * 0.035, sd));
            float heat;
            if (depth < 1.2)
            {
                if (abs(e) > 0.9 || k * 2.5 < 0.45) discard;
                heat = k * 0.8;
            }
            else
            {
                if (e < -0.5 || e > depth) discard;
                float c = max(e, 0.0) / depth;
                float streak = Noise1(e * 0.42 + sd, sd + 2) * 0.34 + Noise1(s * 0.05 + e * 0.2, sd + 4) * 0.2;
                heat = pow(abs(1.0 - c), 1.25) * (1.1 - age * 0.55) * (0.74 + streak) * (1.0 - age * 0.45) + 0.03;
                if (min(1.0, (1.0 - c) * 2.1) * min(1.0, k * 3.0) < 0.45) discard;
            }
            return Level(heat > 0.8 ? 0 : (heat > 0.52 ? 1 : (heat > 0.23 ? 2 : 3)));
        }

        // 나무를 도는 초승달. 머리에서 꼬리로 가며 가늘어지고, 나이가 들면 결을 따라 비어 간다.
        // d0 = 가운데, 반지름, 두께 / d1 = 머리 각도, 길이(라디안), 나이(0~1), 뜨거움 / d2 = 도는 면의 기울기(cos, sin), 도는 쪽(±1)
        half4 Orbit(float2 cell, float4 d0, float4 d1, float4 d2, float4 d3)
        {
            const float flat = 0.64; // 도는 면의 세로 눌림
            float2 e1 = float2(d2.x, -d2.y);
            float2 e2 = float2(-d2.y, -d2.x) * flat;
            float2 dx = cell - d0.xy;
            float u = -(dx.x * e2.y - dx.y * e2.x) / flat;
            float v = -(dx.y * e1.x - dx.x * e1.y) / flat;
            float radius = d0.z;
            float len = d1.y;
            float age = d1.z;
            int sd = (int)round(d3.y);

            float q = sqrt(u * u + v * v);
            float turn = (d1.x - atan2(v, u)) * d2.z / TWO_PI;
            float l = (turn - floor(turn)) * TWO_PI / len;
            if (l >= 1.0) discard;

            float d = radius * (1.0 - 0.2 * l * l) - q;
            if (d < 0.0) discard;
            float head = clamp(0.62 / len, 0.16, 0.6);
            float shape = l < head ? pow(abs(l / head), 0.85) : pow(abs(1.0 - (l - head) / (1.0 - head)), 0.72);
            float w = d0.w * shape * (1.0 - age * age * 0.55) * (0.86 + 0.3 * Noise1(l * 9.0, sd));
            if (w < 1.6 || d >= w) discard;

            float k = d / w;
            float streak = 0.5 + 0.5 * sin(d * 0.8 + 2.2 * sin(d * 0.31 + sd));
            float cut = l * 0.95 + k * 0.18 + age * 1.25;
            if (cut > 0.66 && streak < (cut - 0.66) * 1.5) discard;

            float z = k * (0.75 + l * 0.5) + l * 0.42 + age * 0.5 - d1.w;
            return Level(z < 0.26 ? 0 : (z < 0.46 ? 1 : (z < 0.8 ? 2 : 3)));
        }

        // // 감아 치기. 시안의 칸 계산을 그대로 옮겼다. 좌표는 화면 칸(y 아래)

        // 장(0~9)마다: 날끝이 간 만큼, 나이, 뜨거움, 두께
        static const float HeadTable[10] = { 0.16, 0.44, 0.7, 0.86, 0.95, 1.0, 1.03, 1.05, 1.07, 1.08 };
        static const float AgeTable[10] = { 0.0, 0.0, 0.0, 0.06, 0.18, 0.32, 0.47, 0.62, 0.77, 0.9 };
        static const float HotTable[10] = { 0.4, 0.2, 0.08, 0.03, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 };
        static const float ThickTable[10] = { 0.7, 1.05, 1.15, 1.05, 1.0, 0.95, 0.88, 0.8, 0.7, 0.55 };

        float Head(float k)
        {
            if (k <= 0.0) return HeadTable[0] * max(0.0, 1.0 + k);
            int i = min(8, (int)k);
            return lerp(HeadTable[i], HeadTable[i + 1], min(1.0, k - i));
        }

        // 칸(왼쪽 위 정수 좌표)의 색 번호. 0이면 빈 칸, 1 심지 ~ 4 가장자리
        int WrapColor(float2 cell, float4 d0, float4 d1, float4 d2)
        {
            float2 dx = cell - d0.xy;
            float det = d1.x * d1.w - d1.y * d1.z;
            float u = (dx.x * d1.w - dx.y * d1.z) / det;
            float v = (dx.y * d1.x - dx.x * d1.y) / det;
            float q = sqrt(u * u + v * v);
            float radius = d0.z;
            if (q > radius) return 0;

            float inside = d0.w;
            float fr = d2.x;
            float sweep = d2.y;
            float span = d2.z;
            float thickness = d2.w;
            float an = atan2(u, v);
            int f = min(8, (int)fr);
            float part = min(1.0, fr - f);
            float age = lerp(AgeTable[f], AgeTable[f + 1], part);
            float hot = lerp(HotTable[f], HotTable[f + 1], part);
            float thick = lerp(ThickTable[f], ThickTable[f + 1], part);

            int color = 0;
            // 늦게 따라오는 겹부터. 새 겹이 위에 온다
            [unroll] for (int j = 2; j >= 0; j--)
            {
                float t = fr - j * 0.45;
                if (t < -0.6) continue;
                float p = Head(t);
                float layerThick = thickness * thick * (1.0 - j * 0.2) * pow(abs(1.0 - age), 0.55);
                float len = min(span, 0.45 + sweep * p) * (1.0 - 0.8 * saturate((age - 0.12) / 0.7));
                float layerAge = min(0.95, age + j * 0.15);
                if (layerThick <= 0.0) continue;

                float turn = (sweep * (p - 0.5) - an) / TWO_PI;
                float l = (turn - floor(turn)) * TWO_PI / len;
                if (l >= 1.0) continue;
                float d = radius * (1.0 - inside * l * l) - q;
                if (d < 0.0 || d >= layerThick * 1.2) continue;
                float head = clamp(0.62 / len, 0.16, 0.6);
                float profile = l < head ? pow(abs(l / head), 0.85) : pow(abs(1.0 - (l - head) / (1.0 - head)), 0.72);
                float w = layerThick * profile * (1.0 - layerAge * layerAge * 0.55);
                if (w < 2.3 || d >= w) continue;

                float k = d / w;
                float z = k * (0.75 + l * 0.5) + l * 0.42 + layerAge * 0.5 - (j == 0 ? hot : -0.17 * j);
                color = z < 0.26 ? 1 : (z < 0.46 ? 2 : (z < 0.8 ? 3 : 4));
            }
            return color;
        }

        // d0 = 원 가운데, 반지름, 안쪽 파임 / d1 = 두 축 / d2 = 장, 쓸어간 각도, 가장 긴 길이, 두께 / d3 = 6, 눕힌 쪽(-1~1) + 10 * 뒤쪽, 벤 자리
        half4 Wrap(float2 cell, float4 d0, float4 d1, float4 d2, float4 d3)
        {
            float back = floor((d3.y + 5.0) / 10.0);
            float shear = d3.y - back * 10.0;
            // 칸의 땅 자리가 벤 자리보다 뒤면 나무 뒤쪽 줄에서만 그린다
            float depth = (cell.y - d3.w) - 0.42 * shear * (cell.x - d3.z);
            if ((depth < -0.5) != (back > 0.5)) discard;
            int color = WrapColor(cell, d0, d1, d2);
            if (color == 0 || (_Core > 0.5 && color > 2)) discard;
            return Level(color - 1);
        }

        // 감아 치기를 바로 아래 바닥에 비춘 빛. d3 = 7, (높이 + 1000) * 4 + 눕힌 쪽 + 1, 벤 자리
        half4 GroundLight(float2 cell, float4 d0, float4 d1, float4 d2, float4 d3)
        {
            float code = round(d3.y);
            float shear = fmod(code, 4.0) - 1.0;
            float height = floor(code / 4.0) - 1000.0;
            float2 source = float2(cell.x, floor(cell.y - height + 0.42 * shear * (cell.x - d3.z) + 0.5));
            if (WrapColor(source, d0, d1, d2) == 0) discard;
            // 시안은 화면색에서 13% 섞는다. 선형 공간에서는 같은 밝기가 7%다
            return half4(_ColorYellow.rgb, 0.07h);
        }

        // 벤 길대로 나무에 벌어지는 틈. d0 = 원 가운데, 반지름, 장 / d1 = 두 축 / d2 = 길이, 두께, 닫힘, 시작 각도
        half4 Gap(float2 cell, float4 d0, float4 d1, float4 d2)
        {
            float2 dx = cell - d0.xy;
            float det = d1.x * d1.w - d1.y * d1.z;
            float u = (dx.x * d1.w - dx.y * d1.z) / det;
            float v = (dx.y * d1.x - dx.x * d1.y) / det;
            float l = (d2.w - atan2(u, v)) / d2.x;
            if (l < 0.0 || l >= 1.0) discard;
            float m = l / (1.0 - d2.z * 0.5);
            if (m >= 1.0) discard;
            float profile = pow(abs(m < 0.5 ? sin(m / 0.5 * HALF_PI) : cos((m - 0.5) / 0.5 * HALF_PI)), 0.8);
            float w = d2.y * profile * (1.0 - abs(floor(d0.w) - 3.0) / 6.5);
            float d = d0.z - sqrt(u * u + v * v);
            if (d < 0.0 || d >= w || w < 1.0) discard;
            float k = d / w;
            return Level(k > 0.25 && k < 0.75 ? 0 : 1);
        }

        // 벨 차례에 타오르는 잔상 띠. d0 = 가운데에서 옆으로 떨어진 칸, 조각 번호, 나이(0~1), 폭 / d1.x = 씨앗값
        half4 Wake(float4 d0, float4 d1)
        {
            float m = d0.x;
            float n = d0.y;
            float u = d0.z;
            float width = d0.w;
            int id = (int)round(d1.x);
            if (u >= 1.0 || u < 0.0) discard;
            float torn = Noise1(n * 0.085, id) * 0.7 + Noise1(n * 0.23, id + 5) * 0.3;
            float w = (pow(abs(1.0 - u), 1.35) * 1.4 - saturate((u - 0.16) / 0.7) * torn * 0.95) * width * (0.84 + 0.32 * Noise1(n * 0.16, id + 9));
            if (w < 0.4 || abs(m) > w + 0.35) discard;
            float heat = 1.0 - u * 1.12 - abs(m) / width * 0.26;
            return Level(heat > 0.8 ? 0 : (heat > 0.52 ? 1 : (heat > 0.23 ? 2 : 3)));
        }

        half4 frag(Varyings input) : SV_Target
        {
            float2 px = input.worldPos * 32.0;
            float2 cell = floor(px) + 0.5;

            // 날이 쓸고 간 면의 값은 보간해 오므로, 칸 가운데의 값으로 옮겨 읽는다
            float2 delta = (cell - px) / 32.0;
            float2 wx = ddx(input.worldPos);
            float2 wy = ddy(input.worldPos);
            float4 fx = ddx(input.d0);
            float4 fy = ddy(input.d0);
            float det = wx.x * wy.y - wx.y * wy.x;

            int shape = (int)round(input.d3.x);
            if (shape == 0) return Crescent(cell, input.d0, input.d1, input.d2, input.d3);
            if (shape == 4) return Orbit(cell, input.d0, input.d1, input.d2, input.d3);
            if (shape >= 6)
            {
                // 화면 칸(y 아래)의 왼쪽 위 정수 좌표
                float2 screen = floor(float2(px.x, -px.y));
                if (shape == 6) return Wrap(screen, input.d0, input.d1, input.d2, input.d3);
                if (shape == 7) return GroundLight(screen, input.d0, input.d1, input.d2, input.d3);
                return Gap(screen, input.d0, input.d1, input.d2);
            }

            float4 snapped = input.d0;
            if (abs(det) > 1e-10)
            {
                float sx = (delta.x * wy.y - delta.y * wy.x) / det;
                float sy = (wx.x * delta.y - wx.y * delta.x) / det;
                snapped += fx * sx + fy * sy;
            }
            if (shape == 5) return Wake(snapped, input.d1);
            return Swath(snapped, input.d1);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusAxeDanceFx2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusAxeDanceFxForward"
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
