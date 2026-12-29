Shader "Custom/VFX/NGPlusBlackHole"
{
    Properties
    {
        _Center ("Center XY, Half Width, Jitter Distance (px)", Vector) = (0, 0, 20, 3)
        _CyanMagentaOffset ("Cyan XY, Magenta ZW (px)", Vector) = (0, 0, 0, 0)
        _YellowOffset ("Yellow XY (px)", Vector) = (0, 0, 0, 0)
        _Ground ("Ground XY, Radius (px)", Vector) = (0, 0, 16, 0)
        _Squash ("Squash Axis XY, Amount", Vector) = (1, 0, 0, 0)
        _Flow ("Flow Age, Opacity", Vector) = (0, 0, 0, 0)
        _Effect ("Ripple Progress", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend One OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off

        Stencil
        {
            Ref 64
            ReadMask 64
            WriteMask 0
            Comp NotEqual
        }

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_CameraSortingLayerTexture);
            SAMPLER(sampler_CameraSortingLayerTexture);

            CBUFFER_START(UnityPerMaterial)
                float4 _Center;
                float4 _CyanMagentaOffset;
                float4 _YellowOffset;
                float4 _Ground;
                float4 _Squash;
                float4 _Flow;
                float4 _Effect;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 seed : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 pixel : TEXCOORD0;
                nointerpolation float kind : TEXCOORD1;
                nointerpolation float opacity : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float kind = input.positionOS.z;
                float2 center = _Center.xy;
                float extent = ceil(_Center.z * 1.45 + _Center.w) + 6.0;
                output.kind = kind;
                output.opacity = 1.0;

                if (kind == 1.0)
                {
                    center = _Ground.xy;
                    extent = ceil(_Ground.z + _Center.w) + 1.0;
                }
                else if (kind == 2.0)
                {
                    const float travelTime = 0.28;
                    float cycle = _Flow.x / travelTime + input.seed.x;
                    float travel = frac(cycle);
                    float angle = (input.seed.y + floor(cycle) * 0.381966) * TWO_PI;
                    float radius = _Ground.z * lerp(0.44, 0.98, input.seed.z);
                    float2 origin = _Ground.xy + radius * float2(cos(angle), sin(angle) * 0.5);
                    origin.y += lerp(5.0, 22.0, input.seed.w);

                    float2 path = _Center.xy - origin;
                    float pathLength = length(path);
                    float2 direction = pathLength > 0.001 ? path / pathLength : float2(1.0, 0.0);
                    float2 across = float2(-direction.y, direction.x);
                    float progress = travel * travel;
                    float previous = max(0.0, travel - 0.024 / travelTime);
                    float trailLength = min(11.0, pathLength * (progress - previous * previous));
                    float2 head = floor(origin + path * progress) + 0.5;
                    float2 local = input.positionOS.xy;
                    float along = lerp(-trailLength - 0.8, 0.9, local.x * 0.5 + 0.5);
                    float2 particlePosition = head + direction * along + across * local.y * lerp(0.9, 1.35, input.seed.w);

                    output.pixel = local;
                    output.opacity = _Flow.y * smoothstep(0.0, 0.13, travel) * (1.0 - smoothstep(0.86, 1.0, travel));
                    output.positionHCS = TransformWorldToHClip(float3(particlePosition / 32.0, 0.0));
                    return output;
                }
                else if (kind == 3.0)
                {
                    if (_Effect.y < 0.5) extent = _Center.z + 9.0;
                }

                output.pixel = input.positionOS.xy * extent;
                output.positionHCS = TransformWorldToHClip(float3((center + output.pixel) / 32.0, 0.0));
                return output;
            }

            float HexDistance(float2 pixel, float2 offset)
            {
                float2 local = pixel - offset;
                float2 parallel = dot(local, _Squash.xy) * _Squash.xy;
                float2 p = abs(parallel / (1.0 + _Squash.z) + (local - parallel) * (1.0 + _Squash.z));
                return max(p.x - _Center.z, (p.y + p.x * 0.5 - _Center.z * 1.0625) * 0.894427);
            }

            float3 HexDistances(float2 pixel)
            {
                return float3(HexDistance(pixel, _CyanMagentaOffset.xy),
                    HexDistance(pixel, _CyanMagentaOffset.zw), HexDistance(pixel, _YellowOffset.xy));
            }

            float DiamondCoverage(float2 pixel, float2 offset)
            {
                float2 p = abs(pixel - round(offset * float2(1.0, 0.5)));
                return step(p.x + 2.0 * p.y, _Ground.z);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                if (input.kind == 2.0)
                {
                    float head = saturate(input.pixel.x * 0.5 + 0.5);
                    float tail = pow(head, 1.45);
                    float width = 1.0 - smoothstep(lerp(0.25, 0.7, head), 1.0, abs(input.pixel.y));
                    float alpha = input.opacity * 0.76 * tail * width;
                    return float4(float3(0.84, 0.95, 1.06) * alpha, alpha);
                }

                if (input.kind == 3.0)
                {
                    float distance = length(input.pixel);
                    float amplitude;
                    float alpha;
                    if (_Effect.y > 0.5)
                    {
                        float3 edges = HexDistances(input.pixel);
                        float edge = min(edges.x, min(edges.y, edges.z));
                        float band = 1.0 - smoothstep(0.0, 5.0, abs(edge));
                        float wave = sin(0.43 * input.pixel.x + 0.31 * input.pixel.y - _Effect.x * 18.0);
                        amplitude = wave * band * 1.8;
                        alpha = band * 0.7;
                    }
                    else
                    {
                        float ring = 1.0 - smoothstep(0.0, 8.0, abs(distance - _Center.z));
                        alpha = ring * (1.0 - _Effect.x);
                        amplitude = alpha * 2.3;
                    }
                    clip(alpha - 0.022);
                    float2 shift = input.pixel / max(distance, 1.0) * amplitude;
                    float4 shifted = ComputeScreenPos(TransformWorldToHClip(float3((_Center.xy + input.pixel + shift) / 32.0, 0.0)));
                    float2 uv = shifted.xy / shifted.w;
                    float3 background = SAMPLE_TEXTURE2D(_CameraSortingLayerTexture, sampler_CameraSortingLayerTexture, saturate(uv)).rgb;
                    return float4(background * alpha, alpha);
                }

                float2 pixel = floor(input.pixel + 0.003) + 0.5;
                if (input.kind == 1.0)
                {
                    float coverage = max(DiamondCoverage(pixel, _CyanMagentaOffset.xy),
                        max(DiamondCoverage(pixel, _CyanMagentaOffset.zw), DiamondCoverage(pixel, _YellowOffset.xy)));
                    clip(coverage - 0.5);
                    return float4(0.0, 0.0, 0.0, 0.27);
                }

                float3 edges = HexDistances(pixel);
                float3 coverage = step(edges, 0.0);
                float count = coverage.x + coverage.y + coverage.z;
                if (count == 3.0) return float4(0.0, 0.0, 0.0, 1.0);
                if (count == 2.0) return float4(1.28, 1.28, 1.28, 0.9);

                // 두 번째로 가까운 경계까지의 거리로 겹친 흰 띠의 번짐을 그린다.
                float overlapDistance = max(min(edges.x, edges.y), min(max(edges.x, edges.y), edges.z));
                float halo = 0.18 * (1.0 - smoothstep(0.0, 1.9, overlapDistance));
                clip(count + halo - 0.005);
                float3 cmy = 0.5 * float3(coverage.y + coverage.z, coverage.x + coverage.z, coverage.x + coverage.y);
                return float4(cmy + halo, count * 0.5 + halo * 0.45);

            }
            ENDHLSL
        }
    }
}
