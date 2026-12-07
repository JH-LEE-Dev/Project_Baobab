Shader "Custom/VFX/NGPlusLumiFirefly"
{
    // 새 게임+ 루미 본체 - 캐릭터 곁을 돌아다니는 반딧불이.
    // 본체는 1 ~ 2픽셀 도트뿐이고, HDR 밝기로 블룸을 받아 화면에서는 3 ~ 5픽셀쯤의 빛 덩어리로 보인다.
    // 도트 모양은 정해 두지 않고 짧게 바뀐다(2x2 → 1픽셀 → 가로 2 → 세로 2). 빛 덩어리가 살아 있는 것처럼 일렁인다.
    // 지나온 픽셀은 1픽셀 꼬리로 남아 흰 금빛 → 밝은 금 → 금 → 짙은 금(체커)으로 식으며 짧게 사라진다.
    // 픽셀은 월드 32PPU 격자에 찍는다(픽셀 퍼펙트). 출력은 불투명(색 x 밝기).
    // C#(LumiCompanion)이 매 프레임 넘기는 값(MaterialPropertyBlock - 루미는 하나뿐이라 묶음 그리기를 따로 신경 쓰지 않는다):
    //   _Body = (본체 픽셀 x, y, 밝기 배율, 모양 번호 0 ~ 3), _Cells[i] = (꼬리 픽셀 x, y, 나이 0 ~ 1, 순번), _CellCount
    // 쿼드는 SpriteRenderer(1유닛 정사각 FullRect)를 본체·꼬리를 덮는 사각형으로 늘려 둔다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ColorBody ("Body", Color) = (1, 0.94, 0.66, 1)
        _ColorWhite ("Trail White", Color) = (1, 0.98, 0.9, 1)
        _ColorLight ("Trail Light", Color) = (1, 0.9, 0.62, 1)
        _ColorMid ("Trail Mid", Color) = (1, 0.72, 0.36, 1)
        _ColorDark ("Trail Dark", Color) = (0.9, 0.45, 0.25, 1)
        _BodyGlow ("Body Glow (2x2일 때 HDR 배율)", Float) = 3.6
        _BodyGlowSingle ("Body Glow (1픽셀일 때 HDR 배율)", Float) = 5.0
        _TrailGlow ("Trail Head Glow (HDR)", Float) = 1.5
        _Ppu ("Pixels Per Unit", Float) = 32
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

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        #define MAX_CELLS 24

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            half4 _ColorBody;
            half4 _ColorWhite;
            half4 _ColorLight;
            half4 _ColorMid;
            half4 _ColorDark;
            float _BodyGlow;
            float _BodyGlowSingle;
            float _TrailGlow;
            float _Ppu;
        CBUFFER_END

        // 렌더러별 값(MaterialPropertyBlock)
        float4 _Body;
        float4 _Cells[MAX_CELLS];
        float _CellCount;

        #include "../Include/NGPlusPixelFx.hlsl"

        // 본체 모양: 기준 픽셀(0, 0)에서 d만큼 떨어진 픽셀이 켜지는가.
        bool BodyPixel(float2 _d, float _shape)
        {
            if (_shape < 0.5) return _d.x >= 0.0 && _d.x <= 1.0 && _d.y >= 0.0 && _d.y <= 1.0; // 2x2
            if (_shape < 1.5) return _d.x == 0.0 && _d.y == 0.0;                               // 1픽셀
            if (_shape < 2.5) return _d.y == 0.0 && _d.x >= 0.0 && _d.x <= 1.0;                 // 가로 2
            return _d.x == 0.0 && _d.y >= 0.0 && _d.y <= 1.0;                                    // 세로 2
        }

        half4 frag(NGPlusVaryings input) : SV_Target
        {
            float2 pix = floor(input.worldPos * _Ppu);

            // 본체
            float2 d = pix - _Body.xy;
            if (BodyPixel(d, _Body.w))
            {
                float glow = (_Body.w > 0.5 && _Body.w < 1.5 ? _BodyGlowSingle : _BodyGlow) * _Body.z;
                return half4((half3)(_ColorBody.rgb * glow), 1.0h);
            }

            // 꼬리: 새 픽셀일수록 앞(순번 0). 같은 픽셀이 여러 번 들어 있으면 가장 새 것을 쓴다.
            int count = (int)_CellCount;
            bool bChecker = NGPlusChecker(pix);
            [loop] for (int i = 0; i < count; i++)
            {
                float4 c = _Cells[i];
                if (c.x != pix.x || c.y != pix.y) continue;
                float age = c.z;
                float k = c.w;
                if (age > 0.75 && !bChecker) discard;
                half3 col;
                float glow = 1.0;
                if (k < 2.0 && age < 0.35) { col = _ColorWhite.rgb; glow = _TrailGlow; }
                else if (k < 5.0 && age < 0.55) { col = _ColorLight.rgb; glow = 1.15; }
                else if (k < 9.0 && age < 0.75) col = _ColorMid.rgb;
                else col = _ColorDark.rgb;
                return half4((half3)(col * glow), 1.0h);
            }

            discard;
            return half4(0.0h, 0.0h, 0.0h, 0.0h);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusLumiFirefly2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusLumiFireflyForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex NGPlusVert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
