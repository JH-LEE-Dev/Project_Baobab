Shader "Custom/VFX/NGPlusAxeDanceFx"
{
    // 새 게임+ 도끼군무의 불꽃 모양. CPU(VFX_NGPlusAxeDance)는 모양을 감싸는 띠만 만들고, 칸마다 무슨 색인지는 여기서 계산한다.
    // 칸은 월드 32PPU 격자에 고정한다. 색은 뜨거운 순서로 네 가지(심지·밝은 불·몸통·가장자리)를 딱 끊어 불투명하게 찍고, 심지 칸만 블룸 문턱을 넘는다.
    // 색 이름은 예전 불꽃색(흰·노랑·주황·빨강)에서 왔고 지금 값은 진홍 불이다. 점으로 찍는 이펙트(VFX_NGPlusAxeDance)와 알갱이(NGPlusAxeDanceEmber)도 이 재질의 색을 읽는다.
    // d3.x = 모양: 5 잔상 띠, 6 이어진 꼬리, 8 벤 자리의 틈, 9 벤 자국,
    //              10~16 베고 불이 번지는 날(10 + 모양, 불씨 아래), 20~26 같은 날의 심지 칸만(불씨 위)
    // 틈·자국·번지는 날은 시안과 같은 화면 칸(y 아래) 좌표를 받는다.
    Properties
    {
        _ColorWhite ("White (심지)", Color) = (1, 0.953, 0.824, 1)
        _ColorYellow ("Yellow (밝은 불)", Color) = (1, 0.604, 0.290, 1)
        _ColorOrange ("Orange (몸통)", Color) = (0.949, 0.165, 0.165, 1)
        _ColorRed ("Red (가장자리)", Color) = (0.588, 0.063, 0.227, 1)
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

        half4 Level(int c)
        {
            if (c <= 0) return half4(_ColorWhite.rgb * (half)_WhiteGlow, 1.0h);
            if (c == 1) return half4(_ColorYellow.rgb, 1.0h);
            if (c == 2) return half4(_ColorOrange.rgb, 1.0h);
            return half4(_ColorRed.rgb, 1.0h);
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

        // 벤 방향으로 그어진 자국. 길이 0.5칸, 폭 0.5칸 간격의 점이 하나라도 들어오는 칸을 칠하고, 겹치면 뒤의 점이 이긴다.
        // d0 = 벤 자리, 방향 / d1 = 반 길이, 반 폭, 휜 정도, 심지가 식었는지(1이면 한 단계 낮춘다) / d2 = 보이는 점 번호의 처음과 끝
        half4 Slit(float2 cell, float4 d0, float4 d1, float4 d2)
        {
            float2 along = d0.zw;
            float2 across = float2(-along.y, along.x);
            float len = d1.x;
            float s = dot(cell + 0.5 - d0.xy, along);
            float reach = 0.5 * (abs(along.x) + abs(along.y));
            int low = max((int)round(d2.x), (int)ceil((s - reach + len) * 2.0));
            int high = min((int)round(d2.y), (int)floor((s + reach + len) * 2.0));
            [loop] for (int q = high; q >= low; q--)
            {
                float i = -len + q * 0.5;
                float width = d1.y * pow(max(sin(PI * q / (4.0 * len)), 1e-8), 0.7);
                float t = i / len;
                float bend = d1.z * (1.0 - t * t);
                float2 base = d0.xy + along * i;

                // 가로지르는 선이 이 칸 안에 있는 구간
                float2 enter = -1e9;
                float2 leave = 1e9;
                if (abs(across.x) > 1e-5)
                {
                    float a = (cell.x - base.x) / across.x;
                    float b = (cell.x + 1.0 - base.x) / across.x;
                    enter.x = min(a, b);
                    leave.x = max(a, b);
                }
                else if (base.x < cell.x || base.x >= cell.x + 1.0) continue;
                if (abs(across.y) > 1e-5)
                {
                    float a = (cell.y - base.y) / across.y;
                    float b = (cell.y + 1.0 - base.y) / across.y;
                    enter.y = min(a, b);
                    leave.y = max(a, b);
                }
                else if (base.y < cell.y || base.y >= cell.y + 1.0) continue;
                float first = max(enter.x, enter.y) - bend;
                float last = min(leave.x, leave.y) - bend;
                if (first > last) continue;

                float m = min(floor(4.0 * width), floor((last + width) * 2.0));
                float j = -width + 0.5 * m;
                if (m < 0.0 || j < first) continue;
                return Level((abs(j) < width * 0.6 ? 0 : 1) + (int)round(d1.w));
            }
            discard;
            return 0;
        }

        // 베고 불이 번지는 날. 시안 bloom9의 날 계산을 그대로 옮겼다.
        // d0 = 벤 자리에서 잰 원 가운데, 반지름, 안쪽 파임 / d1 = 두 축 / d2 = 머리 각도, 길이, 두께, 불에 먹힌 만큼 / d3 = 모양 번호, 눕힌 쪽 + 10 * 뒤쪽, 벤 자리
        half4 Bloom(float2 screen, float4 d0, float4 d1, float4 d2, float4 d3, int sd)
        {
            float back = floor((d3.y + 5.0) / 10.0);
            float shear = d3.y - back * 10.0;
            float2 cell = screen - d3.zw;
            float depth = cell.y - 0.42 * shear * cell.x;
            if ((depth < -0.5) != (back > 0.5)) discard;

            float2 dx = cell - d0.xy;
            float det = d1.x * d1.w - d1.y * d1.z;
            float u = (dx.x * d1.w - dx.y * d1.z) / det;
            float v = (dx.y * d1.x - dx.x * d1.y) / det;
            float r = sqrt(u * u + v * v);
            float radius = d0.z;
            float inside = d0.w;
            float len = d2.y;
            float thick = d2.z;
            float eat = d2.w;
            if (r > radius || r < radius * (1.0 - inside) - thick - 1.0) discard;
            float turn = (d2.x - atan2(u, v)) / TWO_PI;
            float l = (turn - floor(turn)) * TWO_PI / len;
            if (l >= 1.0) discard;
            float d = radius * (1.0 - inside * l * l) - r;
            float profile = l < 0.3 ? pow(abs(sin(l / 0.3 * HALF_PI)), 0.9) : pow(abs(1.0 - (l - 0.3) / 0.7), 1.1) * (1.0 + 0.3 * (l - 0.3));
            float w = min(thick, len * radius * 0.2) * (1.0 - 0.35 * eat) * profile;
            if (d < 0.0 || w < 1.2 || d >= w) discard;
            // 꼬리부터 불에 먹힌다
            if (1.0 - l + 0.16 * (Noise1(l * 9.0 + d * 0.12, sd + 3) - 0.5) < eat * 1.12) discard;
            int level = d / w + l * 0.45 + eat * 0.35 < 0.72 ? 0 : 1;
            // 덧그림은 심지 칸만 남긴다. 밝은 불 칸은 심지 색 불씨에 덮인다
            if (d3.x > 19.5 && level != 0) discard;
            return Level(level);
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

        // 끊기지 않는 꼬리. d0 = 가운데에서 옆으로 떨어진 칸, -, 나이(0~1). 도끼 쪽이 굵고 끝으로 갈수록 가늘어지며 붉게 식는다
        half4 Tail(float4 d0)
        {
            float m = abs(d0.x);
            float u = max(d0.z, 0.0);
            if (u >= 1.0) discard;
            float w = 3.4 * (1.0 - pow(u, 1.3));
            if (w < 0.35 || m > w + 0.35) discard;
            float v = u * 0.8 + m / 3.4 * 0.3;
            return Level(v < 0.38 ? 1 : (v < 0.92 ? 2 : 3));
        }

        half4 frag(Varyings input) : SV_Target
        {
            float2 px = input.worldPos * 32.0;
            float2 cell = floor(px) + 0.5;

            // 잔상 띠의 값은 보간해 오므로, 칸 가운데의 값으로 옮겨 읽는다
            float2 delta = (cell - px) / 32.0;
            float2 wx = ddx(input.worldPos);
            float2 wy = ddy(input.worldPos);
            float4 fx = ddx(input.d0);
            float4 fy = ddy(input.d0);
            float det = wx.x * wy.y - wx.y * wy.x;

            int shape = (int)round(input.d3.x);
            if (shape >= 8)
            {
                // 화면 칸(y 아래)의 왼쪽 위 정수 좌표
                float2 screen = floor(float2(px.x, -px.y));
                if (shape >= 10) return Bloom(screen, input.d0, input.d1, input.d2, input.d3, 231 + 7 * (int)((uint)shape % 10u));
                if (shape == 9) return Slit(screen, input.d0, input.d1, input.d2);
                return Gap(screen, input.d0, input.d1, input.d2);
            }

            float4 snapped = input.d0;
            if (abs(det) > 1e-10)
            {
                float sx = (delta.x * wy.y - delta.y * wy.x) / det;
                float sy = (wx.x * delta.y - wx.y * delta.x) / det;
                snapped += fx * sx + fy * sy;
            }
            if (shape == 6) return Tail(snapped);
            return Wake(snapped, input.d1);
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
