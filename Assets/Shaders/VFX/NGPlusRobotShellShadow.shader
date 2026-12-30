Shader "Custom/VFX/NGPlusRobotShellShadow"
{
    // 새 게임+ 벌목 로봇+ 포탄 아래 땅에 지는 그림자. 앞은 둥근 탄 모양이고 뒤로 갈수록 가늘게 빠진다(빠르게 날아도 눈이 따라갈 수 있게 길게 둔다).
    // 블렌드·스텐실은 다른 그림자(IsometricShadowURP·CharacterShadowURP·NGPlusLumiShadow)와 같다(색은 빠르게 지나가도 보이게 조금 더 짙다) - 나무·캐릭터 그림자와 겹쳐도 두 번 어두워지지 않는다.
    // 쿼드: uv.x = 0 꼬리 끝 → 1 탄 앞 끝(땅 위). 폭은 땅 위에서 재므로(화면 세로 x 2) 가로로 날면 납작하고 세로로 날면 넓다.
    // 렌더러별 값은 쿼드로만 받아 속성 블록 없이 함께 그려진다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Shadow Color", Color) = (0, 0, 0, 0.55)
        _HalfWidth ("Half Width (땅 위 px, 가로로 날 때 화면에서는 절반)", Float) = 9
        _BodyPx ("Body Length (px, 굵기가 줄지 않는 앞부분)", Float) = 30
        _NosePx ("Nose Length (px, 둥근 앞 끝)", Float) = 12
        _Ppu ("Pixels Per Unit", Float) = 32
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
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _HalfWidth;
                float _BodyPx;
                float _NosePx;
                float _Ppu;
            CBUFFER_END

            #include "../Include/NGPlusPixelFx.hlsl"

            half4 frag(NGPlusVaryings input) : SV_Target
            {
                float2 axisU, axisV;
                NGPlusQuadAxes(input.uv, input.worldPos, axisU, axisV);
                float lenPx = max(length(axisU) * _Ppu, 1.0);
                float2 dir = axisU * _Ppu / lenPx;
                float2 headPx = (input.worldPos + axisU * (1.0 - input.uv.x) - axisV * (input.uv.y - 0.5)) * _Ppu;
                float2 v = floor(input.worldPos * _Ppu) + 0.5 - headPx;

                float2 g = float2(v.x, v.y * 2.0);
                float2 gDir = float2(dir.x, dir.y * 2.0);
                float s = dot(g, gDir) / dot(gDir, gDir); // 앞 끝에서 진행 방향으로 잰 거리(화면 px, 뒤가 음수)
                float back = -s;
                float off = length(g - gDir * s);

                float nose = 1.0 - saturate(back / _NosePx);
                float u = saturate((back - _BodyPx) / max(lenPx - _BodyPx, 1.0));
                float hw = _HalfWidth * sqrt(saturate(1.0 - nose * nose)) * pow(saturate(1.0 - u), 0.7);
                clip(min(back, lenPx - back));
                clip(hw - max(off, 0.001));
                return _BaseColor;
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
