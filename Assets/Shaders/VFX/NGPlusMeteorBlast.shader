Shader "Custom/VFX/NGPlusMeteorBlast"
{
    // 새 게임+ 운석이 땅에 부딪친 순간의 폭발과, 땅을 따라 굴러 나가는 불먼지(같은 셰이더를 재질 사본 둘로 나눠 쓴다).
    // 덩이마다 앞뒤가 있어 앞의 것이 뒤의 것을 가린다. 덩이는 저마다 다른 때에 부풀고 식어, 속은 희게 타고 가장자리부터 재 연기로 바뀐다.
    // 폭발 한가운데를 보는 쪽은 더 뜨겁고, 식은 연기는 위가 밝고 아래가 어둡다. 다 식은 덩이는 결대로 뜯겨 흩어진다.
    // 덩이의 자리·크기·온도는 VFX_NGPlusMeteor가 프레임마다 계산해 앞에 있는 것부터 배열로 넘긴다. 좌표는 월드 픽셀(1/32)이다.
    Properties
    {
        _ColorWhite ("White (백열, a = 발광)", Color) = (1, 0.98, 0.86, 1)
        _ColorHot ("Hot (a = 발광)", Color) = (1, 0.8, 0.28, 0.5)
        _ColorFire ("Fire (a = 발광)", Color) = (1, 0.43, 0.1, 0.32)
        _ColorEmber ("Ember (a = 발광)", Color) = (0.68, 0.16, 0.08, 0.08)
        _ColorSmoke ("Smoke (재 연기)", Color) = (0.38, 0.3, 0.31, 0)
        _ColorSmokeDark ("Smoke Dark (연기 그늘)", Color) = (0.25, 0.18, 0.21, 0)
        _ColorSmokeLight ("Smoke Light (연기 윗면)", Color) = (0.53, 0.44, 0.43, 0)
        _SmokeAlpha ("Smoke Alpha (연기가 가장 짙은 곳)", Range(0, 1)) = 0.86
        _GlowMax ("Glow Max", Float) = 2.4
        _Ppu ("Pixels Per Unit", Float) = 32
        [HideInInspector] _CenterPx ("Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SizePx ("Size", Float) = 100
        [HideInInspector] _Squash ("Squash", Float) = 1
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

        Blend SrcAlpha OneMinusSrcAlpha, Zero One
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ColorWhite;
            half4 _ColorHot;
            half4 _ColorFire;
            half4 _ColorEmber;
            half4 _ColorSmoke;
            half4 _ColorSmokeDark;
            half4 _ColorSmokeLight;
            float4 _CenterPx;
            float _SmokeAlpha;
            float _GlowMax;
            float _Ppu;
            float _SizePx;
            float _Squash;
        CBUFFER_END

        #define MAX_PUFFS 79
        float4 _Puffs[MAX_PUFFS];     // xy = 가운데에서의 자리(px), z = 반지름, w = 온도(1 백열 → 0 재)
        float4 _PuffInfo[MAX_PUFFS];  // x = 흩어진 정도(0 → 1), y = 씨앗
        int _PuffCount;

        #include "../Include/NGPlusPixelFx.hlsl"

        struct MeteorAttributes { float3 positionOS : POSITION; };
        struct MeteorVaryings { float4 positionHCS : SV_POSITION; float2 worldPos : TEXCOORD0; };

        MeteorVaryings MeteorVert(MeteorAttributes input)
        {
            MeteorVaryings o = (MeteorVaryings)0;
            float3 world = TransformObjectToWorld(input.positionOS);
            o.positionHCS = TransformWorldToHClip(world);
            o.worldPos = world.xy;
            return o;
        }

        half4 Lit(half4 _color)
        {
            return half4((half3)(_color.rgb * lerp(1.0, _GlowMax, _color.a)), 1.0h);
        }

        // 식은 정도(0 = 백열 → 1 = 잉걸)에 맞는 불 색
        half4 Heat(float _cool)
        {
            return Lit(_cool < 0.25 ? _ColorWhite : (_cool < 0.5 ? _ColorHot : (_cool < 0.8 ? _ColorFire : _ColorEmber)));
        }

        half4 frag(MeteorVaryings input) : SV_Target
        {
            float2 pix = floor(input.worldPos * _Ppu);
            float2 p = pix + 0.5 - _CenterPx.xy;
            float dither = NGPlusBayer4(pix) - 0.5;

            float4 sum = 0.0;
            [loop] for (int i = 0; i < _PuffCount; i++)
            {
                float4 puff = _Puffs[i];
                if (puff.z < 1.0) continue;
                float2 d = p - puff.xy;
                float2 q = float2(d.x, d.y * _Squash) / puff.z;
                float rr = dot(q, q);
                if (rr > 1.5) continue;

                // 덩이에 붙어 함께 움직이는 결. 가장자리를 뭉게뭉게 부풀리고, 식으면 이 결대로 뜯긴다.
                float worn = _PuffInfo[i].x;
                float seed = _PuffInfo[i].y;
                float c = cos(seed); // 덩이마다 결의 방향을 돌려 바둑판 결이 드러나지 않게 한다
                float a = sin(seed);
                float n = NGPlusNoise2(float2(q.x * c - q.y * a, q.x * a + q.y * c) * (1.5 + puff.z * 0.034) + seed);
                float inside = 1.0 - rr + (n - 0.55) * 1.1 - worn * worn * 1.15;
                if (inside < 0.03 + dither * 0.1) continue;

                float2 inward = -puff.xy / max(length(puff.xy), _SizePx * 0.2);
                float facing = dot(q, inward);
                // 속이 뜨겁고 가장자리가 먼저 식는다. 결은 경계를 흔들 만큼만 섞는다(크면 얼룩무늬가 된다).
                float hot = puff.w * (0.6 + 0.48 * saturate(1.0 - rr)) + (facing * 0.3 + (n - 0.5) * 0.52) * saturate(puff.w * 4.0) * saturate(1.5 - puff.w);
                float4 layer;
                if (hot > 0.23)
                {
                    layer = float4(Heat(1.0 - saturate((hot - 0.23) / 0.6) + dither * 0.08).rgb, 1.0);
                }
                else
                {
                    // 갓 식은 연기는 불을 보는 쪽이 붉다
                    float tone = 0.5 + q.y * 0.5 + (n - 0.5) * 1.15 - 0.12 * facing;
                    tone += dither * 0.16;
                    half3 smoke = tone > 0.66 ? _ColorSmokeLight.rgb : (tone > 0.36 ? _ColorSmoke.rgb : _ColorSmokeDark.rgb);
                    if (hot + facing * 0.05 + dither * 0.05 > 0.15) smoke = lerp(smoke, _ColorEmber.rgb, 0.6h);
                    float thick = NGPlusDitherStep(saturate(inside * 2.6 + 0.35) * (1.0 - 0.5 * worn), 2.0, 0.7, pix);
                    layer = float4(smoke, thick * _SmokeAlpha);
                }
                sum += (1.0 - sum.a) * float4(layer.rgb * layer.a, layer.a);
                if (sum.a > 0.9) break;
            }
            if (sum.a < 0.02) discard;
            return half4(sum.rgb / sum.a, sum.a);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusMeteorBlast2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex MeteorVert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusMeteorBlastForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex MeteorVert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
