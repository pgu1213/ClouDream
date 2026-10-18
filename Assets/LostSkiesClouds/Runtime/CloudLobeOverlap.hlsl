#ifndef CLOUD_LOBE_OVERLAP_INCLUDED
#define CLOUD_LOBE_OVERLAP_INCLUDED

static const uint LobeNoObject = 0xffffffff;

// 두 캐시 조명의 기여율은 밀도에 연속적으로 비례합니다. 밀도 union/소멸 계수는 변경하지 않습니다.
float3 LobeBlendLighting(float3 first, float3 second, float2 densities)
{
    return (first * densities.x + second * densities.y) / max(0.0001, densities.x + densities.y);
}

// 타일 순서와 무관한 절대 셀 키로 동률을 결정합니다. 버퍼 인덱스는 카메라마다 달라질 수 있습니다.
bool LobeKeyPrecedes(uint first, uint second)
{
    if (second == LobeNoObject)
    {
        return true;
    }
    float3 a = _LobeObjects[first].cell.xyz;
    float3 b = _LobeObjects[second].cell.xyz;
    if (a.x != b.x)
    {
        return a.x < b.x;
    }
    if (a.y != b.y)
    {
        return a.y < b.y;
    }
    return a.z < b.z;
}

// 가장 진한 두 셀만 유지합니다. 순위 교환은 조명 소유권의 단일 교체가 아니라 대칭적인 가중치 교환입니다.
void LobeAddLightingCandidate(uint objectIndex, float density, inout uint2 objects, inout float2 densities)
{
    if (density <= 0.0001)
    {
        return;
    }
    if (density > densities.x || (density == densities.x && LobeKeyPrecedes(objectIndex, objects.x)))
    {
        objects.y = objects.x;
        densities.y = densities.x;
        objects.x = objectIndex;
        densities.x = density;
    }
    else if (density > densities.y || (density == densities.y && LobeKeyPrecedes(objectIndex, objects.y)))
    {
        objects.y = objectIndex;
        densities.y = density;
    }
}

// 같은 셀의 거시 자기 차폐를 준비된 형태에서 계산합니다. 이 함수는 GPU 연속성 진단에서도 재사용합니다.
float3 LobeSelfShade(float3 position, uint objectIndex, float3 ray, bool inside)
{
    float depth = 0;
    float characteristic = LobePreparedField(position, objectIndex).y;
    int count = HybridShadowCount();
    [loop]
    for (int index = 0; index < count; index++)
    {
        float segment;
        float distance = HybridShadowDistance(index, count, characteristic, 160, segment);
        depth += LobePreparedDensity(position + _HybridLightDirection.xyz * distance, objectIndex)
            * segment * 0.009 * _HybridEnvironment.w;
    }
    float3 normal = LobeVolumeLightingNormal(position, objectIndex, ray, inside);
    return HybridIncidentLight(depth, saturate(1 - depth * 0.08), dot(ray, _HybridLightDirection.xyz), normal, position);
}

// 순위가 바뀌어도 두 이전 셀의 조명을 ID로 재사용합니다. 새 셀 또는 재진입만 광원 조회를 수행합니다.
float3 LobeCachedShade(float3 position, uint objectIndex, float3 ray, bool inside,
    uint2 cachedObjects, float3 cachedFirst, float3 cachedSecond)
{
    if (objectIndex == LobeNoObject)
    {
        return 0;
    }
    if (objectIndex == cachedObjects.x)
    {
        return cachedFirst;
    }
    if (objectIndex == cachedObjects.y)
    {
        return cachedSecond;
    }
    return LobeSelfShade(position, objectIndex, ray, inside);
}

#endif
