// 텐트 UI 대지역 경험치 바(AdditionalBar_Fill)의 채움 셰이더.
// 대지역별 움직임과 색을 만든 뒤 원본 Fill의 회색 음영을 곱해 픽셀 명암을 보존한다.
// 시간(_FillTime)은 스크립트가 1/30초 단위로 끊어 넣어 픽셀 움직임이 한 칸씩 걷게 한다.
// 스크립트는 FILL_LOOP_SECONDS마다 시간을 0으로 되감고, 모든 움직임은 그 주기에 정확히 맞물려 되감는 순간에도 끊기지 않는다.
Shader "UI/AbilityRegionFill"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _SpriteUVRect ("Sprite UV Rect", Vector) = (0,0,1,1)
        _SpritePixelSize ("Sprite Pixel Size", Vector) = (128,30,0,0)
        _Theme ("Theme (0 Spore, 1 Star, 2 Lava)", Float) = 0
        _FillTime ("Fill Time", Float) = 0
        _FullPulse ("Full Brightness Pulse", Range(0,1)) = 0
        _FullHdrGain ("Full Pulse Peak HDR Gain", Range(1,5)) = 2.4
        _SporeTint ("Spore Tint", Color) = (0.79, 0.95, 0.54, 1)
        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [HideInInspector] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 localPosition : TEXCOORD1;
                half4 color : COLOR;
            };

            sampler2D _MainTex;
            float4 _SpriteUVRect, _SpritePixelSize, _ClipRect;
            float _Theme, _FillTime, _FullPulse;
            half _FullHdrGain;
            half4 _SporeTint;

            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.localPosition = v.vertex.xy;
                o.color = v.color;
                return o;
            }

            // 스크립트가 _FillTime을 되감는 주기(초). 모든 움직임이 이 주기마다 정확히 제자리로 돌아오게 속도를 맞춘다.
            // 289(노이즈 격자 주기) x 100: 용암 흐름 0.6·0.25·0.6x1.85칸/초가 모두 289의 정수배만큼 움직인다.
            // AbilityRegionBar.FillLoopSeconds와 같은 값이어야 한다.
            #define FILL_LOOP_SECONDS 28900.0
            #define TWO_PI 6.28318531

            // 초당 반복 횟수를 되감기 주기 안에 정수 번 도는 값으로 맞춘다(차이는 0.01% 미만).
            float LoopRate(float cyclesPerSecond)
            {
                return round(cyclesPerSecond * FILL_LOOP_SECONDS) / FILL_LOOP_SECONDS;
            }

            // 초당 angularSpeed 라디안으로 도는 위상(0~2π). 되감기 순간에도 이어진다.
            float LoopAngle(float angularSpeed, float time)
            {
                return TWO_PI * frac(LoopRate(angularSpeed / TWO_PI) * time);
            }

            float HashCell(float2 cell)
            {
                float2 wrapped = cell - 289.0 * floor(cell / 289.0);
                float seed = fmod(dot(wrapped, float2(37.0, 71.0)), 289.0);
                return fmod(seed * seed * 13.0 + seed * 17.0, 289.0) / 289.0;
            }

            float ValueNoise(float2 samplePosition)
            {
                float2 cell = floor(samplePosition);
                float2 fraction = frac(samplePosition);
                float2 blend = fraction * fraction * (3.0 - 2.0 * fraction);
                float bottom = lerp(HashCell(cell), HashCell(cell + float2(1, 0)), blend.x);
                float top = lerp(HashCell(cell + float2(0, 1)), HashCell(cell + 1.0), blend.x);
                return lerp(bottom, top, blend.y);
            }

            // 움직임으로 계산한 명암을 각 테마의 어두운색부터 밝은색까지 배치한다.
            half3 Ramp4(half shade, half3 c0, half3 c1, half3 c2, half3 c3)
            {
                shade = saturate(shade) * 3.0h;
                if (shade < 1.0h)
                    return lerp(c0, c1, shade);
                if (shade < 2.0h)
                    return lerp(c1, c2, shade - 1.0h);
                return lerp(c2, c3, shade - 2.0h);
            }

            half SporeLight(float2 p, float time)
            {
                float2 drift = float2(time * 0.13, -time * 0.14);
                float sway = sin(p.x * 0.18 + LoopAngle(0.9, time));
                float cloud = ValueNoise(p * float2(0.18, 0.24) + drift + float2(0.0, sway * 0.32));
                float detail = ValueNoise(p * 0.38 - drift + float2(13.2, 4.6));
                half mist = smoothstep(0.25, 0.77, cloud * 0.78 + detail * 0.22);

                // 작은 포자 알갱이는 칸마다 다른 시점에 떠오르고 가장자리에서 흐려진다.
                float column = floor(p.x / 5.0);
                float seed = HashCell(float2(column, 3.0));
                float phase = frac(seed + time * LoopRate(0.28 + seed * 0.19));
                float2 mote = float2(column * 5.0 + floor(seed * 5.0), 8.0 + floor(phase * 15.0));
                half moteLight = step(dot(p - mote, p - mote), 0.5)
                    * smoothstep(0.0, 0.25, phase) * (1.0 - smoothstep(0.67, 1.0, phase));

                return saturate(0.55h + mist * 0.39h + moteLight * 0.25h);
            }

            half3 StarColor(float2 p, float time)
            {
                float cloud = sin(p.x * 0.36 + p.y * 0.53 - LoopAngle(0.74, time)) * 0.5 + 0.5;
                half depth = saturate((p.y / _SpritePixelSize.y - 0.25) * 1.7);
                half shade = saturate(0.24h + depth * 0.42h + cloud * 0.34h);
                half3 color = Ramp4(floor(shade * 6.0h + 0.5h) / 6.0h,
                    half3(0.022, 0.032, 0.125), half3(0.14, 0.38, 0.67), half3(0.27, 0.55, 0.80), half3(0.63, 0.86, 1.0));

                // 반짝이는 별: 드문 칸이 각자 박자로 켜졌다 꺼진다.
                half3 starlight = half3(0.79, 0.94, 1.0);
                float starSeed = HashCell(p + float2(11.0, 5.0));
                if (starSeed < 0.035)
                {
                    float blink = frac(frac(time * LoopRate(1.0 / (1.4 + starSeed * 20.0))) + starSeed * 31.0);
                    half bright = blink < 0.15 ? 0.95h : (blink < 0.35 ? 0.55h : 0.0h);
                    color = lerp(color, starlight, bright);
                }

                // 좁은 게이지를 따라 대각선으로 내려가는 머리와 짧은 꼬리.
                float cycle = time * LoopRate(1.0 / 3.0);
                float travel = saturate((frac(cycle) - 0.24) / 0.40);
                float headX = floor(lerp(-8.0, _SpritePixelSize.x + 8.0, travel));
                float headY = floor(lerp(25.0, 5.0, travel) + HashCell(float2(floor(cycle), 1.0)) * 3.0);
                float along = headX - p.x;
                if (along >= 0.0 && along <= 6.0 && p.y == headY + floor(along * 0.34))
                    color = lerp(color, starlight, 1.0h - along / 7.0h);

                return color;
            }

            half3 LavaColor(float2 p, float time)
            {
                float2 samplePoint = float2(p.x * 0.20, p.y * 0.26);
                float eddy = ValueNoise(samplePoint * 0.72 + float2(9.3, time * 0.25)) - 0.5;
                float2 current = samplePoint + float2(-time * 0.6 + eddy * 1.45, eddy * 0.5);
                float body = ValueNoise(current);
                float veins = ValueNoise(current * 1.85 + float2(6.1, 3.4));
                float fracture = 1.0 - smoothstep(0.035, 0.18, abs(body - 0.53 + (veins - 0.5) * 0.19));
                float heat = saturate(0.08 + body * 0.48 + fracture * 0.40 + veins * 0.12);
                heat = floor(heat * 6.0 + 0.5) / 6.0;
                return Ramp4(heat,
                    half3(0.072, 0.009, 0.019), half3(0.72, 0.064, 0.012), half3(1.0, 0.47, 0.07), half3(1.0, 0.76, 0.25));
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = tex2D(_MainTex, i.uv);
                half alpha = tex.a;
                clip(alpha - 0.001h);

                float2 localUV = (i.uv - _SpriteUVRect.xy) / max(_SpriteUVRect.zw - _SpriteUVRect.xy, 1e-5);
                float2 p = clamp(floor(localUV * _SpritePixelSize.xy), 0, _SpritePixelSize.xy - 1);

                float time = _FillTime;

                half3 themeColor;
                if (_Theme < 0.5)
                    themeColor = SporeLight(p, time) * _SporeTint.rgb;
                else if (_Theme < 1.5)
                    themeColor = StarColor(p, time);
                else
                    themeColor = LavaColor(p, time);

                themeColor = lerp(themeColor, half3(1, 1, 1), _FullPulse * 0.25h);
                themeColor *= lerp(1.0h, _FullHdrGain, _FullPulse);
                #ifdef UNITY_UI_CLIP_RECT
                alpha *= UnityGet2DClipping(i.localPosition, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(alpha - 0.001h);
                #endif
                return half4(tex.r * themeColor * i.color.rgb, alpha * i.color.a);
            }
            ENDCG
        }
    }
}
