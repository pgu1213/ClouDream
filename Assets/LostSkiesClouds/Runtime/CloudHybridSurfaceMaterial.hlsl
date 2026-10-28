#ifndef CLOUD_HYBRID_SURFACE_MATERIAL_INCLUDED
#define CLOUD_HYBRID_SURFACE_MATERIAL_INCLUDED

// 태양·밀도·바람의 현재 월드 좌표에서 차폐만 평가합니다. 카메라나 팔레트 색을 캐싱하지 않습니다.
float HybridOpticalDepth(float3 position)
{
    float opticalDepth = 0;
    int count = HybridShadowCount();
    float characteristic = HybridReadField(position).y;
    [loop]
    for (int i = 0; i < count; i++)
    {
        float segment;
        float distance = HybridShadowDistance(i, count, characteristic, 140, segment);
        opticalDepth += HybridDensity(position + _HybridLightDirection.xyz * distance)
            * segment * 0.009 * _HybridEnvironment.w;
    }

    return opticalDepth;
}

// 두께는 형태의 점유율만 사용합니다. 현재 날씨 밀도는 최종 투과율에서 한 번만 곱합니다.
float HybridMaterialShapeDensity(float3 position)
{
    float4 sample = HybridReadField(position);
    if (sample.w <= 0)
    {
        return 0;
    }
    float edge = clamp(_StyleShape.x * sample.y, 6, 70);
    float scalar = sample.x + HybridDisplacement(position, sample);
    if (_HybridObject.x < 0.5)
    {
        scalar = max(scalar, _OceanBounds.x - position.y);
    }
    return smoothstep(edge, -edge, scalar);
}

// 추가 4표본은 정점 또는 저해상도 월드 캐시에서 공유합니다. 반경과 하늘 가림은 시선과 무관합니다.
float3 HybridSurfaceMaterial(float3 position, float3 normal)
{
    float radius = clamp(HybridReadField(position).y * 0.12, 32, 220);
    float nearDensity = HybridMaterialShapeDensity(position - normal * radius * 0.4);
    float deepDensity = HybridMaterialShapeDensity(position - normal * radius * 1.4);
    float sky = 1 - (HybridMaterialShapeDensity(position + float3(0, radius, 0))
        + HybridMaterialShapeDensity(position + float3(0, radius * 3, 0))) * 0.5;
    float thickness = radius * (nearDensity * 0.7 + deepDensity * 1.3);
    return float3(thickness, saturate(sky), saturate(deepDensity - nearDensity));
}

// 색을 포함하지 않는 월드 자료입니다. x 광학 깊이, y 유효 두께, z 하늘 가시성, w 안쪽 밀도 변화입니다.
Texture3D<float4> _HybridMaterialCache;
float _HybridMaterialReady;
Texture3D<float4> _HybridOceanParentMaterial;
float _HybridOceanParentMaterialReady;

// 캐시 격자는 메시 삼각형의 배치와 독립적이며 현재 픽셀에서 삼선형 복원합니다.
float4 HybridReadMaterial(float3 position)
{
    float3 relative = (position - HybridRegionMinimum()) / HybridRegionSize();
    float4 value = _HybridMaterialCache.SampleLevel(sampler_linear_clamp, saturate(relative), 0);
    if (_HybridObject.x < 0.5 && _HybridOceanTransition.x > 0.5 && _HybridOceanParentMaterialReady > 0.5)
    {
        float4 parent = _HybridOceanParentMaterial.SampleLevel(sampler_linear_clamp, saturate(relative), 0);
        value = lerp(parent, value, _HybridOceanTransition.z);
    }
    return value;
}

#endif
