// 옵션 미리보기 창. 시안(Docs/Roguelike/_Work/OptionArtMockup/index.src.html)의 mini, halo, scn을 옮긴 것입니다.
// 사각형 한 장(테두리 포함 104x180 아트 픽셀)에 테두리와 장면을 함께 그립니다. 계산은 선형 색 공간입니다.
// 텍스처 좌표는 시안과 같이 위에서 아래로 세고, 읽을 때만 뒤집습니다(Load는 아래에서부터).
Shader "UI/OptionPreview"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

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
            #pragma target 3.5
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // 모닥불 10초(300장, 20열): 8×8 조각(색 번호 RG, 가로 128개) + 조각 번호 지도(RG, 프레임마다 15×24칸) + 색표.
            // 블룸 층은 절반 크기의 색 번호(RG) + 색표.
            Texture2D _FireTiles, _FireMap, _FirePalette, _GlowIndex, _GlowPalette;
            float4 _FireTiles_TexelSize;    // w = 조각 그림의 높이
            // 모닥불 바탕·크로스헤어 바탕(뜬 눈 | 감은 눈), 크로스헤어 모양, 강조 장면(바닥 | 캐릭터 | 감은 눈 캐릭터 | 나무)
            Texture2D _FireBase, _CrossBase, _CrossMask, _Highlight;
            sampler2D _CrossGlow;
            sampler3D _Lut, _StarLut;
            // 블룸 효과 장면: OptionPreviewBloom이 그린 그림판과 블룸 층(첫 줄이 창의 위쪽)
            sampler2D _StarScene, _StarBloom;

            float _Ev, _Bloom, _Chroma, _Frame, _Cross, _Mix, _SceneFrom, _SceneTo, _Blink;
            float _GlowScale, _CrossGlowScale, _HighlightMode;
            float4 _HighlightColor;     // sRGB 값
            float4 _Offset;             // 흔들림(텍셀, 아래가 +)
            float4 _Screen;             // 창 안쪽이 놓인 640x360 자리 (x, y, 폭, 높이)
            float4 _ClipRect;

            static const float2 SCENE = float2(116.0, 192.0);   // 창(100x176)보다 사방 8칸 넓다
            static const float2 HALF = float2(58.0, 96.0);
            static const float MARGIN = 8.0;
            static const float HOT_SCALE = 2.2;                 // 색표의 밝은 색(1 초과) 배율
            static const float STAR_BLOOM = 5.0;                // 게임 블룸 세기
            static const uint FIRE_COLUMNS = 20;
            static const int2 FIRE_TILES = int2(15, 24);        // 한 프레임의 조각 수
            static const int FIRE_MAP_HEIGHT = 360;             // 24칸 × 15행
            static const uint TILE_SIZE = 8;                    // 나눗셈을 가볍게 하려고 부호 없는 정수
            static const uint TILE_COLUMNS = 128;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = v.texcoord;
                OUT.color = v.color;
                return OUT;
            }

            float3 ToLinear(float3 c)
            {
                return lerp(c / 12.92, pow(abs((c + 0.055) / 1.055), 2.4), step(0.04045, c));
            }

            // 위에서부터 센 좌표로 읽는다
            float4 Fetch(Texture2D tex, int2 p, int height)
            {
                return tex.Load(int3(p.x, height - 1 - p.y, 0));
            }

            // RG에 나눠 담은 번호(R: 낮은 8비트, G: 높은 8비트)
            int Code(Texture2D tex, int2 p, int height)
            {
                float4 code = Fetch(tex, p, height);
                return (int)(code.r * 255.0 + 0.5) + (int)(code.g * 255.0 + 0.5) * 256;
            }

            float4 Palette(Texture2D indexTex, Texture2D paletteTex, int2 p, int height)
            {
                int index = Code(indexTex, p, height);
                return paletteTex.Load(int3(index & 255, index >> 8, 0));
            }

            float2 ScenePoint(int s, float2 u)
            {
                float2 shift = (0 == s) ? _Offset.xy : float2(0.0, 0.0);
                return clamp(u * _Screen.zw + MARGIN + shift, 0.01, SCENE - 0.01);
            }

            int2 FireFrame()
            {
                uint f = (uint)(_Frame + 0.5);
                return int2(f % FIRE_COLUMNS, f / FIRE_COLUMNS);
            }

            // 지도에서 이 칸이 든 조각의 번호를 찾고, 그 조각에서 색 번호를 읽는다
            float4 Fire(int2 frame, int2 cell)
            {
                uint2 c = (uint2)cell;
                uint tile = (uint)Code(_FireMap, frame * FIRE_TILES + (int2)(c / TILE_SIZE), FIRE_MAP_HEIGHT);
                int2 p = (int2)(uint2(tile % TILE_COLUMNS, tile / TILE_COLUMNS) * TILE_SIZE + c % TILE_SIZE);
                return Palette(_FireTiles, _FirePalette, p, (int)(_FireTiles_TexelSize.w + 0.5));
            }

            // 장면 0 모닥불, 1 캐릭터 강조, 2 크로스헤어, 3 별 연결고리
            float3 HighlightScene(int2 p)
            {
                int2 charTile = int2(p.x + ((0.5 < _Blink) ? 232 : 116), p.y);
                float4 ground = Fetch(_Highlight, p, 192);
                float4 body = Fetch(_Highlight, charTile, 192);
                float4 tree = Fetch(_Highlight, int2(p.x + 348, p.y), 192);
                float3 col = lerp(lerp(ground.rgb, body.rgb, body.a), tree.rgb, tree.a);

                int mode = (int)(_HighlightMode + 0.5);
                if (0 != mode)
                {
                    bool on = 0.5 < body.a;
                    if (2 != mode)
                    {
                        if (on) col = body.rgb;
                        else
                        {
                            // 그림 밖의 이웃은 비어 있는 것으로 본다
                            bool left = 0 < p.x && 0.5 < Fetch(_Highlight, charTile + int2(-1, 0), 192).a;
                            bool right = 115 > p.x && 0.5 < Fetch(_Highlight, charTile + int2(1, 0), 192).a;
                            bool up = 0 < p.y && 0.5 < Fetch(_Highlight, charTile + int2(0, -1), 192).a;
                            bool down = 191 > p.y && 0.5 < Fetch(_Highlight, charTile + int2(0, 1), 192).a;
                            if (left || right || up || down) col = _HighlightColor.rgb;
                        }
                    }
                    if (1 < mode && on && 0.5 < tree.a) col = _HighlightColor.rgb;
                }
                return ToLinear(col);
            }

            float3 Mini(int s, float2 u)
            {
                float2 p = ScenePoint(s, u);
                int2 cell = (int2)floor(p);
                int2 blinkCell = cell + int2((0.5 < _Blink) ? 116 : 0, 0);
                float3 result = float3(0.0, 0.0, 0.0);

                if (3 == s)
                {
                    result = tex2Dlod(_StarScene, float4(u, 0.0, 0.0)).rgb;
                }
                else if (1 == s)
                {
                    result = HighlightScene(cell);
                }
                else if (2 == s)
                {
                    float3 ground = Fetch(_CrossBase, blinkCell, 192).rgb;
                    float3 mask = Fetch(_CrossMask, (int2)floor(clamp(u, 0.0, 0.9999) * _Screen.zw * 3.0), 528).rgb;
                    float alpha = mask.r * _Cross;
                    result = ground * (1.0 - alpha) + float3(0.7913, 0.7808, 0.7808) * (1.0 + 1.35 * mask.g) * alpha * mask.b;
                }
                else
                {
                    float4 t = Fire(FireFrame(), cell);
                    if (0.85 < t.a) result = t.rgb * HOT_SCALE;
                    else if (0.5 < t.a) result = t.rgb;
                    else result = Fetch(_FireBase, blinkCell, 192).rgb;
                }
                return result;
            }

            float3 Glow(int2 p)
            {
                return Palette(_GlowIndex, _GlowPalette, p, 1440).rgb;
            }

            float3 Halo(int s, float2 u)
            {
                if (1 == s) return float3(0.0, 0.0, 0.0);
                if (3 == s) return tex2Dlod(_StarBloom, float4(u, 0.0, 0.0)).rgb * STAR_BLOOM * _Bloom;

                float2 q = clamp(ScenePoint(s, u) / 2.0, 0.5, HALF - 0.5);
                if (2 == s)
                {
                    float3 cross = tex2Dlod(_CrossGlow, float4(q.x / HALF.x, 1.0 - q.y / HALF.y, 0.0, 0.0)).rgb;
                    return cross * _CrossGlowScale * _Bloom * pow(max(0.0, (_Cross - 0.45) / 0.55), 1.75);
                }

                // 색 번호라 텍스처 필터를 쓸 수 없어 네 칸을 직접 섞는다
                float2 pos = q + FireFrame() * HALF - 0.5;
                int2 i = (int2)floor(pos);
                float2 f = pos - floor(pos);
                float3 top = lerp(Glow(i), Glow(i + int2(1, 0)), f.x);
                float3 bottom = lerp(Glow(i + int2(0, 1)), Glow(i + int2(1, 1)), f.x);
                return lerp(top, bottom, f.y) * _GlowScale * _Bloom;
            }

            // 장면 → (흔들림, 색수차) → 블룸 → 비네트 → 명도 → 32단계 색보정 표
            // 색수차는 창이 놓인 화면 자리(640x360) 기준으로 벌어진다
            float3 SceneColor(int s, float2 w)
            {
                float2 screen = float2(640.0, 360.0);
                float2 k = 2.0 * (_Screen.xy + w * _Screen.zw) / screen - 1.0;
                float2 d = -k * dot(k, k) * _Chroma * 0.05 / 3.0 * screen / _Screen.zw;

                float3 m;
                if (0.0 < _Chroma) m = float3(Mini(s, w).r, Mini(s, w + d).g, Mini(s, w + 2.0 * d).b);
                else m = Mini(s, w);
                m += Halo(s, w);

                // 비네트는 스테이지마다 다르다(1스테이지: 0.15, 부드러움 0.4 / 3스테이지: 0.22, 0.45)
                bool star = 3 == s;
                float2 v = abs(w - 0.5) * (star ? 0.66 : 0.45);
                float f = pow(saturate(1.0 - dot(v, v)), star ? 2.25 : 2.0);
                float3 vignette = star ? float3(0.02, 0.03, 0.12) : float3(0.03, 0.1, 0.06);
                m = saturate(m * lerp(vignette, float3(1.0, 1.0, 1.0), f) * exp2(_Ev));
                float4 lut = float4((m * 31.0 + 0.5) / 32.0, 0.0);
                return star ? tex3Dlod(_StarLut, lut).rgb : tex3Dlod(_Lut, lut).rgb;
            }

            float4 frag(v2f IN) : SV_Target
            {
                float2 art = float2(IN.texcoord.x, 1.0 - IN.texcoord.y) * float2(104.0, 180.0);
                int2 px = (int2)floor(art);

                // 테두리: 바깥 1px 검정, 안쪽 1px 밝은 색, 2px 둥근 모서리
                int2 edge = min(px, int2(103, 179) - px);      // 가까운 가장자리에서 센 칸
                float4 color = float4(0.0, 0.0, 0.0, 1.0);
                float3 light = ToLinear(float3(241.0, 239.0, 230.0) / 255.0);
                if (1 >= edge.x + edge.y) color.a = 0.0;
                else if (0 == edge.x || 0 == edge.y || (1 == edge.x && 1 == edge.y)) color.rgb = float3(0.0, 0.0, 0.0);
                else if (1 == edge.x || 1 == edge.y || (2 == edge.x && 2 == edge.y)) color.rgb = light;
                else
                {
                    float2 w = (art - 2.0) / _Screen.zw;
                    float3 scene = SceneColor((int)(_SceneTo + 0.5), w);
                    if (1.0 > _Mix) scene = lerp(SceneColor((int)(_SceneFrom + 0.5), w), scene, _Mix);
                    color.rgb = scene;
                }

                color.a *= IN.color.a;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }
}
