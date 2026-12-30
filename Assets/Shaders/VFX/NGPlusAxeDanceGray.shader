Shader "Custom/VFX/NGPlusAxeDanceGray"
{
    // 새 게임+ 도끼군무 액티브의 흑백. NGPlusAxeDanceGrayPass가 화면 전체에 한 번에 그린다.
    // _GrayScene은 다 그린 화면, _GrayKeep은 색을 남길 것만 다시 그린 화면이다. 화면에서 남길 색을 뺀 배경만 흑백으로 바꾸고 남길 색을 도로 더한다.
    // _GrayTone: x 세기(0~1), y 밝기 배율(level), z 배경에 남길 색, w 밝은 곳 누름(shoulder). _GrayLava: rgb 용암의 색(선형), a 1이면 용암숲.
    // 물 비트(1)의 스텐실로 용암 칸을 가른다.
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off
        ZTest Always
        Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_GrayScene);
        TEXTURE2D(_GrayKeep);
        float4 _GrayTone;
        float4 _GrayLava;

        float4 vert(uint id : SV_VertexID) : SV_POSITION
        {
            return GetFullScreenTriangleVertexPosition(id);
        }

        half4 fragCopy(float4 positionCS : SV_POSITION) : SV_Target
        {
            return LOAD_TEXTURE2D(_GrayScene, positionCS.xy);
        }

        half3 Drain(float4 positionCS, bool bLava)
        {
            float3 scene = LOAD_TEXTURE2D(_GrayScene, positionCS.xy).rgb;
            float3 keep = max(LOAD_TEXTURE2D(_GrayKeep, positionCS.xy).rgb, 0);

            // 앞의 나무에 가려진 자리는 화면 색이 남길 색보다 어둡다. 그만큼 남길 색이 덜 보이는 것으로 본다
            float3 ratio = (scene + 0.004) / (keep + 0.004);
            float seen = saturate(min(ratio.r, min(ratio.g, ratio.b)));
            seen *= smoothstep(0.35, 0.6, seen);

            float3 back = max(scene - keep * seen, 0);
            float gray = dot(back, float3(0.2126, 0.7152, 0.0722));
            back /= 1 + _GrayTone.w * gray;
            gray /= 1 + _GrayTone.w * gray;
            float3 toned = lerp(gray.xxx, back, _GrayTone.z) * _GrayTone.y;
            if (bLava)
            {
                // 붉은 용암은 회색 대신 어두운 붉은색으로 낮춘다
                float weight = saturate((back.r - back.b) / max(back.r, 1e-3) * 2.5 - 1.25) * _GrayLava.a;
                toned = lerp(toned, min(back, _GrayLava.rgb), weight);
            }
            return lerp(scene, toned + keep * seen, _GrayTone.x);
        }

        half4 fragGray(float4 positionCS : SV_POSITION) : SV_Target
        {
            return half4(Drain(positionCS, false), 1);
        }

        half4 fragGrayLava(float4 positionCS : SV_POSITION) : SV_Target
        {
            return half4(Drain(positionCS, true), 1);
        }
        ENDHLSL

        Pass
        {
            Name "NGPlusAxeDanceGrayCopy"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragCopy
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusAxeDanceGrayGround"
            ColorMask RGB

            Stencil
            {
                Ref 0
                ReadMask 1
                Comp Equal
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragGray
            ENDHLSL
        }

        Pass
        {
            Name "NGPlusAxeDanceGrayWater"
            ColorMask RGB

            Stencil
            {
                Ref 1
                ReadMask 1
                Comp Equal
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragGrayLava
            ENDHLSL
        }
    }
}
