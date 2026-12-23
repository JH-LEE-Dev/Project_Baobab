// 옵션 미리보기의 블룸 효과 장면(3스테이지 별 연결고리)을 작은 그림판(300×528, 선형 HDR)에 그리고 블룸 층을 만듭니다.
// UI_OptionPreview가 CommandBuffer로 패스를 차례로 부릅니다. 그림판은 첫 줄이 창의 위쪽입니다(SV_Position.y = 0이 v = 0).
// 0 바탕: 찍어 둔 조각 그림을 3배로 펼치고 포자 안개(SporeHaze.shader와 같은 식)를 덮는다.
// 1 연결고리: ConstellationDottedLine.shader와 같은 식. 게임 재질은 _Time을 써서 ESC에서 멈추므로 시간을 따로 받는다.
// 2~5 블룸: URP Bloom(가우시안)의 기준 통과 → 가로·세로 흐림 → 올려 섞기와 같은 단계.
Shader "Hidden/UI/OptionPreviewBloom"
{
    HLSLINCLUDE
    #pragma target 3.5
    #include "UnityCG.cginc"

    float _PreviewTime;

    float4 ScreenTriangle(uint id)
    {
        return float4(float2((id << 1) & 2, id & 2) * 2.0 - 1.0, 0.0, 1.0);
    }

    float4 VertFull(uint id : SV_VertexID) : SV_Position
    {
        return ScreenTriangle(id);
    }
    ENDHLSL

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        Pass // 0 바탕 + 안개
        {
            HLSLPROGRAM
            #pragma vertex VertFull
            #pragma fragment Frag

            // 바탕 9초(초당 30장, 270장, 20열): 8×8 조각 + 조각 번호 지도(프레임마다 15×24칸) + 색표 둘(색, 안개보다 위의 몫)
            Texture2D _StarTiles, _StarMap, _StarPalette, _StarAbove;
            float4 _StarTiles_TexelSize, _StarMap_TexelSize;
            float _StarFrame, _StarHot;
            float4 _StarCenter;     // 창 한가운데의 월드 좌표

            float4 _HazeColor, _HazeDrift;
            float _HazeMaxAlpha, _HazeScale, _HazeCoverage, _HazeSoftness, _HazeEvolve, _HazeWarp, _HazeSteps;

            static const uint COLUMNS = 20;
            static const int2 FRAME_TILES = int2(15, 24);
            static const uint TILE_SIZE = 8;
            static const uint TILE_COLUMNS = 128;
            static const int MARGIN = 8;

            int Code(Texture2D tex, int2 p, int height)
            {
                float4 code = tex.Load(int3(p.x, height - 1 - p.y, 0));
                return (int)(code.r * 255.0 + 0.5) + (int)(code.g * 255.0 + 0.5) * 256;
            }

            // above: 안개보다 위에 그려지는 것(별 고리, 결계, 모닥불 바닥 불빛)의 몫. 색과 같은 번호의 색표에 담겨 있다.
            float3 Base(int2 cell, out float3 above)
            {
                uint f = (uint)(_StarFrame + 0.5);
                int2 frame = int2(f % COLUMNS, f / COLUMNS);
                uint2 c = (uint2)cell;
                uint tile = (uint)Code(_StarMap, frame * FRAME_TILES + (int2)(c / TILE_SIZE), (int)(_StarMap_TexelSize.w + 0.5));
                int2 p = (int2)(uint2(tile % TILE_COLUMNS, tile / TILE_COLUMNS) * TILE_SIZE + c % TILE_SIZE);
                int index = Code(_StarTiles, p, (int)(_StarTiles_TexelSize.w + 0.5));
                float4 color = _StarPalette.Load(int3(index & 255, index >> 8, 0));
                float scale = (0.85 < color.a) ? _StarHot : 1.0;
                above = _StarAbove.Load(int3(index & 255, index >> 8, 0)).rgb * scale;
                return color.rgb * scale;
            }

            float Hash21(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                const float2x2 rot = float2x2(0.8, -0.6, 0.6, 0.8);
                float sum = 0.0;
                float amp = 0.5;
                for (int k = 0; k < 3; k++)
                {
                    sum += Noise(p) * amp;
                    p = mul(rot, p) * 2.03 + 17.1;
                    amp *= 0.5;
                }
                return sum / 0.875;
            }

            float Bayer4(float2 cell)
            {
                float2 c = fmod(cell, 4.0);
                c = c < 0.0 ? c + 4.0 : c;
                static const float bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
                return (bayer[(int)c.y * 4 + (int)c.x] + 0.5) / 16.0;
            }

            // _positionWS: 아트 픽셀 한 칸의 가운데
            float Haze(float2 positionWS)
            {
                float2 texel = floor(positionWS * 32.0);
                float2 dir = _HazeDrift.xy;
                float dirLen = length(dir);
                dir = dirLen > 0.0001 ? dir / dirLen : float2(1.0, 0.0);
                dir.y *= 2.0;

                float2 ground = float2(positionWS.x, positionWS.y * 2.0);
                float2 q = (ground - dir * (_HazeDrift.z * _PreviewTime)) / max(_HazeScale, 0.5);
                float evolve = _PreviewTime * _HazeEvolve;
                float2 warp = float2(Fbm(q * 0.6 + float2(0.0, evolve)),
                                     Fbm(q * 0.6 + float2(5.2, 1.3 - evolve)));

                float n = Fbm(q + (warp - 0.5) * _HazeWarp);
                float m = smoothstep(_HazeCoverage, _HazeCoverage + _HazeSoftness, n);
                if (_HazeSteps >= 1.0) m = saturate(floor(m * _HazeSteps + Bayer4(texel)) / _HazeSteps);
                return m * _HazeMaxAlpha;
            }

            float4 Frag(float4 position : SV_Position) : SV_Target
            {
                int2 art = (int2)floor(position.xy / 3.0);
                float3 above;
                float3 color = Base(art + MARGIN, above);
                float2 world = _StarCenter.xy + float2(art.x + 0.5 - 50.0, 88.0 - art.y - 0.5) / 32.0;
                // 안개는 아래 몫(color - above)만 덮는다. 안개 색이 비치는 정도는 아래 몫의 밝기 비율로 어림한다.
                float3 luma = float3(0.2126, 0.7152, 0.0722);
                float below = saturate(1.0 - dot(above, luma) / max(dot(color, luma), 1e-5));
                color -= Haze(world) * (color - above - _HazeColor.rgb * below);
                return float4(color, 1.0);
            }
            ENDHLSL
        }

        Pass // 1 연결고리(가산)
        {
            Blend SrcAlpha One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 _ShimmerColor;
            float _EmissionIntensity, _EdgeFadeLength, _PulseSpeed, _TwinkleSpeed, _ColorShiftSpeed;
            float _EnablePingPong, _FlowSpeed, _FlowWidth, _FlowIntensity;
            float _EnablePixelWave, _WaveSpeed, _WaveFrequency, _WaveAmplitudePixels;

            // 메쉬는 창의 아트 픽셀 좌표(왼쪽 위 0, 아래가 +)로 구워져 있고 법선도 같은 방향이다.
            struct Attributes
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float2 uv1 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 position : SV_Position;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float2 uv1 : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                float anchor = smoothstep(0.0, 0.2, input.uv.y) * smoothstep(1.0, 0.8, input.uv.y);
                float wave = sin(_PreviewTime * _WaveSpeed + input.uv.x * _WaveFrequency * 6.2831853);
                float steps = round(wave * _WaveAmplitudePixels * anchor);
                float2 p = input.position.xy + input.normal.xy * (steps * _EnablePixelWave);

                Varyings output;
                float2 ndc = p / float2(100.0, 176.0) * 2.0 - 1.0;
            #if UNITY_UV_STARTS_AT_TOP
                ndc.y = -ndc.y;
            #endif
                output.position = float4(ndc, 0.0, 1.0);
                output.uv = input.uv;
                output.color = input.color;
                output.uv1 = input.uv1;
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float phaseG = input.uv1.y * 6.2831853;
                float phaseR = input.uv1.x * 12.566370;
                float waveA = sin(_PreviewTime * _ColorShiftSpeed + phaseG);
                float waveB = sin(_PreviewTime * (_ColorShiftSpeed * 1.618) + phaseR);
                float shift = saturate(waveA * 0.5 + waveB * 0.35 + 0.5);
                float3 blended = input.color.rgb + _ShimmerColor.rgb * (shift * 0.12);

                float twinkle = 0.75 + 0.25 * sin(_PreviewTime * _TwinkleSpeed + input.uv1.x * 6.2831853);
                float pulse = 0.85 + 0.15 * sin(_PreviewTime * _PulseSpeed);
                float brightness = twinkle * pulse;

                float head = (_EnablePingPong > 0.5)
                    ? (0.5 + 0.5 * sin(_PreviewTime * _FlowSpeed))
                    : frac(_PreviewTime * _FlowSpeed);
                float flow = saturate(1.0 - (abs(input.uv.x - head) / _FlowWidth));
                float boost = 1.0 + flow * flow * _FlowIntensity;

                float fade = smoothstep(0.0, _EdgeFadeLength, min(input.uv.y, 1.0 - input.uv.y));
                float3 rgb = blended * brightness * boost * _EmissionIntensity * fade;
                float alpha = input.color.a * saturate(0.5 + 0.5 * (brightness * boost)) * fade;
                return float4(rgb, alpha);
            }
            ENDHLSL
        }

        Pass // 2 블룸 기준 통과(절반 크기)
        {
            HLSLPROGRAM
            #pragma vertex VertFull
            #pragma fragment Frag

            sampler2D _Source;
            float4 _Dest;       // 1/폭, 1/높이, 기준(선형), 무릎

            float4 Frag(float4 position : SV_Position) : SV_Target
            {
                float3 color = tex2Dlod(_Source, float4(position.xy * _Dest.xy, 0.0, 0.0)).rgb;
                float brightness = max(color.r, max(color.g, color.b));
                float softness = clamp(brightness - _Dest.z + _Dest.w, 0.0, 2.0 * _Dest.w);
                softness = (softness * softness) / (4.0 * _Dest.w + 1e-4);
                color *= max(brightness - _Dest.z, softness) / max(brightness, 1e-4);
                return float4(max(color, 0.0), 1.0);
            }
            ENDHLSL
        }

        Pass // 3 가로 흐림(2배 줄이기, 9번)
        {
            HLSLPROGRAM
            #pragma vertex VertFull
            #pragma fragment Frag

            sampler2D _Source;
            float4 _Dest, _Texel;   // _Texel: 원본 한 칸의 크기

            float3 Tap(float2 uv, float offset)
            {
                return tex2Dlod(_Source, float4(uv.x + offset * _Texel.x * 2.0, uv.y, 0.0, 0.0)).rgb;
            }

            float4 Frag(float4 position : SV_Position) : SV_Target
            {
                float2 uv = position.xy * _Dest.xy;
                float3 color = (Tap(uv, -4.0) + Tap(uv, 4.0)) * 0.01621622 + (Tap(uv, -3.0) + Tap(uv, 3.0)) * 0.05405405
                    + (Tap(uv, -2.0) + Tap(uv, 2.0)) * 0.12162162 + (Tap(uv, -1.0) + Tap(uv, 1.0)) * 0.19459459
                    + Tap(uv, 0.0) * 0.22702703;
                return float4(color, 1.0);
            }
            ENDHLSL
        }

        Pass // 4 세로 흐림(같은 크기, 5번)
        {
            HLSLPROGRAM
            #pragma vertex VertFull
            #pragma fragment Frag

            sampler2D _Source;
            float4 _Dest, _Texel;

            float3 Tap(float2 uv, float offset)
            {
                return tex2Dlod(_Source, float4(uv.x, uv.y + offset * _Texel.y, 0.0, 0.0)).rgb;
            }

            float4 Frag(float4 position : SV_Position) : SV_Target
            {
                float2 uv = position.xy * _Dest.xy;
                float3 color = (Tap(uv, -3.23076923) + Tap(uv, 3.23076923)) * 0.07027027
                    + (Tap(uv, -1.38461538) + Tap(uv, 1.38461538)) * 0.31621622
                    + Tap(uv, 0.0) * 0.22702703;
                return float4(color, 1.0);
            }
            ENDHLSL
        }

        Pass // 5 올려 섞기
        {
            HLSLPROGRAM
            #pragma vertex VertFull
            #pragma fragment Frag

            sampler2D _Source, _Low;
            float4 _Dest;
            float _Scatter;

            float4 Frag(float4 position : SV_Position) : SV_Target
            {
                float4 uv = float4(position.xy * _Dest.xy, 0.0, 0.0);
                return float4(lerp(tex2Dlod(_Source, uv).rgb, tex2Dlod(_Low, uv).rgb, _Scatter), 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
