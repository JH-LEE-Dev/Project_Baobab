Shader "Custom/VFX/NGPlusRobotShell"
{
    // 새 게임+ 벌목 로봇+ 관통 투사체: 레일구와 그 뒤에 남는 잔상. 둘은 한 몸으로 이어진다.
    //  - 레일구: 네 겹의 둥근 머리(주황 → 노랑 → 흰 심지)
    //  - 잔상: 레일구가 지나간 자리에 고정된 채, 하나로 이어져 매 프레임 가늘어지다 끝에서 점으로 흩어진다.
    //    굵기·수명·휘어짐은 진행 칸마다 부드러운 잡음으로 정해 이웃끼리 이어진다.
    // 좌표는 총구를 원점으로 한 화면 칸(32칸 = 1유닛, y 아래)이고, 긴 축으로 한 칸씩 가며 같은 두께로 찍는다.
    // 쿼드: 총구 → 화면 끝 방향으로 놓고 양 끝을 _PadPx만큼 더 늘린다.
    // SpriteRenderer.color: r = 레일구 위치(0 → 1), g = 화면 끝에 닿은 뒤 지난 시간(0 → 1), b = 씨앗 번호 / 255
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _O ("Outer", Color) = (0.984314, 0.631373, 0.211765, 1)
        _A ("Amber", Color) = (0.984314, 0.8, 0.211765, 1)
        _Y ("Yellow", Color) = (1, 0.956863, 0.376471, 1)
        _W ("Core", Color) = (1, 1, 1, 1)
        _TailLife ("Tail Life (sec)", Float) = 0.144
        _PadPx ("End Pad (px, C# ShellPad x 32와 같게)", Float) = 32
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
            half4 _O;
            half4 _A;
            half4 _Y;
            half4 _W;
            float _TailLife;
            float _PadPx;
            float _Speed;
            float _FadeTime;
            float _Ppu;
        CBUFFER_END

        #include "../Include/NGPlusPixelFx.hlsl"

        static const float HEAD_R[4] = { 13.6, 12.4, 10.4, 7.0 };   // 레일구 반지름
        static const float TAIL_W[4] = { 8.2, 6.7, 4.9, 3.0 };      // 잔상 반폭
        static const float TAIL_T[4] = { 1.0, 0.74, 0.5, 0.3 };     // 층이 사라지는 때(수명 비율)
        static const float TAIL_E[4] = { 2.1, 1.8, 1.5, 1.2 };      // 층이 가늘어지는 곡선

        // 게임 C#·시안과 같은 정수 섞기
        float Hash3(int a, int b, int c)
        {
            uint h = (uint)(a + 1) * 0x9e3779b9u + (uint)(b + 7) * 0x7feb352du + (uint)(c + 3) * 0x51ed270bu;
            h = (h ^ (h >> 16)) * 0x7feb352du;
            h = (h ^ (h >> 15)) * 0x846ca68bu;
            return (float)((h ^ (h >> 16)) >> 8) * (1.0 / 16777216.0);
        }

        // _z칸마다 뽑은 값을 부드럽게 잇는다
        float Smooth(float s, float z, int a, int b)
        {
            float u = s / z;
            float k = floor(u);
            float f = u - k;
            return lerp(Hash3(a, (int)k, b), Hash3(a, (int)k + 1, b), f * f * (3.0 - 2.0 * f));
        }

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            float2 axisU, axisV;
            NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
            float quadPx = length(axisU) * _Ppu;
            float len = max(quadPx - _PadPx * 2.0, 1.0);
            float2 dirW = axisU * _Ppu / max(quadPx, 1e-4);
            float2 originW = floor((input.worldPos - axisU * input.uv.x - axisV * (input.uv.y - 0.5)) * _Ppu + dirW * _PadPx + 0.5);
            float2 pix = floor(input.worldPos * _Ppu);

            float2 dir = float2(dirW.x, -dirW.y);
            float2 origin = float2(originW.x, -originW.y);
            float2 cell = float2(pix.x, -pix.y - 1.0);

            float3 prm = NGPlusDecodeParams(input.color.rgb);
            float speed = _Speed * _Ppu;
            float head = saturate(prm.r) * len + saturate(prm.g) * _FadeTime * speed;
            int sd = (int)round(prm.b * 255.0) * 31 + 7;

            bool xm = abs(dir.x) >= abs(dir.y);
            float m = max(abs(xm ? dir.x : dir.y), 1e-4);
            float sg = (xm ? dir.x : dir.y) >= 0.0 ? 1.0 : -1.0;
            float2 o2 = xm ? origin : origin.yx;
            float2 c2 = xm ? cell : cell.yx;
            float dM = xm ? dir.x : dir.y;
            float dN = xm ? dir.y : dir.x;
            float end = floor(len + 20.0);
            float s0 = max(3.0, floor(head - speed * _TailLife * 1.24));
            float s1 = min(end, head + 16.0);

            float u = c2.x - o2.x;
            float v = c2.y - o2.y;
            float i = u * sg;
            if (i < floor((s0 - 9.0) * m) || i > ceil((s1 + 9.0) * m)) discard;
            float mid = floor(o2.y + u * dN / dM + 0.5);
            float n = ceil((i / m > head - 60.0 ? 19.0 : 15.0) / m);
            if (abs(c2.y - mid) > n) discard;

            float s = u * dM + v * dN;
            if (s < 3.0 || s > end) discard;
            float b = head - s;
            float o = xm ? v * dM - u * dN : u * dN - v * dM;

            int q = -1;
            if (b <= 0.0)
            {
                float dist = sqrt(b * b + o * o);
                [unroll] for (int k = 3; k >= 0; k--) if (q < 0 && dist <= HEAD_R[k]) q = k;
            }
            else if (s >= s0)
            {
                int j = (int)floor(s);
                float life = 0.82 + 0.4 * Smooth(j, 30.0, sd, 1);
                float wide = 0.6 + 0.75 * Smooth(j, 17.0, sd, 2);
                float bend = (Smooth(j, 38.0, sd, 3) - 0.5) * 15.0 + (Smooth(j, 13.0, sd, 4) - 0.5) * 4.0;
                float back = head - j;
                float t = back / speed / (_TailLife * life);
                bool gone = t >= 1.0 || (t > 0.8 && Hash3(sd, j >> 1, 9) < (t - 0.8) * 5.0);
                float y = o - (b < 30.0 ? 0.0 : floor(bend * t + 0.5));
                float w = abs(y);
                int side = y < 0.0 ? 0 : 1;
                int c5 = (int)((uint)j / 5u); // s >= 3이라 음수가 없다
                float u5 = 1.0 - (j / 5.0 - c5);
                [unroll] for (int k = 3; k >= 0; k--)
                {
                    float headW = back < 44.0 ? HEAD_R[k] * exp(-(back / 17.0) * (back / 17.0)) : -1.0;
                    float half_ = headW < 0.5 ? -1.0 : floor(headW + 0.5);
                    if (!gone && t < TAIL_T[k])
                    {
                        float tw = TAIL_W[k] * lerp(1.0, wide, min(1.0, t * 5.0)) * pow(abs(1.0 - t / TAIL_T[k]), TAIL_E[k]);
                        if (k == 0 || tw > 0.3)
                            half_ = max(half_, max(0.0, floor(tw - 0.4 + min(1.0, tw / 3.0) * 1.7 * Hash3(c5 + side * 3, sd, k > 1 ? 7 : 8) * u5 + 0.5)));
                    }
                    if (q < 0 && w <= half_) q = k;
                }
            }

            if (q < 0) discard;
            half3 color = q == 0 ? _O.rgb : q == 1 ? _A.rgb : q == 2 ? _Y.rgb : _W.rgb;
            return half4(color, 1.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusRobotShell2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusRobotShellForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
