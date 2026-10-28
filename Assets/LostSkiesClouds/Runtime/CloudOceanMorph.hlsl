#ifndef CLOUD_OCEAN_MORPH_INCLUDED
#define CLOUD_OCEAN_MORPH_INCLUDED

// 부모 격자의 바람 전 높이/법선입니다. 같은 타일의 실제 삼각형을 복원하며 화면 이력을 사용하지 않습니다.
Texture2D<float4> _HybridOceanParentHeights;
float _HybridOceanGridCoordinates;

// 운해 XZ는 정규 격자이므로 압축 위치의 반올림을 복원합니다. LOD마다 경계 앵커가 조금씩 비켜나는 것을 막습니다.
float3 HybridOceanRestoreGridPosition(float3 position)
{
    if (_HybridObject.x < 0.5 && _HybridOceanGridCoordinates > 0.5)
    {
        float2 relative = (position.xz - _HybridGridMin.xz) / _HybridGridSize.xz;
        position.xz = _HybridGridMin.xz + round(relative * _HybridObject.w) / _HybridObject.w * _HybridGridSize.xz;
    }
    return position;
}

// 부모와 자식의 공통 정점을 같은 정규 격자 좌표에 놓습니다. 높이와 법선의 압축 계약은 유지합니다.
float2 HybridOceanParentRelative(int2 gridPoint)
{
    return float2(gridPoint) / _HybridOceanTransition.y;
}

// 부모 정점의 현재 변위를 평가합니다. 생성 때의 바람이나 시간대로 굳히지 않습니다.
float3 HybridOceanParentPosition(int2 gridPoint)
{
    // codec 결과 자체를 공유해 다른 커널의 fast-math가 반 양자화 경계에서 높이를 다르게 반올림하지 않게 합니다.
    float height = _HybridOceanParentHeights.Load(int3(gridPoint, 0)).y;
    float2 xz = _HybridGridMin.xz + HybridOceanParentRelative(gridPoint) * _HybridGridSize.xz;
    float3 position = float3(xz.x, height, xz.y);
    position.y -= HybridDisplacement(position, HybridReadOceanParentField(position));
    return position;
}

// 두 16비트 정수는 float32에 정확히 저장됩니다. RGBAFloat의 NaN 비트 보존에 의존하지 않습니다.
float3 HybridOceanParentNormal(int2 gridPoint)
{
    uint2 encoded = (uint2)round(_HybridOceanParentHeights.Load(int3(gridPoint, 0)).zw);
    return HybridUnpackNormal(encoded.x | (encoded.y << 16));
}

// 공통 16분할 앵커의 높이는 이미 생성했습니다. 매 정점에서 12회 높이 탐색을 반복하지 않습니다.
float HybridOceanBoundaryAnchorHeight(int2 gridPoint)
{
    float2 xz = _HybridGridMin.xz + float2(gridPoint) / _HybridOceanTransition.y * _HybridGridSize.xz;
    float height = _HybridOceanParentHeights.Load(int3(gridPoint, 0)).x;
    float3 position = float3(xz.x, height, xz.y);
    return height - HybridDisplacement(position, HybridBaseField(position));
}

// 타일 외곽은 기존 공통 16분할 앵커를 그대로 사용합니다. 경계에서 부모와 자식이 벌어지지 않습니다.
float3 HybridOceanParentBoundaryPosition(int2 gridPoint)
{
    int grid = (int)_HybridOceanTransition.y;
    if (gridPoint.x == 0 || gridPoint.y == 0 || gridPoint.x == grid || gridPoint.y == grid)
    {
        float2 xz = _HybridGridMin.xz + HybridOceanParentRelative(gridPoint) * _HybridGridSize.xz;
        int axis = 0;
        if (gridPoint.x == 0 || gridPoint.x == grid)
        {
            axis = 1;
        }
        float step = _HybridGridSize.x / 16;
        float lower = floor(xz[axis] / step) * step;
        int lowerPoint = clamp((int)round((lower - _HybridGridMin.xz[axis]) / step), 0, 16);
        int2 first = gridPoint;
        first[axis] = lowerPoint * (grid / 16);
        int2 second = first;
        second[axis] = min(grid, second[axis] + grid / 16);
        float height = lerp(HybridOceanBoundaryAnchorHeight(first), HybridOceanBoundaryAnchorHeight(second),
            saturate((xz[axis] - lower) / step));
        return float3(xz.x, height, xz.y);
    }
    return HybridOceanParentPosition(gridPoint);
}

// 부모의 b-c 대각선과 같은 삼각형에서 높이/법선을 보간합니다. 정규화는 픽셀 단계에서 한 번 수행합니다.
void HybridOceanParentSurface(float2 position, out float height, out float3 normal)
{
    float grid = _HybridOceanTransition.y;
    float2 relative = saturate((position - _HybridGridMin.xz) / _HybridGridSize.xz);
    int2 cell = clamp((int2)floor(relative * grid + 0.001), 0, (int)grid - 1);
    // 절대 좌표를 복원한 부모 정점에서 계산합니다. 먼 음수 좌표의 float 반올림도 실제 메시와 맞춥니다.
    float2 first = _HybridGridMin.xz + HybridOceanParentRelative(cell) * _HybridGridSize.xz;
    float2 last = _HybridGridMin.xz + HybridOceanParentRelative(cell + 1) * _HybridGridSize.xz;
    float2 fraction = saturate((position - first) / max(0.000001, last - first));
    int2 a = cell;
    int2 b = cell + int2(1, 0);
    int2 c = cell + int2(0, 1);
    float3 weights = float3(1 - fraction.x - fraction.y, fraction.x, fraction.y);
    if (fraction.x + fraction.y > 1)
    {
        a = cell + 1;
        b = cell + int2(0, 1);
        c = cell + int2(1, 0);
        weights = float3(fraction.x + fraction.y - 1, 1 - fraction.x, 1 - fraction.y);
    }
    height = HybridOceanParentBoundaryPosition(a).y * weights.x
        + HybridOceanParentBoundaryPosition(b).y * weights.y
        + HybridOceanParentBoundaryPosition(c).y * weights.z;
    normal = HybridOceanParentNormal(a) * weights.x
        + HybridOceanParentNormal(b) * weights.y
        + HybridOceanParentNormal(c) * weights.z;
}

#endif
