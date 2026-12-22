Shader "Custom/VFX/NGPlusTeleportGhost"
{
    // [새 게임+ 전용] 텔레포트하는 몸 실루엣. 가로로 접히거나(출발) 접힌 데서 펴진다(도착). 다 접힌 뒤의 빛줄은 VFX_NGPlusTeleport가 그린다.
    // 렌더러 알파는 투명도가 아니라 남은 시간(1 = 시작, 0 = 끝)으로 읽는다. 모양은 월드 픽셀(1/32) 격자에 맞춰 뽑아 접히는 중에도 도트가 뭉개지지 않는다.
    // 스프라이트 색 읽기·좌우 반전은 대시 잔상 셰이더(SpriteGhost)와 같은 방식이다.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _BaseTint ("몸 색", Color) = (0.886, 1, 0.855, 1)
        _LineGlow ("빛줄 밝기(블룸)", Float) = 1.8
        _Stretch ("접히며 길어지는 비율", Float) = 0.3
        [HideInInspector] _Body ("발 자리(xy)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Timing ("x 0 접기 1 펴기, y 시작 z 끝(0~1)", Vector) = (0, 0, 1, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "CanUseSpriteAtlas" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseTint;
            float _LineGlow;
            float _Stretch;
            float4 _Body;
            float4 _Timing;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionHCS : SV_POSITION;
            float4 color : COLOR;
            float2 uv : TEXCOORD0;
            float2 pixel : TEXCOORD1;   // 발 자리 기준 월드 픽셀
            float width : TEXCOORD2;    // 몸 폭(0 다 접힘 ~ 1 원래)
        };

        Varyings vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            SetUpSpriteInstanceProperties();
            input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

            Varyings output = (Varyings)0;
            output.color = input.color * unity_SpriteColor;
            float3 positionWS = TransformObjectToWorld(input.positionOS);

            float time = 1.0 - output.color.a;
            float ratio = smoothstep(_Timing.y, _Timing.z, time);
            float width = (_Timing.x < 0.5) ? 1.0 - ratio : ratio;
            float scale = max(width, 0.05);
            positionWS.x = _Body.x + (positionWS.x - _Body.x) * scale;
            positionWS.y = _Body.y + (positionWS.y - _Body.y) * (1.0 + _Stretch * (1.0 - width));
            output.pixel = (positionWS.xy - _Body.xy) * 32.0;
            output.width = width;
            output.positionHCS = TransformWorldToHClip(positionWS);
            output.uv = input.uv;
            return output;
        }

        half4 frag(Varyings input) : SV_Target
        {
            // 화면 픽셀마다가 아니라 월드 픽셀 한 칸의 가운데에서 그림을 읽는다.
            float2 cell = floor(input.pixel + _Body.xy * 32.0) + 0.5 - _Body.xy * 32.0;
            float2 toCenter = cell - input.pixel;
            float2 uv = input.uv + ddx(input.uv) * (toCenter.x / ddx(input.pixel.x)) + ddy(input.uv) * (toCenter.y / ddy(input.pixel.y));
            half4 tex = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0);
            clip(tex.a - 0.5);

            // 거의 다 접힌 동안은 빛줄만 보인다.
            clip(input.width - 0.12);

            // 좁아질수록 희게 달아오른다.
            half heat = 1.0 - (half)input.width;
            half3 color = lerp(_BaseTint.rgb, (half3)_LineGlow, heat * heat);
            return half4(color, 1.0);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusTeleportGhostPass"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusTeleportGhostForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
