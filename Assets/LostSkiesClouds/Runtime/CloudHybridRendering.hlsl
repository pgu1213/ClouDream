#ifndef CLOUD_HYBRID_RENDERING_INCLUDED
#define CLOUD_HYBRID_RENDERING_INCLUDED

#include "CloudHybridShape.hlsl"

float4 _HybridCamera, _HybridOrigin;
float4 _HybridForward, _HybridRight, _HybridUp;
float4 _HybridOutputSize, _HybridQuality;
float4 _HybridAir;
float4 _HybridAirColor;
// x: A 외부 표면 유지, yz: 실제 표면 진입 거리. 운해는 기존 연속성 연결을 보존합니다.
float4 _HybridExterior;
// x: 정점에서 거시 광학 깊이를 공유, y: 표면 미세 법선 혼합입니다. 팔레트/rim은 현재 픽셀에서 계산합니다.
float4 _HybridSurfaceOptions;
float4 _HybridMeshDisplay;

#include "CloudHybridLighting.hlsl"
#include "CloudHybridSurfaceMaterial.hlsl"

// 거시 차폐의 평가 빈도와 팔레트·rim의 평가 빈도를 분리합니다. 출력은 방사량이며 T는 호출자가 적용합니다.
float3 HybridShadeWithDepth(float3 position, float3 normal, float3 ray, float interiorWeight, float opticalDepth)
{
    float skyVisibility = saturate(1 - opticalDepth * 0.08);
    float3 color;
    if (interiorWeight >= 1)
    {
        color = HybridIncidentLight(opticalDepth, skyVisibility, dot(ray, _HybridLightDirection.xyz), 0, position);
    }
    else
    {
        color = HybridIncidentLight(opticalDepth, skyVisibility, dot(ray, _HybridLightDirection.xyz), normal, position);
        if (interiorWeight > 0)
        {
            // 자기 차폐 조회는 공유하고 기본 조명만 보간해 내부 판정 임계값의 색 점프를 피합니다.
            float3 interior = HybridIncidentLight(opticalDepth, skyVisibility, dot(ray, _HybridLightDirection.xyz), 0, position);
            color = lerp(color, interior, interiorWeight);
        }
    }
    if (_HybridDiagnostic.x > 0.5)
    {
        return color;
    }
    float air = smoothstep(_HybridAir.x, max(_HybridAir.x + 1, _HybridAir.y),
        length(position - _HybridCamera.xyz)) * _HybridAir.z;
    return lerp(color, _HybridAirColor.rgb, saturate(air));
}

// 단순 표면 N·L 대신 두께/하늘/로브 안쪽 밀도 변화로 넓은 중간색을 만듭니다. 색·노출을 굽지 않습니다.
float3 HybridMaterialShade(float3 position, float3 normal, float3 ray, float opticalDepth, float3 material)
{
    float sky = saturate(material.y * 0.65 + (1 - opticalDepth * 0.08) * 0.35);
    float thicknessWeight = saturate(material.x / 300);
    float depth = opticalDepth * lerp(0.55, 1, thicknessWeight) * lerp(0.65, 1, material.z);
    float3 color = HybridIncidentLight(depth, sky, dot(ray, _HybridLightDirection.xyz), normal, position);
    if (_HybridDiagnostic.x > 0.5)
    {
        return color;
    }
    float air = smoothstep(_HybridAir.x, max(_HybridAir.x + 1, _HybridAir.y), length(position - _HybridCamera.xyz)) * _HybridAir.z;
    return lerp(color, _HybridAirColor.rgb, saturate(air));
}

// 볼륨과 기존 표면은 동일한 직접 차폐 평가를 유지합니다. 새 표면만 정점 공유 경로를 선택합니다.
float3 HybridShadeWithInteriorWeight(float3 position, float3 normal, float3 ray, float interiorWeight)
{
    return HybridShadeWithDepth(position, normal, ray, interiorWeight, HybridOpticalDepth(position));
}

// 기존 표면·볼륨 조명의 bool 계약은 그대로 유지합니다. 새 진입 경로만 연속 내부 가중치를 제공합니다.
float3 HybridShade(float3 position, float3 normal, float3 ray, bool inside)
{
    float weight = 0;
    if (inside)
    {
        weight = 1;
    }
    return HybridShadeWithInteriorWeight(position, normal, ray, weight);
}

// HDRP의 실제 투영을 역변환해 Game/RenderTexture의 Y 방향과 원점 보정을 동시에 맞춥니다.
float3 HybridRay(float2 uv)
{
    float3 nearPosition = ComputeWorldSpacePosition(uv, 1, UNITY_MATRIX_UNJITTERED_I_VP);
    float3 distantPosition = ComputeWorldSpacePosition(uv, 0.0001, UNITY_MATRIX_UNJITTERED_I_VP);
    return normalize(distantPosition - nearPosition);
}

// 장면 깊이는 광선 거리로 변환합니다. 먼 평면 배경은 무한한 가림 거리입니다.
float HybridSceneDistance(float2 uv, float3 ray)
{
    uint2 pixel = (uint2)(uv * _ScreenSize.xy);
    float depth = LoadCameraDepth(pixel);
    if (depth == 0)
    {
        return 1000000;
    }

    return LinearEyeDepth(depth, _ZBufferParams) / max(0.001, dot(ray, _HybridForward.xyz));
}

// 평행한 축에서도 NaN을 만들지 않는 보수적 AABB 광선 구간입니다.
bool HybridBoundsInterval(float3 ray, float3 regionMinimum, float3 regionSize, out float start, out float end)
{
    start = 0;
    end = 1000000;
    [unroll]
    for (int axis = 0; axis < 3; axis++)
    {
        float minimum = regionMinimum[axis];
        float maximum = minimum + regionSize[axis];
        float origin = _HybridCamera[axis];
        if (abs(ray[axis]) < 0.000001)
        {
            if (origin < minimum || origin > maximum)
            {
                return false;
            }
        }
        else
        {
            float first = (minimum - origin) / ray[axis];
            float second = (maximum - origin) / ray[axis];
            start = max(start, min(first, second));
            end = min(end, max(first, second));
        }
    }

    return end > start;
}

// 개별 셀 경로도 통합 볼륨과 같은 구간 교차 함수를 사용합니다.
bool HybridRayBounds(float3 ray, out float start, out float end)
{
    return HybridBoundsInterval(ray, HybridRegionMinimum(), HybridRegionSize(), start, end);
}

// 같은 큰 형태에서 카메라의 전환 가중치를 구합니다. 이 값은 구 추적용 거리로 사용하지 않습니다.
float HybridVolumeWeight()
{
    float3 minimum = HybridRegionMinimum();
    float3 closest = clamp(_HybridCamera.xyz, minimum, minimum + HybridRegionSize());
    float outside = length(_HybridCamera.xyz - closest);
    float field = max(0, HybridReadField(closest).x - _ConceptShape.z - _ConceptDetail.y);
    float distance = max(outside, field);
    if (_HybridObject.x < 0.5)
    {
        float4 ocean = HybridBaseField(_HybridCamera.xyz);
        distance = max(outside, max(0, ocean.x - _ConceptShape.z - _ConceptDetail.y));
    }

    return 1 - smoothstep(_HybridQuality.x, _HybridQuality.y, distance);
}

#endif
