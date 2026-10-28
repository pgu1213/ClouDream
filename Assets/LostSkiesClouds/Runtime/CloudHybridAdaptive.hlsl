#ifndef CLOUD_HYBRID_ADAPTIVE_INCLUDED
#define CLOUD_HYBRID_ADAPTIVE_INCLUDED

// 생성 시작 카메라를 고정합니다. 한 메시의 여러 생성 프레임이 서로 다른 분할 결정을 내리지 않습니다.
float4 _AdaptiveCamera;
float4 _AdaptiveForward; // xyz forward, w full-resolution pixel focal length
float4 _AdaptiveSettings; // x error pixels, y work start, z triangles per job
int _HybridAdaptiveEnabled;
int _HybridAdaptiveLevels;

// SDF 보폭 대신 부호 구간을 구성할 방향만 얻습니다. 원식의 4표본이며 화면과 무관합니다.
float3 AdaptiveFieldNormal(float3 position)
{
    float epsilon = 12;
    return HybridTetrahedralNormal(float4(
        HybridBaseField(position + float3(1,-1,-1) * epsilon).x,
        HybridBaseField(position + float3(-1,-1,1) * epsilon).x,
        HybridBaseField(position + float3(-1,1,-1) * epsilon).x,
        HybridBaseField(position + float3(1,1,1) * epsilon).x));
}

// 동일 모서리의 방향을 정규화합니다. 압축 위치와 법선이 공유 모서리의 값 ID 역할을 합니다.
void AdaptiveCanonicalEdge(inout float3 a, inout float3 b, inout float3 na, inout float3 nb)
{
    if (a.x > b.x || (a.x == b.x && a.y > b.y) || (a.x == b.x && a.y == b.y && a.z > b.z))
    {
        float3 swap = a;
        a = b;
        b = swap;
        swap = na;
        na = nb;
        nb = swap;
    }
}

// 3차 PN 모서리의 중점만 후보로 사용합니다. field 부호 구간을 못 찾으면 평면 중점으로 돌아갑니다.
float3 AdaptiveEdgePoint(float3 a, float3 b, float3 na, float3 nb, out float3 normal)
{
    AdaptiveCanonicalEdge(a, b, na, nb);
    float3 midpoint = (a + b) * 0.5;
    normal = normalize(na + nb + float3(0, 0.000001, 0));
    float3 candidate = midpoint - (dot(b-a,na)*na + dot(a-b,nb)*nb) * 0.125;
    float extent = max(4, length(b-a) * 0.45);
    float3 low = candidate - normal * extent;
    float3 high = candidate + normal * extent;
    float fl = HybridBaseField(low).x;
    float fh = HybridBaseField(high).x;
    if ((fl <= 0) == (fh <= 0))
    {
        return midpoint;
    }
    float3 best = midpoint;
    float residual = abs(HybridBaseField(midpoint).x);
    [loop]
    for (int iteration = 0; iteration < 5; iteration++)
    {
        float ratio = 0.5;
        if (abs(fl - fh) > 0.000001)
        {
            ratio = clamp(fl / (fl - fh), 0.05, 0.95);
        }
        float3 probe = lerp(low, high, ratio);
        float value = HybridBaseField(probe).x;
        if (abs(value) < residual)
        {
            best = probe;
            residual = abs(value);
        }
        if ((fl <= 0) == (value <= 0))
        {
            low = probe;
            fl = value;
        }
        else
        {
            high = probe;
            fh = value;
        }
    }
    // 보정은 국소 범위 안에 머물며 공유 모서리 결과를 같은 압축 위치로 정규화합니다.
    // 새 정점도 부모 모서리의 보간 방향으로 변위합니다. 작은 면에서 독립적인 법선이 변위를 접지 않게 합니다.
    if (length(best - midpoint) > length(b - a) * 0.25)
    {
        return midpoint;
    }
    if (_HybridMeshEncoding != 0)
    {
        HybridUnpackMeshVertex(HybridPackMeshVertex(best, normal), best, normal);
    }
    return best;
}

// full-resolution 픽셀 오차 근사입니다. 필드 값을 거리로 사용하지 않고 두 실제 위치를 투영합니다.
float AdaptivePixelDifference(float3 first, float3 second)
{
    float3 ray = normalize(first - _AdaptiveCamera.xyz);
    float depth = max(100, dot(first - _AdaptiveCamera.xyz, _AdaptiveForward.xyz));
    return length(cross(ray, second - first)) * _AdaptiveForward.w / depth;
}

// 생성 시 바람 위상에서 최종 변위 위치도 비교합니다. 이후 모든 바람에서의 오차 상한은 아닙니다.
float AdaptiveEdgeError(float3 a, float3 b, float3 na, float3 nb, float3 midpoint, float3 normal)
{
    float3 linearPoint = (a + b) * 0.5;
    if (_HybridDeformation.x < 0.5)
    {
        float3 da = a - na * HybridDisplacement(a, HybridBaseField(a));
        float3 db = b - nb * HybridDisplacement(b, HybridBaseField(b));
        float3 dm = midpoint - normal * HybridDisplacement(midpoint, HybridBaseField(midpoint));
        return max(AdaptivePixelDifference(linearPoint, midpoint), AdaptivePixelDifference((da + db) * 0.5, dm));
    }
    float3 da = HybridDeformVertex(a, na);
    float3 db = HybridDeformVertex(b, nb);
    float3 dm = HybridDeformVertex(midpoint, normal);
    return max(AdaptivePixelDifference(linearPoint, midpoint), AdaptivePixelDifference((da+db)*0.5, dm));
}

// 2차 후보는 전방 접선 면과 같은 필드의 비가림 후보로 좁힙니다. 실제 깊이 검사와 같은 보장은 아닙니다.
bool AdaptiveVisibleCandidate(float3 position, float3 normal, float extent)
{
    float3 actual = HybridDeformVertex(position, normal);
    float3 delta = actual - _AdaptiveCamera.xyz;
    float3 ray = normalize(delta);
    if (dot(delta, _AdaptiveForward.xyz) <= 100 || dot(normal, ray) > 0.25)
    {
        return false;
    }
    float step = max(32, extent);
    if (HybridCorrectionScalar(actual - ray * step) < -8
        && HybridCorrectionScalar(actual - ray * step * 2) < -8)
    {
        return false;
    }
    return true;
}

#endif
