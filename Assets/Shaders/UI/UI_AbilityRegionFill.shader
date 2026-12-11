// 텐트 UI 대지역 경험치 바(AdditionalBar_Fill)의 채움 셰이더.
// 원본 Fill의 회색 음영(6단계)을 밝기 순서 그대로 대지역 색 램프에 옮기고, 그 위에 대지역별 움직임을 얹는다.
//   _Theme 0 : 2스테이지 - 녹색 포자(숨 쉬듯 번지는 띠 + 떠오르는 포자 알갱이)
//   _Theme 1 : 3스테이지 - 유성우 푸른 하늘(HUD 유성우 바의 밤하늘 색, 반짝이는 별 + 가끔 지나가는 유성)
//   _Theme 2 : 4스테이지 - 용암(HUD 지진 바의 암석→마그마→불씨 색, 흐르는 용암 결)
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
            float _Theme, _FillTime;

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

            // 4색 램프. shade 0~1(원본 회색 음영)을 어두운색→밝은색으로 옮긴다.
            half3 Ramp4(half shade, half3 c0, half3 c1, half3 c2, half3 c3)
            {
                shade = saturate(shade) * 3.0h;
                if (shade < 1.0h)
                    return lerp(c0, c1, shade);
                if (shade < 2.0h)
                    return lerp(c1, c2, shade - 1.0h);
                return lerp(c2, c3, shade - 2.0h);
            }

            half3 SporeColor(float2 p, half shade, float time)
            {
                // 띠가 천천히 지나가며 한 단계씩 밝힌다(음영 순서는 그대로).
                float breath = sin(p.x * 0.33 + p.y * 0.55 - LoopAngle(2.1, time));
                shade = saturate(shade + (breath > 0.55 ? 0.17h : 0.0h));
                half3 color = Ramp4(floor(shade * 6.0h + 0.5h) / 6.0h,
                    half3(0.09, 0.28, 0.13), half3(0.18, 0.52, 0.20), half3(0.36, 0.76, 0.24), half3(0.66, 0.93, 0.36));

                // 떠오르는 포자 알갱이: 열마다 정해진 속도로 위로 올라간다.
                float column = HashCell(float2(p.x, 3.0));
                if (column < 0.22)
                {
                    float rise = frac(column * 7.3 + frac(time * LoopRate(0.28 + column * 1.4)));
                    float sporeY = floor(rise * _SpritePixelSize.y);
                    if (p.y == sporeY)
                        color = half3(0.93, 1.0, 0.70);
                }

                return color;
            }

            half3 StarColor(float2 p, half shade, float time)
            {
                float cloud = sin(p.x * 0.36 + p.y * 0.53 - LoopAngle(0.74, time)) * 0.5 + 0.5;
                shade = saturate(shade * 0.85h + floor(cloud * 3.0) * 0.07h);
                half3 color = Ramp4(floor(shade * 6.0h + 0.5h) / 6.0h,
                    half3(0.05, 0.08, 0.27), half3(0.14, 0.38, 0.67), half3(0.39, 0.68, 0.94), half3(0.63, 0.86, 1.0));

                // 반짝이는 별: 드문 칸이 각자 박자로 켜졌다 꺼진다.
                half3 starlight = half3(0.79, 0.94, 1.0);
                float starSeed = HashCell(p + float2(11.0, 5.0));
                if (starSeed < 0.035)
                {
                    float blink = frac(frac(time * LoopRate(1.0 / (1.4 + starSeed * 20.0))) + starSeed * 31.0);
                    half bright = blink < 0.15 ? 0.95h : (blink < 0.35 ? 0.55h : 0.0h);
                    color = lerp(color, starlight, bright);
                }

                // 유성: 3초마다 한 번, 왼쪽에서 오른쪽으로 조금씩 내려가며 지나간다(머리 1칸 + 위쪽으로 남는 꼬리).
                float cycle = time * LoopRate(1.0 / 3.0);
                float headX = floor(frac(cycle) * 1.6 * _SpritePixelSize.x - 0.3 * _SpritePixelSize.x);
                float headY = floor(_SpritePixelSize.y * 0.62 - (headX / _SpritePixelSize.x) * 4.0
                    + HashCell(float2(floor(cycle), 1.0)) * 3.0);
                float along = headX - p.x;
                if (along >= 0.0 && along <= 4.0 && p.y == headY + floor(along * 0.5))
                    color = lerp(color, starlight, along < 1.0 ? 1.0h : (along < 3.0 ? 0.6h : 0.3h));

                return color;
            }

            half3 LavaColor(float2 p, half shade, float time)
            {
                float2 samplePoint = float2(p.x * 0.20, p.y * 0.26);
                float eddy = ValueNoise(samplePoint * 0.72 + float2(9.3, time * 0.25)) - 0.5;
                float2 current = samplePoint + float2(-time * 0.6 + eddy * 1.45, eddy * 0.5);
                float flow = (ValueNoise(current) - 0.5) * 2.0 + (ValueNoise(current * 1.85 + float2(6.1, 3.4)) - 0.5) * 0.65;
                float heat = saturate(shade * 0.78 + 0.12 + 0.16 * flow);
                heat = floor(heat * 6.0 + 0.5) / 6.0;
                return Ramp4(heat,
                    half3(0.20, 0.03, 0.03), half3(0.72, 0.064, 0.012), half3(1.0, 0.47, 0.07), half3(1.0, 0.80, 0.34));
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = tex2D(_MainTex, i.uv);
                half alpha = tex.a;
                clip(alpha - 0.001h);

                float2 localUV = (i.uv - _SpriteUVRect.xy) / max(_SpriteUVRect.zw - _SpriteUVRect.xy, 1e-5);
                float2 p = clamp(floor(localUV * _SpritePixelSize.xy), 0, _SpritePixelSize.xy - 1);

                // 원본 회색 음영(115~255)을 0~1로 편다. 원본 밝기 순서가 곧 램프 순서다.
                half shade = saturate((tex.r - 0.45h) / 0.55h);
                float time = _FillTime;

                half3 color;
                if (_Theme < 0.5)
                    color = SporeColor(p, shade, time);
                else if (_Theme < 1.5)
                    color = StarColor(p, shade, time);
                else
                    color = LavaColor(p, shade, time);

                #ifdef UNITY_UI_CLIP_RECT
                alpha *= UnityGet2DClipping(i.localPosition, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(alpha - 0.001h);
                #endif
                return half4(color * i.color.rgb, alpha * i.color.a);
            }
            ENDCG
        }
    }
}
