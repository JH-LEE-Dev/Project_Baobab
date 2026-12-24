Shader "Custom/VFX/NGPlusAxeDanceFx"
{
    // 새 게임+ 도끼군무의 불꽃 모양. CPU(VFX_NGPlusAxeDance)는 모양을 감싸는 띠만 만들고, 칸마다 무슨 색인지는 여기서 계산한다.
    // 칸은 월드 32PPU 격자에 고정한다. 색은 뜨거운 순서로 네 가지(심지·밝은 불·몸통·가장자리)를 딱 끊어 불투명하게 찍고, 심지 칸만 블룸 문턱을 넘는다.
    // 색 이름은 예전 불꽃색(흰·노랑·주황·빨강)에서 왔고 지금 값은 리튬 불꽃색이다. 점으로 찍는 이펙트(VFX_NGPlusAxeDance)도 이 재질의 색을 읽는다.
    // d3.x = 모양: 0 초승달(굴러 베기), 1 불꽃 혀(타오름·솟는 불길), 2 회오리 띠, 3 날이 쓸고 간 면, 4 나무를 도는 초승달(회전 베기)
    Properties
    {
        _ColorWhite ("White (심지)", Color) = (1, 0.949, 0.980, 1)
        _ColorYellow ("Yellow (밝은 불)", Color) = (1, 0.624, 0.847, 1)
        _ColorOrange ("Orange (몸통)", Color) = (0.949, 0.165, 0.573, 1)
        _ColorRed ("Red (가장자리)", Color) = (0.561, 0.086, 0.439, 1)
        _WhiteGlow ("White Glow (흰 칸 HDR 배율)", Float) = 1.75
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

        half4 TongueShape(float2 cell, float4 d0, float4 d1, float4 d2)
        {
            float2 base = d0.xy;
            float w = d0.z;
            float h = d0.w;
            float k = d1.x;
            float t = d1.y;
            int c = (int)round(d1.z);
            float ln = d1.w;
            bool bGush = d2.x > 0.5;

            float rise = 1.0 - saturate(k * (bGush ? 2.4 : 3.0));
            float up = 1.0 - rise * rise * rise;
            float cut = Smooth01(saturate(bGush ? (k - 0.3) / 0.7 : (k - 0.35) / 0.65));
            float ww = w * (1.0 - cut * (bGush ? 0.45 : 0.4));
            float z = cell.y - base.y;
            float sway = bGush ? sin(z * 0.22 - t * 26.0 + c) * z * 0.045 : sin(z * 0.3 - t * 24.0 + c) * z * 0.06;
            float i = round(cell.x - 0.5 - base.x - ln * z - sway);
            float side = abs(i / max(ww, 0.001));
            float p = 1.0 - pow(side, bGush ? 1.5 : 1.6);
            if (p <= 0.0) discard;

            float wave = bGush ? 0.62 + 0.6 * Noise1(i * 0.42 + t * 9.0, c) : 0.6 + 0.6 * Noise1(i * 0.5 + t * 10.0, c);
            float height = h * up * p * wave;
            float bottom = height * cut - (bGush ? 3.2 : 2.4) * sqrt(saturate(1.0 - side * side)) * (1.0 - cut);
            if (z < bottom || z >= height) discard;

            float l = (z - bottom) / max(1.0, height - bottom);
            float3 limit = bGush ? float3(0.34, 0.62, 0.88) : float3(0.3, 0.6, 0.88);
            int color = l + side * 0.45 < limit.x ? 0 : (l + side * 0.4 < limit.y ? 1 : (l + side * 0.3 < limit.z ? 2 : 3));
            return Level(color);
        }

        half4 Sweep(float2 cell, float4 d0, float4 d1, float4 d2)
        {
            float r = d0.z;
            float th = d0.w;
            float arc = d1.x;
            float thickness = d1.y;
            float thin = d1.z;
            float flow = d1.w;
            int sd = (int)round(d2.x);
            float cool = d2.y;
            float lick = d2.z;

            float dx = cell.x - d0.x;
            float dy = (cell.y - d0.y) * 2.0;
            float q = sqrt(dx * dx + dy * dy);
            clip(r - q);
            clip(q - max(0.0, r - thickness * 1.8));
            float turn = th - degrees(atan2(dy, dx));
            turn -= floor(turn / 360.0) * 360.0;
            float l = turn / (arc * (1.0 - thin * 0.35));
            if (l >= 1.0) discard;

            float profile = l < 0.17 ? pow(abs(sin(l / 0.17 * PI * 0.5)), 0.75) : pow(abs(cos((l - 0.17) / 0.83 * PI * 0.5)), 1.1);
            float w = thickness * profile * pow(abs(1.0 - thin), 1.2) / (0.56 + 0.44 * abs(dx) / max(q, 0.001));
            float d = r - q - w * 0.22 * l * l;
            float t = w * (1.0 - lick * Tongue(l * 6.0 - flow, sd) * min(1.0, l * 2.0));
            if (d < 0.0 || d >= max(t, 1.3)) discard;

            float v = d / max(t, 1.3) * 0.72 + l * 0.5 + thin * 0.25 + cool;
            if (Noise1(l * 13.0 + flow * 1.6, (int)floor(d / 2.6) * 5 + sd) > 0.72) v -= 0.17;
            return Level(v < 0.2 ? 0 : (v < 0.47 ? 1 : (v < 0.82 ? 2 : 3)));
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
            if (shape == 1) return TongueShape(cell, input.d0, input.d1, input.d2);
            if (shape == 2) return Sweep(cell, input.d0, input.d1, input.d2);
            if (shape == 4) return Orbit(cell, input.d0, input.d1, input.d2, input.d3);

            float4 snapped = input.d0;
            if (abs(det) > 1e-10)
            {
                float sx = (delta.x * wy.y - delta.y * wy.x) / det;
                float sy = (wx.x * delta.y - wx.y * delta.x) / det;
                snapped += fx * sx + fy * sy;
            }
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
