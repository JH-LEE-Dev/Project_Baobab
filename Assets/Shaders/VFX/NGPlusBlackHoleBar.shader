Shader "Custom/VFX/NGPlusBlackHoleBar"
{
    // 새 게임+ 블랙홀에 빨려 드는 나무의 체력바 하나. 떠 있던 체력바의 그림을 겹친 순서 그대로 베껴 그린다(NGPlusBlackHoleBars가 값을 넘긴다).
    // 나무와 같은 순간에 같은 빠르기로 떨어지고(NGPlusBlackHoleBars), 떨어질수록 테두리가 녹아 색에 섞이고 가장자리가 결대로 뜯기며 늘어난다.
    // 메쉬의 첫 쿼드가 체력바, 나머지 쿼드는 떨어져 나온 방울이다.
    Properties
    {
        [NoScaleOffset] _Tex0 ("Layer 0", 2D) = "black" {}
        [NoScaleOffset] _Tex1 ("Layer 1", 2D) = "black" {}
        [NoScaleOffset] _Tex2 ("Layer 2", 2D) = "black" {}
        [NoScaleOffset] _Tex3 ("Layer 3", 2D) = "black" {}
        [NoScaleOffset] _Tex4 ("Layer 4", 2D) = "black" {}
        [NoScaleOffset] _Tex5 ("Layer 5", 2D) = "black" {}
        [NoScaleOffset] _Tex6 ("Layer 6", 2D) = "black" {}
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

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "NGPlusBlackHoleBar"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Include/NGPlusPixelFx.hlsl"
            #include "../Include/NGPlusBlackHoleFall.hlsl"

            #define PPU 32.0
            #define PIXEL_BIAS (1.0 / 300.0)
            #define LAYERS 7 // NGPlusBlackHoleBars의 LayerCount와 같아야 한다
            #define BAR_POWER 1.7 // NGPlusBlackHoleBars의 BarPower와 같아야 한다
            #define KEEP_WIDTH 0.55 // 블랙홀에 다가가며 가늘어지는 정도(1이면 나무만큼 가늘어진다)
            #define TEAR_PIXELS 5.0

            TEXTURE2D(_Tex0);
            TEXTURE2D(_Tex1);
            TEXTURE2D(_Tex2);
            TEXTURE2D(_Tex3);
            TEXTURE2D(_Tex4);
            TEXTURE2D(_Tex5);
            TEXTURE2D(_Tex6);

            CBUFFER_START(UnityPerMaterial)
                float4 _LayerRect[LAYERS]; // 바 가운데에서의 최소 xy, 크기 zw(px)
                float4 _LayerUV[LAYERS];
                float4 _LayerTint[LAYERS];
                float4 _LayerFill[LAYERS]; // x 채운 비율, y 처형 표시를 얹을 층인지
                float4 _Mark;              // 처형 기준선이 있는 칸(px, 0이면 표시 없음), 남은 체력의 끝(px)
                float4 _MarkColor;
                float4 _ColHot;
                float4 _Hole;  // xy 중심(px), z 검은 구 반지름, w 물러진 정도(버티는 동안 0 ~ 1)
                float4 _Bar;   // 바 가운데 xy(px), 블랙홀에서 바로 향하는 방향 zw
                float4 _Fall;  // 떨어진 양 S, 투명도, (안 씀), 시드
                float4 _Bend;  // 나무를 따라 휜 거리, 블랙홀 쪽이 끌려간 거리, 출렁이는 폭, 출렁임의 박자
                float4 _Clock; // 시작 뒤 시간, 버티는 시간, 빨려 드는 시간, 남은 체력(0 ~ 1)
                float4 _Box;   // 그릴 상자(px) 최소 xy 최대 zw
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION; // 모서리 xy(±1), 종류 z(0 체력바, 1 방울)
                float4 seeds : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 world : TEXCOORD0;
                nointerpolation float4 color : TEXCOORD1; // rgb 방울 색, a < 0.5 체력바
                nointerpolation float4 seg : TEXCOORD2;   // 방울 선분(px)
            };

            float Hash(float2 _p) { return frac(sin(dot(_p, float2(12.9898, 78.233)) + _Fall.w * 31.7) * 43758.547); }

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float2 corner = input.positionOS.xy * 0.5 + 0.5;
                if (input.positionOS.z < 0.5)
                {
                    o.world = lerp(_Box.xy, _Box.zw, corner) / PPU;
                    o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                    return o;
                }

                // 물러지는 동안 체력이 찬 자리에서 몇 방울이 뜯겨 먼저 빨려 든다
                float4 seed = frac(input.seeds + _Fall.w * float4(0.731, 0.417, 0.913, 0.257));
                float portion = clamp(_Clock.w * seed.x, 0.04, 0.96);
                float x = _LayerRect[2].x + portion * _LayerRect[2].z;
                float life = _Clock.z * (0.7 + 0.3 * seed.w);
                float u = (_Clock.x - _Clock.y * (0.45 + 0.75 * seed.z)) / life;
                if (u <= 0.0 || u >= 1.0)
                {
                    o.positionHCS = float4(2.0, 2.0, 0.0, 1.0);
                    return o;
                }

                float2 from = _Bar.xy + float2(x, floor(seed.y * 4.0) - 1.5);
                float bow = (seed.z * 2.0 - 1.0) * 14.0;
                float2 a = floor(FallCrumb(_Hole.xy, from, u, bow)) + 0.5;
                float2 b = floor(FallCrumb(_Hole.xy, from, max(u - 0.02 / life, 0.0), bow)) + 0.5;
                float2 p = lerp(min(a, b) - 1.5, max(a, b) + 1.5, corner);
                // 방울은 떨어져 나온 자리의 체력 색을 그대로 띤다(2번 층이 남은 체력)
                float3 color = SAMPLE_TEXTURE2D_LOD(_Tex2, sampler_PointClamp, _LayerUV[2].xy + float2(portion, 0.45) * _LayerUV[2].zw, 0).rgb * _LayerTint[2].rgb;
                if (portion * _LayerRect[2].z < _Mark.x) color = _MarkColor.rgb;
                o.color = float4(lerp(color, _ColHot.rgb * 1.3, smoothstep(0.7, 1.0, u)), 1.0);
                o.seg = float4(a, b);
                o.world = p / PPU;
                o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                return o;
            }

            void AddLayer(inout float4 _color, TEXTURE2D_PARAM(_tex, _samp), float2 _q, int _i)
            {
                float2 t = (_q - _LayerRect[_i].xy) / _LayerRect[_i].zw;
                if (_LayerTint[_i].a <= 0.0 || any(t < 0.0) || any(t >= 1.0)) return;

                if (t.x >= _LayerFill[_i].x) return;

                float4 c = SAMPLE_TEXTURE2D_LOD(_tex, _samp, _LayerUV[_i].xy + t * _LayerUV[_i].zw, 0) * _LayerTint[_i];
                if (_LayerFill[_i].y > 0.5 && _Mark.x > 0.0 && c.a > 0.0)
                {
                    float x = t.x * _LayerRect[_i].z;
                    bool bLine = _Mark.y > _Mark.x;
                    if (x < (bLine ? _Mark.x - 1.0 : _Mark.y)) c = float4(_MarkColor.rgb, _MarkColor.a);
                    else if (bLine && x < _Mark.x) c = float4(1.0, 1.0, 1.0, _MarkColor.a);
                }
                _color.rgb = lerp(_color.rgb, c.rgb, c.a / max(c.a + _color.a * (1.0 - c.a), 0.0001));
                _color.a = c.a + _color.a * (1.0 - c.a);
            }

            // 체력바 그림에서 _q(바 가운데에서의 px) 자리의 색
            float4 ReadBar(float2 _q)
            {
                float4 c = 0.0;
                AddLayer(c, TEXTURE2D_ARGS(_Tex0, sampler_PointClamp), _q, 0);
                AddLayer(c, TEXTURE2D_ARGS(_Tex1, sampler_PointClamp), _q, 1);
                AddLayer(c, TEXTURE2D_ARGS(_Tex2, sampler_PointClamp), _q, 2);
                AddLayer(c, TEXTURE2D_ARGS(_Tex3, sampler_PointClamp), _q, 3);
                AddLayer(c, TEXTURE2D_ARGS(_Tex4, sampler_PointClamp), _q, 4);
                AddLayer(c, TEXTURE2D_ARGS(_Tex5, sampler_PointClamp), _q, 5);
                AddLayer(c, TEXTURE2D_ARGS(_Tex6, sampler_PointClamp), _q, 6);
                return c;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 px = floor(i.world * PPU + PIXEL_BIAS) + 0.5;
                float2 d = px - _Hole.xy;
                if (length(d) < _Hole.z * 0.96) discard;

                if (i.color.a > 0.5)
                {
                    if (NGPlusLinePx(px, i.seg.xy, i.seg.zw, 0.5) < 0.0) discard;
                    return float4(i.color.rgb, 1.0);
                }

                // 이 픽셀이 떨어지기 전 자리. 나무(FallSource)와 같은 식이되 덜 늘어나고 덜 가늘어진다.
                float r = max(length(d), 0.001);
                float r0 = pow(abs(pow(r, BAR_POWER) + _Fall.x), 1.0 / BAR_POWER);
                float fallen = 1.0 - r / r0;
                float melt = saturate(fallen * 1.7 + _Hole.w * 0.12);
                float sn, cs;
                sincos((_Fall.w > 0.5 ? -0.5 : 0.5) * fallen * fallen, sn, cs);
                d = float2(d.x * cs - d.y * sn, d.x * sn + d.y * cs);
                float2 across = float2(-_Bar.w, _Bar.z);
                float side = dot(d, across);
                if (dot(d, _Bar.zw) < 0.0) discard;

                // 결마다 조금씩 먼저, 늦게 떨어져 끝이 들쭉날쭉 뜯긴다
                float lane = Hash(float2(floor(side), 3.0)) * 0.7 + Hash(float2(floor(side * 0.5), 7.0)) * 0.3;
                r0 = max(r0 + (lane * 2.0 - 1.0) * TEAR_PIXELS * melt, 1.0);
                side *= pow(abs(r0 / r), KEEP_WIDTH);
                if (abs(side) >= r0) discard;
                float2 q = _Hole.xy + _Bar.zw * sqrt(r0 * r0 - side * side) + across * side - _Bar.xy;

                // 버티는 동안 나무를 따라 휘고, 블랙홀에 가까운 쪽부터 끌려가며 물렁하게 출렁인다
                q.x -= _Bend.x;
                float near = saturate(0.5 - dot(q, _Bar.zw) / 28.0);
                q += _Bar.zw * (_Bend.y * near * near);
                q.y -= sin(q.x * 0.28 - _Bend.w + _Fall.w * 6.28) * _Bend.z;
                q = floor(q) + 0.5;

                float4 c = ReadBar(q);
                if (c.a <= 0.01) discard;

                // 테두리가 녹아 안쪽 색과 섞인다. 픽셀 그림답게 몇 단계로 끊는다.
                float middle = _LayerRect[0].y + _LayerRect[0].w * 0.5;
                float4 inner = ReadBar(float2(floor(q.x * 0.86) + 0.5, floor(lerp(q.y, middle, 0.75)) + 0.5));
                float blend = floor(saturate(melt * 1.15) * 5.0 + 0.5) / 5.0;
                c.rgb = lerp(c.rgb, inner.rgb, blend * inner.a * 0.9);
                // 블랙홀에 다다를수록 달궈진다
                c.rgb = lerp(c.rgb, _ColHot.rgb * 1.2, smoothstep(0.5, 1.0, fallen) * 0.4);
                c.a *= _Fall.y;
                return c;
            }
            ENDHLSL
        }
    }
}
