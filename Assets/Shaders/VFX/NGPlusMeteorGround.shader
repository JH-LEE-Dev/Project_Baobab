Shader "Custom/VFX/NGPlusMeteorGround"
{
    // 새 게임+ 운석이 떨어진 땅의 그을린 자국(나무·캐릭터 뒤). 바깥으로 튄 결이 있고, 잉걸이 군데군데 달아 있다가 하나씩 꺼지며 자국도 결대로 사라진다.
    // 거리는 세로를 두 배로 편 바닥 평면에서 잰다. 좌표는 월드 픽셀(1/32)이다.
    Properties
    {
        _ColorWhite ("White (백열, a = 발광)", Color) = (1, 0.98, 0.86, 1)
        _ColorHot ("Hot (a = 발광)", Color) = (1, 0.8, 0.28, 0.5)
        _ColorFire ("Fire (a = 발광)", Color) = (1, 0.43, 0.1, 0.32)
        _ColorEmber ("Ember (a = 발광)", Color) = (0.68, 0.16, 0.08, 0.08)
        _ColorScorch ("Scorch (그을음, a = 짙기)", Color) = (0.09, 0.05, 0.07, 0.72)
        _GlowMax ("Glow Max", Float) = 2.0
        _Ppu ("Pixels Per Unit", Float) = 32
        [HideInInspector] _CenterPx ("Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _T ("Time", Float) = 0
        [HideInInspector] _SizePx ("Blast Radius", Float) = 100
        [HideInInspector] _ScorchTime ("Scorch Time", Float) = 3
        [HideInInspector] _Lean ("Lean", Float) = 0
        [HideInInspector] _Seed ("Seed", Float) = 1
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
            half4 _ColorScorch;
            float4 _CenterPx;
            float _GlowMax;
            float _Ppu;
            float _T;
            float _SizePx;
            float _ScorchTime;
            float _Lean;
            float _Seed;
        CBUFFER_END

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
            float2 v = pix + 0.5 - _CenterPx.xy;
            float2 g = float2(v.x - _Lean * _SizePx * 0.05, v.y * 2.0);
            float r = length(g);
            float2 way = g / max(r, 1.0);
            float dither = NGPlusBayer4(pix) - 0.5;

            // 넓은 굴곡 위에, 튀어 나간 가는 결이 몇 갈래만 길게 뻗는다
            float streak = NGPlusNoise2(way * 4.3 + _Seed);
            float reach = _SizePx * (0.46 + 0.22 * NGPlusNoise2(way * 1.6 + _Seed * 3.0) + 0.34 * streak * streak + 0.1 * (NGPlusNoise2(g / 13.0 + _Seed) - 0.5));
            float inside = 1.0 - r / reach;
            if (inside <= 0.0) discard;

            float k = saturate(_T / _ScorchTime);
            float grain = NGPlusNoise2(g / 8.0 + _Seed);
            float clump = NGPlusNoise2(g / 27.0 + _Seed * 2.0);
            float ember = grain * 0.62 + clump * 0.5 + saturate(inside) * 0.3 - 0.76 - k * 0.5;
            if (ember + dither * 0.05 > 0.0) return Heat(0.98 - saturate(ember * 3.4) * 0.62 + k * 0.3);

            float fade = 1.0 - smoothstep(0.6, 1.0, k + (0.5 - grain) * 0.3);
            float cover = NGPlusDitherStep(saturate(inside * 2.4 + (grain - 0.5) * 0.8) * fade, 2.0, 0.8, pix);
            if (cover <= 0.0) discard;
            return half4(_ColorScorch.rgb, (half)(_ColorScorch.a * cover));
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusMeteorGround2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex MeteorVert
            #pragma fragment frag
            #pragma target 3.5
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusMeteorGroundForward"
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
