Shader "Custom/VFX/NGPlusBlackHoleTree"
{
    // 새 게임+ 블랙홀에 빨려 드는 나무 한 그루. 쓰러뜨린 나무의 수관·밑동 그림을 베껴 그린다(VFX_NGPlusBlackHole이 값을 넘긴다).
    // 그림의 모든 점이 같은 낙하 법칙으로 블랙홀에 떨어진다(NGPlusBlackHoleFall). 가까운 쪽이 먼저 빨라져 나무가 저절로 길게 늘어난다.
    // 픽셀 격자를 지키려고 거꾸로 계산한다: 화면 픽셀이 처음에 나무의 어디였는지 되돌려 그림을 읽는다.
    // 메쉬의 첫 쿼드가 나무, 나머지 쿼드는 나무에서 뜯겨 나온 잎과 부스러기다(색은 나무 그림에서 그대로 집어 온다).
    // 보석 나무는 본편 보석 나무와 같은 계산(TreeGem)을 그 나무의 보석 재질 값으로 그대로 해서, 보석 모습인 채로 빨려 든다.
    Properties
    {
        [NoScaleOffset] _TopTex ("Top", 2D) = "black" {}
        [NoScaleOffset] _BotTex ("Bottom", 2D) = "black" {}
        _TopRect ("Top Rect (px, 밑동 기준 최소 xy, 크기 zw)", Vector) = (0, 0, 32, 64)
        _TopUV ("Top UV (최소 xy, 크기 zw)", Vector) = (0, 0, 1, 1)
        _BotRect ("Bottom Rect", Vector) = (0, 0, 32, 32)
        _BotUV ("Bottom UV", Vector) = (0, 0, 1, 1)
        // 수관·밑동 위의 빛나는 무늬(3스테이지 나무의 별무늬 등, 없으면 자리가 화면 밖이다)
        [NoScaleOffset] _TopGlowTex ("Top Glow", 2D) = "black" {}
        [NoScaleOffset] _BotGlowTex ("Bottom Glow", 2D) = "black" {}
        _TopGlowRect ("Top Glow Rect", Vector) = (-9999, -9999, 1, 1)
        _TopGlowUV ("Top Glow UV", Vector) = (0, 0, 1, 1)
        _BotGlowRect ("Bottom Glow Rect", Vector) = (-9999, -9999, 1, 1)
        _BotGlowUV ("Bottom Glow UV", Vector) = (0, 0, 1, 1)
        _TopColor ("Top Color", Color) = (1, 1, 1, 1)
        _BotColor ("Bottom Color", Color) = (1, 1, 1, 1)
        _ColBase ("Base", Color) = (0.74, 0.5, 1, 1)
        _ColHot ("Hot", Color) = (0.97, 0.9, 1, 1)
        _Hole ("Hole (px) xy, 검은 구 반지름 z", Vector) = (0, 0, 16, 0)
        _Tree ("Tree (px) xy", Vector) = (0, 0, 0, 0)
        // 떨어진 양 S, 기움(px), 번쩍임, 시드
        _Fall ("Fall", Vector) = (0, 0, 0, 0)
        // 시작 뒤 시간, 버티는 시간, 빨려 드는 시간, 흔들림 배율
        _Clock ("Clock", Vector) = (0, 0.2, 0.5, 0)
        _Box ("Box (px) 최소 xy 최대 zw", Vector) = (0, 0, 1, 1)
        // 색 대신 스텐실 64에 윤곽만 찍는 사본(VFX_NGPlusBlackHole의 MaskHeld)은 0, 64로 둔다
        [HideInInspector] _MaskColor ("Color Mask", Float) = 15
        [HideInInspector] _MaskStencil ("Stencil Write Mask", Float) = 0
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

        // 보석 나무만 본편처럼 살짝 비친다. 나머지는 알파가 1이라 그대로 덮어쓴다.
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off
        ColorMask [_MaskColor]

        Stencil
        {
            Ref 64
            WriteMask [_MaskStencil]
            Comp Always
            Pass Replace
        }

        Pass
        {
            Name "NGPlusBlackHoleTree"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Include/NGPlusPixelFx.hlsl"
            #include "../Include/NGPlusBlackHoleFall.hlsl"
            #include "../Include/TreeGem.hlsl"

            #define PPU 32.0
            #define PIXEL_BIAS (1.0 / 300.0)
            #define TREE_HEIGHT 56.0
            #define GEM_ROWS 9 // VFX_NGPlusBlackHole의 GemRows와 같아야 한다

            TEXTURE2D(_TopTex);
            TEXTURE2D(_BotTex);
            TEXTURE2D(_TopGlowTex);
            TEXTURE2D(_BotGlowTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _TopRect;
                float4 _TopUV;
                float4 _BotRect;
                float4 _BotUV;
                float4 _TopGlowRect;
                float4 _TopGlowUV;
                float4 _BotGlowRect;
                float4 _BotGlowUV;
                float4 _TopColor;
                float4 _BotColor;
                float4 _ColBase;
                float4 _ColHot;
                float4 _Hole;
                float4 _Tree;
                float4 _Fall;
                float4 _Clock;
                float4 _Box;
                // 보석 재질의 값(수관, 밑동). 첫 줄의 w가 0이면 보석이 아니다. 담는 순서는 VFX_NGPlusBlackHole의 ReadGem과 같다.
                float4 _TopGem[GEM_ROWS];
                float4 _BotGem[GEM_ROWS];
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION; // 모서리 xy(±1), 종류 z(0 나무, 1 잎, 2 흙)
                float4 seeds : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 world : TEXCOORD0;
                nointerpolation float4 color : TEXCOORD1; // a < 0.5 나무
                nointerpolation float4 seg : TEXCOORD2;   // 부스러기 선분(px)
            };

            float4 ReadSprite(TEXTURE2D_PARAM(_tex, _samp), float2 _q, float4 _rect, float4 _uv)
            {
                float2 t = (_q - _rect.xy) / _rect.zw;
                if (any(t < 0.0) || any(t >= 1.0)) return 0.0;
                return SAMPLE_TEXTURE2D_LOD(_tex, _samp, _uv.xy + t * _uv.zw, 0);
            }

            // 본편 보석 나무의 색(알파는 비치는 정도). _q는 나무 밑동에서의 자리(px)라, 면이 나무에 붙어 함께 늘어난다.
            float4 Gem(float3 _color, float2 _q, float4 _g[GEM_ROWS])
            {
                TreeGemParams p;
                p.gemColor = _g[0].rgb;
                p.amount = _g[0].w;
                p.gemColorB = _g[1].rgb;
                p.iridescence = _g[1].w;
                p.rainbowAmount = _g[2].x;
                p.rainbowHueBase = _g[2].y;
                p.rainbowHueRange = _g[2].z;
                p.rainbowSaturation = _g[2].w;
                p.facetSize = _g[3].x;
                p.shadeSteps = _g[3].y;
                p.sweepSpeed = _g[3].z;
                p.lightFollow = _g[3].w;
                p.lightHeight = _g[4].x;
                p.facetRandomness = _g[4].y;
                p.formBulge = _g[4].z;
                p.formCenterY = _g[4].w;
                p.deepShade = _g[5].x;
                p.whiteness = _g[5].y;
                p.flashThreshold = _g[5].z;
                p.flashStrength = _g[5].w;
                p.facetVariation = _g[6].x;
                p.lumaInfluence = _g[6].y;
                p.lumaBias = _g[6].z;
                p.specStrength = _g[6].w;
                p.sparkleRatio = _g[7].x;
                p.sparkleSpeed = _g[7].y;
                p.sparkleSize = _g[7].z;
                p.sparkleBrightness = _g[7].w;
                return float4(ApplyTreeGem(_color, (_Tree.xy + _q) / PPU, _g[8].xy, PPU, p) * _g[8].z, _g[8].w);
            }

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float kind = input.positionOS.z;
                float2 corner = input.positionOS.xy;

                if (kind < 0.5)
                {
                    float2 p = lerp(_Box.xy, _Box.zw, corner * 0.5 + 0.5);
                    o.world = p / PPU;
                    o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                    return o;
                }

                float4 seed = frac(input.seeds + _Fall.w * float4(0.731, 0.417, 0.913, 0.257));
                float2 from;
                float4 texel;
                float delay;
                if (kind < 1.5)
                {
                    float2 t = float2(0.12 + 0.76 * seed.x, 0.35 + 0.6 * seed.y);
                    from = _TopRect.xy + t * _TopRect.zw;
                    texel = SAMPLE_TEXTURE2D_LOD(_TopTex, sampler_PointClamp, _TopUV.xy + t * _TopUV.zw, 0) * float4(_TopColor.rgb, 1.0);
                    delay = seed.z * (_Clock.y + 0.22);
                }
                else
                {
                    from = float2((seed.x - 0.5) * 18.0, (seed.y - 0.5) * 6.0);
                    texel = float4(SAMPLE_TEXTURE2D_LOD(_BotTex, sampler_PointClamp, _BotUV.xy + float2(0.4 + 0.2 * seed.x, 0.5) * _BotUV.zw, 0).rgb * _BotColor.rgb, 1.0);
                    delay = _Clock.y + seed.z * 0.08;
                }
                // 보석 나무에서는 보석 조각이 뜯겨 나온다
                if (_TopGem[0].w > 0.0) texel.rgb = kind < 1.5 ? Gem(texel.rgb, floor(from) + 0.5, _TopGem).rgb : Gem(texel.rgb, floor(from) + 0.5, _BotGem).rgb;
                float life = _Clock.z * (0.75 + 0.7 * seed.w);
                float u = (_Clock.x - delay) / life;
                if (u <= 0.0 || u >= 1.0 || texel.a < 0.5)
                {
                    o.positionHCS = float4(2.0, 2.0, 0.0, 1.0);
                    return o;
                }

                float bow = (seed.y * 2.0 - 1.0) * 14.0;
                float2 a = floor(FallCrumb(_Hole.xy, _Tree.xy + from, u, bow)) + 0.5;
                float2 b = floor(FallCrumb(_Hole.xy, _Tree.xy + from, max(u - 0.022 / life, 0.0), bow)) + 0.5;
                float2 lo = min(a, b) - 1.5;
                float2 hi = max(a, b) + 1.5;
                float2 p = lerp(lo, hi, corner * 0.5 + 0.5);
                float hot = smoothstep(0.8, 1.0, u);
                o.color = float4(lerp(texel.rgb, _ColHot.rgb * 1.2, hot), 1.0);
                o.seg = float4(a, b);
                o.world = p / PPU;
                o.positionHCS = TransformWorldToHClip(float3(o.world, 0.0));
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 px = floor(i.world * PPU + PIXEL_BIAS) + 0.5;
                float2 d = px - _Hole.xy;
                float r = length(d);
                if (r < _Hole.z * 0.96) discard;

                if (i.color.a > 0.5)
                {
                    if (NGPlusLinePx(px, i.seg.xy, i.seg.zw, 0.5) < 0.0) discard;
                    return float4(i.color.rgb, 1.0);
                }

                // 이 픽셀이 떨어지기 전 자리
                float fallen;
                float2 q = FallSource(_Hole.xy, d, _Fall.x, _Fall.w, fallen) - _Tree.xy;

                // 버티는 동안 블랙홀 쪽으로 휘는 나무(뿌리는 제자리)
                float up = saturate(q.y / TREE_HEIGHT);
                q.x -= _Fall.y * up * up;
                q = floor(q) + 0.5;

                float4 c = ReadSprite(TEXTURE2D_ARGS(_TopTex, sampler_PointClamp), q, _TopRect, _TopUV) * float4(_TopColor.rgb, 1.0);
                bool bTop = c.a >= 0.5;
                if (false == bTop) c = ReadSprite(TEXTURE2D_ARGS(_BotTex, sampler_PointClamp), q, _BotRect, _BotUV) * float4(_BotColor.rgb, 1.0);
                if (c.a < 0.5) discard;

                float4 pattern = ReadSprite(TEXTURE2D_ARGS(_TopGlowTex, sampler_PointClamp), q, _TopGlowRect, _TopGlowUV);
                if (pattern.a < 0.5) pattern = ReadSprite(TEXTURE2D_ARGS(_BotGlowTex, sampler_PointClamp), q, _BotGlowRect, _BotGlowUV);
                if (pattern.a >= 0.5) c.rgb = pattern.rgb * 1.2;

                bool bGem = _TopGem[0].w > 0.0;
                float alpha = 1.0;
                [branch]
                if (bGem)
                {
                    c = bTop ? Gem(c.rgb, q, _TopGem) : Gem(c.rgb, q, _BotGem);
                    // 늘어나면 뒤가 비치지 않게 꽉 찬다
                    alpha = lerp(c.a, 1.0, saturate(fallen * 4.0));
                }

                float3 color = c.rgb;
                // 빨려 들며 블랙홀 빛에 물든다. 보석은 제 색을 끝까지 지킨다.
                float glow = smoothstep(0.35, 0.95, fallen) * (bGem ? 0.3 : 1.0);
                float value = dot(c.rgb, float3(0.3, 0.5, 0.2));
                float3 lit = lerp(_ColBase.rgb, _ColHot.rgb, saturate(value * 1.8)) * (1.0 + glow * 0.5);
                color = lerp(color, lit, glow);
                color = lerp(color, _ColHot.rgb * 1.5, _Fall.z);
                return float4(color, lerp(alpha, 1.0, _Fall.z));
            }
            ENDHLSL
        }
    }
}
