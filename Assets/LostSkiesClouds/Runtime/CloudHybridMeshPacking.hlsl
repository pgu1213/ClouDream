#ifndef CLOUD_HYBRID_MESH_PACKING_INCLUDED
#define CLOUD_HYBRID_MESH_PACKING_INCLUDED

// Raw 버퍼 계약: 기존 정점은 위치/법선 float3의 24B, 압축 정점은 UNorm16 XYZ + oct16 법선의 12B입니다.
// 삼각형당 72/36B입니다. 절대 좌표를 양자화하지 않고 같은 셀 도메인에서 복원합니다.
int _HybridMeshEncoding;

// 축의 0 부호도 결정적으로 처리해 octahedral 접힘의 불연속을 막습니다.
float2 HybridSignNotZero(float2 value)
{
    float2 result = 1;
    if (value.x < 0)
    {
        result.x = -1;
    }
    if (value.y < 0)
    {
        result.y = -1;
    }
    return result;
}

// 구면 방향을 두 개의 16비트 성분으로 저장합니다. 밀도·색·시간대는 저장하지 않습니다.
uint HybridPackNormal(float3 normal)
{
    normal /= max(0.000001, abs(normal.x) + abs(normal.y) + abs(normal.z));
    float2 projected = normal.xy;
    if (normal.z < 0)
    {
        projected = (1 - abs(projected.yx)) * HybridSignNotZero(projected);
    }
    uint2 packed = (uint2)round(saturate(projected * 0.5 + 0.5) * 65535);
    return packed.x | (packed.y << 16);
}

// 양자화 후에도 항상 유한한 단위 법선을 복원합니다.
float3 HybridUnpackNormal(uint packed)
{
    float2 projected = float2(packed & 65535u, packed >> 16) / 65535.0 * 2 - 1;
    float3 normal = float3(projected, 1 - abs(projected.x) - abs(projected.y));
    if (normal.z < 0)
    {
        normal.xy = (1 - abs(normal.yx)) * HybridSignNotZero(normal.xy);
    }
    return normalize(normal);
}

// 형식 전환은 셀 재생성으로 처리합니다. 같은 버퍼를 다른 stride로 해석하지 않습니다.
uint HybridVertexAddress(uint vertex)
{
    if (_HybridMeshEncoding != 0)
    {
        return vertex * 12u;
    }
    return vertex * 24u;
}

// 생성·검증·그리기가 같은 좌표/방향 인코더를 공유합니다.
uint3 HybridPackMeshVertex(float3 position, float3 normal)
{
    float3 relative = (position - HybridRegionMinimum()) / HybridRegionSize();
    uint3 quantized = (uint3)round(saturate(relative) * 65535);
    return uint3(quantized.x | (quantized.y << 16), quantized.z, HybridPackNormal(normal));
}

// 절대 좌표와 법선을 복원하며 y 상위 16비트는 예약 상태로 남깁니다.
void HybridUnpackMeshVertex(uint3 packed, out float3 position, out float3 normal)
{
    float3 relative = float3(packed.x & 65535u, packed.x >> 16, packed.y & 65535u) / 65535.0;
    position = HybridRegionMinimum() + relative * HybridRegionSize();
    normal = HybridUnpackNormal(packed.z);
}

#endif
