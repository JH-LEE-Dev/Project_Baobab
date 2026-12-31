Shader "Custom/VFX/NGPlusMeteorShadow"
{
    // 새 게임+ 떨어지는 운석이 땅에 드리우는 그림자. 높이 있을 때는 작고 옅다가 땅에 가까워지며 커지고 짙어진다.
    // 블렌드·스텐실은 다른 그림자(IsometricShadowURP·CharacterShadowURP·NGPlusLumiShadow)와 같아 나무 그림자와 겹쳐도 두 번 어두워지지 않는다.
    Properties
    {
        [MainColor] _BaseColor ("Shadow Color", Color) = (0, 0, 0, 0.5)
        _Ppu ("Pixels Per Unit", Float) = 32
        [HideInInspector] _CenterPx ("Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SizePx ("Radius", Float) = 32
        [HideInInspector] _Near ("Near (0 높다 → 1 땅)", Float) = 0
        [HideInInspector] _Seed ("Seed", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+1" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            Stencil
            {
                Ref 4
                ReadMask 4
                WriteMask 4
                Comp NotEqual
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex MeteorVert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _CenterPx;
                float _Ppu;
                float _SizePx;
                float _Near;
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

            half4 frag(MeteorVaryings input) : SV_Target
            {
                float2 v = floor(input.worldPos * _Ppu) + 0.5 - _CenterPx.xy;
                float2 g = float2(v.x, v.y * 2.0);
                float r = length(g);
                float rough = NGPlusNoise2(g / max(r, 1.0) * 1.7 + _Seed);
                clip(_SizePx * lerp(0.45, 1.0, _Near) * lerp(0.82, 1.14, rough) - r);
                return half4(_BaseColor.rgb, (half)(_BaseColor.a * lerp(0.35, 1.0, _Near)));
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
