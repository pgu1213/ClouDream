Shader "Hidden/ClouDream/PainterlyVolume"
{
    HLSLINCLUDE
    #pragma target 5.0
    #pragma use_dxc dx12
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
    #include "CloudHybridRendering.hlsl"
    #include "CloudPainterlyLighting.hlsl"

    #include "CloudHybridFinalComposite.hlsl"
    #include "CloudDiagnosticRendering.hlsl"
    #include "CloudSurfaceResolve.hlsl"
    float _HybridRawVolume;

    // 새로운 이력을 사용하지 않고 현재 픽셀의 실제 밀도만 적분합니다.
    float4 EvaluateObject(Varyings input, out float firstHit)
    {
        firstHit = 1000000;
        float2 uv = input.positionCS.xy * _HybridOutputSize.zw;
        float4 surface = _HybridSurfaceLight.SampleLevel(sampler_linear_clamp, uv, 0);
        if (_HybridVolumeAllowed < 0.5)
        {
            return surface;
        }

        // 이 독립 후보는 외부 시점에서도 실제 볼륨 적분을 비교합니다.
        float weight = 1;
        if (weight <= 0)
        {
            return surface;
        }

        float cameraDensity = HybridDensity(_HybridCamera.xyz);
        if (_HybridRawVolume > 0.5 && _HybridExterior.x > 0.5 && _HybridObject.x > 0.5)
        {
            float surfaceDistance = _HybridSurfaceDepth.SampleLevel(sampler_linear_clamp, uv, 0).x;
            if (cameraDensity <= 0.02 && (surface.a >= 0.99 || surfaceDistance >= _HybridExterior.z))
            {
                firstHit = surfaceDistance;
                return surface;
            }
        }

        float3 ray = HybridRay(uv);
        float start, end;
        if (!HybridRayBounds(ray, start, end))
        {
            return surface;
        }

        end = min(end, HybridSceneDistance(uv, ray));
        if (end <= start)
        {
            return float4(0, 0, 0, 1);
        }

        int count = (int)_HybridQuality.z;
        float step = (end - start) / max(1, count);
        float transmission = 1;
        float3 light = 0;
        float previous = start;
        float previousDensity = HybridDensity(_HybridCamera.xyz + ray * start);
        bool inside = cameraDensity > 0.5;
        float3 shade = 0;
        bool shadeReady = false;
        [loop]
        for (int i = 0; i < count && transmission > 0.008; i++)
        {
            float distance = start + (i + 0.5) * step;
            float3 position = _HybridCamera.xyz + ray * distance;
            float density = HybridDensity(position);
            float length = step;
            if (density > 0.001 && previousDensity <= 0.001)
            {
                float lower = previous;
                float upper = distance;
                [unroll]
                for (int refinement = 0; refinement < 5; refinement++)
                {
                    float midpoint = (lower + upper) * 0.5;
                    if (HybridDensity(_HybridCamera.xyz + ray * midpoint) > 0.001)
                    {
                        upper = midpoint;
                    }
                    else
                    {
                        lower = midpoint;
                    }
                }

                position = _HybridCamera.xyz + ray * upper;
                length = min(step, distance + step * 0.5 - upper);
                shadeReady = false;
            }

            if (density > 0.001)
            {
                if (firstHit >= 500000)
                {
                    firstHit = dot(position - _HybridCamera.xyz, ray);
                }
                if (!shadeReady)
                {
                    float3 normal = HybridLightingNormal(position, HybridNormal(position));
                    float3 lightingPosition = position;
                    if (_HybridObject.x < 0.5 && _HybridCamera.y < _OceanBounds.x && ray.y > 0)
                    {
                        // 연속 운해의 아래에서 진입하면 임의 타일 측면 대신 같은 실제 하부 경계로 조명합니다.
                        float lowerDistance = (_OceanBounds.x - _HybridCamera.y) / ray.y;
                        lightingPosition = _HybridCamera.xyz + ray * lowerDistance;
                        normal = float3(0, -1, 0);
                    }

                    if (_HybridRawVolume > 0.5 && _HybridExterior.x > 0.5 && _HybridObject.x > 0.5)
                    {
                        shade = HybridShadeWithInteriorWeight(lightingPosition, normal, ray, smoothstep(0.02, 0.5, cameraDensity));
                    }
                    else
                    {
                        shade = HybridShade(lightingPosition, normal, ray, inside);
                    }
                    if (_PainterlySettings.x > 0)
                    {
                        // 독립 볼륨 후보도 표면과 같은 팔레트와 자기 차폐를 사용합니다.
                        shade = PainterlySurfaceLight(lightingPosition, normal, HybridOpticalDepth(lightingPosition));
                    }
                    shadeReady = true;
                }

                float attenuation = exp(-density * length * 0.009 * _HybridEnvironment.w);
                light += transmission * (1 - attenuation) * shade;
                transmission *= attenuation;
            }

            previous = distance;
            previousDensity = density;
        }

        // 조밀한 내부를 전환 거리에서 자르지 않습니다. 구간은 실제 몸체 출구 또는 전경 깊이까지입니다.
        if (transmission <= 0.02 && shadeReady)
        {
            // 2% 이하 잔여 에너지는 같은 입사광으로 닫아 경계 타일의 불투명 내부에 틈을 남기지 않습니다.
            light += transmission * shade;
            transmission = 0;
        }

        float4 volume = float4(light, saturate(transmission));
        if (_HybridRawVolume > 0.5)
        {
            return volume;
        }
        if (_HybridObject.x < 0.5 && surface.a > 0.999 && volume.a <= 0.02)
        {
            // 표면이 놓친 픽셀도 실제 운해 적분이 불투명하면 그 결과를 사용해 바닥 연속성을 보존합니다.
            weight = 1;
        }

        return lerp(surface, volume, weight);
    }

    // 기존 단일 해상도 경로의 출력과 blend 계약을 보존합니다.
    float4 IntegrateObject(Varyings input) : SV_Target
    {
        float firstHit;
        return EvaluateObject(input, firstHit);
    }

    struct VolumeOutput
    {
        float4 light : SV_Target0;
        float2 depth : SV_Target1;
    };

    // 적분의 첫 실제 hit와 불투명 장면 깊이를 함께 저장해 다른 표면/전경으로의 번짐을 제한합니다.
    VolumeOutput IntegrateVolume(Varyings input)
    {
        VolumeOutput output;
        float firstHit;
        output.light = EvaluateObject(input, firstHit);
        float2 uv = input.positionCS.xy * _HybridOutputSize.zw;
        output.depth = float2(firstHit, LoadCameraDepth((uint2)(uv * _ScreenSize.xy)));
        return output;
    }

    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "IntegrateAndBlend"
            ZWrite Off
            ZTest Always
            Cull Off
            // 기존 누적값 위에 한 구름을 적용합니다. 동일 구름의 두 표현은 이미 보간되어 있습니다.
            Blend One SrcAlpha, Zero SrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment IntegrateObject
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend One SrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CompositeClouds
            ENDHLSL
        }

        Pass
        {
            Name "CopySceneDepth"
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CopyHybridSceneDepth
            ENDHLSL
        }
        Pass
        {
            Name "DiagnosticNearestSurface"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend One One
            BlendOp Min
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CaptureNearestSurface
            ENDHLSL
        }
        Pass
        {
            Name "DiagnosticSurfaceWorld"
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CaptureSurfaceWorld
            ENDHLSL
        }
        Pass
        {
            Name "IndependentVolume"
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment IntegrateVolume
            ENDHLSL
        }
        Pass
        {
            Name "ResolveSurfaceAndVolume"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend One SrcAlpha, Zero SrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ResolveSurfaceAndVolume
            ENDHLSL
        }
    }
}
