Shader "Custom/VFX/NGPlusBlackHole"
{
    // 새 게임+ 블랙홀(3스테이지 전리품)의 본체. 나무 위에 뜬 검은 별과 둘레를 도는 빛의 원반, 그 뒤 화면이 휘어 보이는 것까지 쿼드 한 장으로 그린다.
    // 픽셀(월드 32PPU)마다 빛 한 가닥을 블랙홀 옆으로 쏘아 휘어지는 길을 따라간다(슈바르츠실트 근사). 원반에 닿으면 원반 색, 삼켜지면 검정,
    // 빠져나가면 휘어 나간 자리의 화면(_CameraSortingLayerTexture)을 보여 준다. 원반 뒤쪽이 본체 위아래로 휘어 넘어와 보이는 모양은 이 계산에서 저절로 나온다.
    // 원반의 결은 반지름 띠마다 따로 흐르는 무늬라 안쪽이 빠르고 바깥이 느리게 돌며, 다가오는 쪽이 더 밝다.
    // 같은 재질의 두 번째 쿼드(종류 1)는 본체 바깥의 숲이다. 맺힐 때와 꺼질 때 화면이 안으로 끌려가고, 열리고 터질 때 출렁임이 숲을 훑고 지나가며 둘레가 밝아진다.
    // 섞기는 One SrcAlpha다. 알파 0이면 그 픽셀을 갈아 끼우고, 1이면 빛만 더하고, 그 사이면 어둡게 한다. 값은 VFX_NGPlusBlackHole이 MaterialPropertyBlock으로 넘긴다.
    Properties
    {
        _GlowMax ("Glow Max (가장 밝은 픽셀의 배율)", Float) = 2.2
        _GlowBase ("Glow Base (중간 픽셀의 배율)", Float) = 1.05
        _ColVoid ("Void", Color) = (0.01, 0.006, 0.03, 1)
        _ColDeep ("Deep", Color) = (0.42, 0.22, 0.85, 1)
        _ColBase ("Base", Color) = (0.74, 0.5, 1, 1)
        _ColHot ("Hot", Color) = (0.97, 0.9, 1, 1)
        // 원반이 누운 정도(도): 카메라가 원반 면 위로 올라간 각, 화면에서 기운 각
        _Elevation ("Elevation", Float) = 6
        _Roll ("Roll", Float) = -17
        // 원반 안쪽·바깥 반지름(슈바르츠실트 반지름 단위. 그림자 반지름은 2.6)
        _DiskInner ("Disk Inner", Float) = 2.9
        _DiskOuter ("Disk Outer", Float) = 13
        _Spin ("Spin", Float) = 9
        _Center ("Center (px) xy, 그림자 반지름(px) z", Vector) = (0, 0, 16, 0)
        // 시작 뒤 시간(초), 번쩍임(0~1), 화면 휘어짐 세기, 쿼드 반지름(px)
        _State ("State", Vector) = (0, 0, 1, 100)
        // 안으로 끌리는 거리(px), 끌리는 반지름(px), 출렁임 반지름(px), 출렁임 거리(px)
        _Warp ("Warp", Vector) = (0, 1, 0, 0)
        // 둘레 밝기(음수면 어두워짐), 빛 반지름(px), 바깥 쿼드 반지름(px), 출렁임 모양 시드
        _Light ("Light", Vector) = (0, 1, 1, 0)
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

        Blend One SrcAlpha, Zero One
        ZWrite Off
        ZTest Always
        Cull Off

        // 앞에 선 나무·캐릭터의 윤곽(NGPlusFrontMask)이 찍힌 칸은 비켜 그린다
        Stencil
        {
            Ref 64
            ReadMask 64
            WriteMask 0
            Comp NotEqual
        }

        Pass
        {
            Name "NGPlusBlackHole"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Include/NGPlusPixelFx.hlsl"

            #define PPU 32.0
            #define PIXEL_BIAS (1.0 / 300.0)
            #define SHADOW_RADIUS 2.6
            #define MAX_STEPS 72

            TEXTURE2D(_CameraSortingLayerTexture);

            CBUFFER_START(UnityPerMaterial)
                float _GlowMax;
                float _GlowBase;
                float4 _ColVoid;
                float4 _ColDeep;
                float4 _ColBase;
                float4 _ColHot;
                float _Elevation;
                float _Roll;
                float _DiskInner;
                float _DiskOuter;
                float _Spin;
                float4 _Center;
                float4 _State;
                float4 _Warp;
                float4 _Light;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 world : TEXCOORD0;
                nointerpolation float kind : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                o.kind = input.positionOS.z;
                float2 world = (_Center.xy + input.positionOS.xy * (o.kind > 0.5 ? _Light.z : _State.w)) / PPU;
                o.world = world;
                o.positionHCS = TransformWorldToHClip(float3(world, 0.0));
                return o;
            }

            // 각도 방향으로 이어지는 1차원 무늬(칸 수가 정수라 한 바퀴 돌아도 이음매가 없다)
            float RingNoise(float _turn, float _count, float _seed)
            {
                float x = _turn * _count;
                float i = floor(x);
                float f = x - i;
                f = f * f * (3.0 - 2.0 * f);
                float a = NGPlusHash2(float2(i - _count * floor(i / _count), _seed));
                i += 1.0;
                float b = NGPlusHash2(float2(i - _count * floor(i / _count), _seed));
                return lerp(a, b, f);
            }

            // 원반의 밝기(0이면 빈 곳). _uv = 원반 면 위 자리
            float DiskLight(float2 _uv, float _age)
            {
                float r = length(_uv);
                if (r < _DiskInner || r > _DiskOuter) return 0.0;

                float turn = atan2(_uv.y, _uv.x) / TWO_PI;

                // 띠마다 제 속도로 돈다(안쪽이 빠르다). 굵은 무늬는 밝고 어두운 덩이를, 잔 무늬는 가는 빛줄기를 만든다.
                float band = floor(r * 3.0);
                float speed = _Spin * pow(max(band / 3.0, 1.0), -1.5);
                float coarse = RingNoise(turn + speed * _age * 0.5, 3.0, 5.0) * 0.5 + RingNoise(turn + speed * _age * 0.7, 5.0, floor(band / 3.0) + 9.0) * 0.5;
                float fine = RingNoise(turn + speed * _age + NGPlusHash(band), 7.0 + floor(r), band + 17.0);

                // 바깥 끝은 무늬에 따라 들쭉날쭉하게 찢어진다
                float x = (r - _DiskInner) / (_DiskOuter * (0.62 + 0.38 * coarse) - _DiskInner);
                if (x >= 1.0) return 0.0;

                float rest = 1.0 - x;
                float profile = rest * (0.35 + 0.75 * rest * rest);
                // 다가오는 쪽이 밝다
                float beam = 1.0 + 0.32 * _uv.x / r;
                // 양옆 끝은 원반을 비스듬히 길게 뚫고 보는 자리라 밝고, 본체 위로 휘어 넘어온 뒤쪽은 옅다
                float side = abs(_uv.x) / r;
                beam *= lerp(0.42, 1.5, side * side);
                return profile * (0.3 + 0.55 * coarse + 0.95 * fine * fine) * beam;
            }

            // 숲이 밀리고 끌리는 거리(px)와 출렁임 마루의 세기. 원반과 같은 쪽으로 기운 납작한 고리가 울퉁불퉁하게 퍼진다.
            float2 Warp(float2 _d, out float _crest)
            {
                _crest = 0.0;
                float r = max(length(_d), 0.001);
                float2 dir = _d / r;
                // 끌리는 반지름은 그 방향의 화면 끝을 넘지 않는다. 끝에 닿기 전에 끌림이 0이 되므로 화면 밖 그림이 필요 없다.
                float4 here = TransformWorldToHClip(float3(_Center.xy / PPU, 0.0));
                float4 there = TransformWorldToHClip(float3(_Center.xy / PPU + 1.0, 0.0));
                float2 toEdge = (1.0 + here.xy / here.w * sign(_d * (there.xy / there.w - here.xy / here.w)) * -1.0) / abs(there.xy / there.w - here.xy / here.w) * PPU;
                float2 press = abs(dir) / max(toEdge, 8.0);
                press *= press;
                float whole = 1.0 / (_Warp.y * _Warp.y);
                float reach = pow(press.x * press.x * press.x + press.y * press.y * press.y + whole * whole * whole, -1.0 / 6.0);
                float x = r / max(reach, 1.0);
                float2 offset = x < 1.0 ? dir * (_Warp.x * reach / _Warp.y * 6.75 * x * (1.0 - x) * (1.0 - x)) : 0.0;
                if (_Warp.w < 0.3) return offset;

                float s, c;
                sincos(radians(_Roll * 0.6), s, c);
                float2 e = float2(_d.x * c + _d.y * s, (_d.y * c - _d.x * s) * 1.5);
                float angle = atan2(e.y, e.x);
                float rough = sin(angle * 3.0 + _Light.w) * 0.07 + sin(angle * 5.0 - _Light.w * 1.7) * 0.045 + sin(angle * 8.0 + _Light.w * 2.3) * 0.025;
                float k = (length(e) - _Warp.z * (1.0 + rough)) / (16.0 + _Warp.z * 0.14);
                if (abs(k) >= 1.0) return offset;

                float bump = (1.0 - k * k) * (1.0 - k * k);
                _crest = bump * saturate(_Warp.w / 10.0) * (0.75 + 3.0 * rough);
                return offset - dir * (_Warp.w * bump);
            }

            float3 Behind(float2 _px)
            {
                float4 clip = TransformWorldToHClip(float3(_px / PPU, 0.0));
                float2 uv = clip.xy / clip.w * 0.5 + 0.5;
                #if UNITY_UV_STARTS_AT_TOP
                uv.y = 1.0 - uv.y;
                #endif
                // 화면 밖에는 가져올 그림이 없다. 가장자리에서 거울처럼 되접어 끝줄이 길게 번지지 않게 한다.
                uv = 1.0 - abs(1.0 - abs(uv));
                return SAMPLE_TEXTURE2D_LOD(_CameraSortingLayerTexture, sampler_PointClamp, clamp(uv, 0.002, 0.998), 0).rgb;
            }

            // 둘레가 밝아지거나 어두워지는 정도. 띠가 보이지 않게 촘촘히 끊고 경계는 체커로 섞는다.
            float Glow(float2 _px, float2 _d)
            {
                float f = saturate(1.0 - length(_d) / max(_Light.y, 1.0));
                f = f * f * 40.0 + (NGPlusChecker(floor(_px)) ? 0.25 : -0.25);
                return max(floor(f + 0.5), 0.0) / 40.0 * _Light.x;
            }

            float3 Lit(float3 _color, float _glow)
            {
                if (_glow <= 0.0) return _color * (1.0 + _glow);

                // 이미 밝은 바닥(모래·눈)은 덜 밝힌다. 그대로 곱하면 그 자리만 하얗게 날아간다.
                float bright = max(_color.r, max(_color.g, _color.b));
                return _color + (_color * lerp(_ColBase.rgb, 1.0, 0.35) + _ColBase.rgb * 0.05) * (_glow / (1.0 + 2.2 * bright * _glow));
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 px = floor(i.world * PPU + PIXEL_BIAS) + 0.5;
                float2 d = px - _Center.xy;
                float crest;
                float2 warp = Warp(d, crest);
                float glow = Glow(px, d) + crest * 0.4;
                if (i.kind > 0.5)
                {
                    float2 move = round(warp);
                    if (dot(move, move) > 0.5) return float4(Lit(Behind(px + move), glow), 0.0);
                    if (abs(glow) < 0.01) discard;
                    if (glow < 0.0) return float4(0.0, 0.0, 0.0, 1.0 + glow);
                    return float4(Lit(Behind(px), glow) - Behind(px), 1.0);
                }

                float unitPx = max(_Center.z, 0.001) / SHADOW_RADIUS;
                float2 b = d / unitPx;
                float reach = _State.w / unitPx;
                float bLen = length(b);
                if (bLen > reach) discard;

                // 원반 면의 축
                float se, ce, sr, cr;
                sincos(radians(_Elevation), se, ce);
                sincos(radians(_Roll), sr, cr);
                float3 axisU = float3(cr, sr, 0.0);
                float3 normal = float3(-sr * ce, cr * ce, se);
                float3 axisV = cross(normal, axisU);

                float zFar = min(reach, 11.0);
                float3 pos = float3(b, zFar);
                float3 dir = float3(0.0, 0.0, -1.0);
                float h2 = dot(b, b);
                float side = dot(pos, normal);
                float light = 0.0;
                float crossed = 0.0;
                float state = 0.0; // 0 빠져나감, 1 원반, 2 삼켜짐

                [loop]
                for (int s = 0; s < MAX_STEPS; s++)
                {
                    float r2 = dot(pos, pos);
                    float r = sqrt(r2);
                    if (r < 1.0) { state = 2.0; break; }
                    if (pos.z < -zFar || (pos.z > zFar + 0.5)) break;

                    float dt = clamp(0.22 * (r - 0.75), 0.05, 1.1);
                    float3 accel = -1.5 * h2 * pos / (r2 * r2 * r);
                    dir += accel * dt;
                    float3 next = pos + dir * dt;
                    float nextSide = dot(next, normal);
                    if (side * nextSide < 0.0)
                    {
                        float3 hit = lerp(pos, next, side / (side - nextSide));
                        float l = DiskLight(float2(dot(hit, axisU), dot(hit, axisV)), _State.x);
                        // 겹쳐 보이는 원반은 더 밝은 쪽을 남긴다
                        l *= 1.0 + 0.8 * _State.y;
                        // 본체에 바짝 붙은 겹상은 한 픽셀보다 얇아 점점이 깨져 보인다. 그리지 않는다.
                        crossed += 1.0;
                        if (l > 0.13 && (crossed < 1.5 || bLen > SHADOW_RADIUS * 1.12)) { light = l; state = 1.0; break; }
                    }
                    side = nextSide;
                    pos = next;
                }

                if (state > 1.5) return float4(_ColVoid.rgb, 0.0);

                if (state > 0.5)
                {
                    float3 color = _ColDeep.rgb * _GlowBase;
                    if (light > 0.27) color = _ColBase.rgb * _GlowBase;
                    if (light > 0.55) color = _ColHot.rgb * _GlowBase;
                    if (light > 0.95) color = _ColHot.rgb * _GlowMax;
                    return float4(color, 0.0);
                }

                // 빠져나간 빛이 가리키는 뒤쪽 화면. 쿼드 끝으로 갈수록 원래 자리로 돌아온다.
                float back = max(-dir.z, 0.15);
                float2 bent = pos.xy + dir.xy / back * 2.0;
                float keep = 1.0 - smoothstep(0.45, 1.0, bLen / reach);
                // 바로 아래 땅은 거의 휘지 않는다. 휘면 땅의 그림자가 초승달로 찌그러져 어디 위에 떠 있는지 읽히지 않는다.
                keep *= 1.0 - 0.9 * smoothstep(SHADOW_RADIUS * 0.9, SHADOW_RADIUS * 1.6, -b.y);
                float2 offset = (bent - b) * unitPx * keep * _State.z;
                offset = clamp(offset, -_State.w * 1.6, _State.w * 1.6);
                offset = round(offset + warp);
                if (dot(offset, offset) < 0.5) discard;

                float3 bg = Lit(Behind(px + offset), glow);
                // 본체에 가까울수록 빛이 삼켜져 어두워진다(밝은 숲에서도 원반이 또렷하다)
                float dim = smoothstep(SHADOW_RADIUS * 0.9, SHADOW_RADIUS * 2.6, bLen);
                bg = lerp(_ColVoid.rgb, bg, 0.22 + 0.78 * dim);
                return float4(bg, 0.0);
            }
            ENDHLSL
        }
    }
}
