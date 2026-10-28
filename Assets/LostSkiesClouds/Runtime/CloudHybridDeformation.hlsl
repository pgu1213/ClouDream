#ifndef CLOUD_HYBRID_DEFORMATION_INCLUDED
#define CLOUD_HYBRID_DEFORMATION_INCLUDED

// x: 국소 보정 활성화, yzw: 예약입니다. 최대 두 번 현재 바람을 평가하며 결과를 메시 캐시에 굽지 않습니다.
float4 _HybridDeformation;

// 보정은 생성된 메시의 유효 격자 안에서만 수행합니다. 해석 fallback 분기를 반복 컴파일/평가하지 않습니다.
float4 HybridCorrectionField(float3 position)
{
    float3 relative = (position - HybridRegionMinimum()) / HybridRegionSize();
    if (any(relative < 0) || any(relative > 1))
    {
        return float4(60000, 1000, 0, 0);
    }
    float side = _HybridObject.w + 1;
    return _HybridField.SampleLevel(sampler_linear_clamp, (relative * _HybridObject.w + 0.5) / side, 0);
}

// 보정 전용 메시는 상층/띠의 캐시 도메인만 사용하므로 해석 fallback을 포함하지 않습니다.
float HybridCorrectionScalar(float3 position)
{
    float4 sample = HybridCorrectionField(position);
    return sample.x + HybridDisplacement(position, sample);
}

// 기존 변위는 비교 기준으로 보존합니다. 미터 스칼라를 정확한 거리로 가정하지 않습니다.
float3 HybridLegacyDeform(float3 position, float3 normal)
{
    return position - normal * HybridDisplacement(position, HybridCorrectionField(position));
}

// 방향 미분으로 영점을 찾습니다. 각 단계는 잔차가 줄어드는 경우만 채택하고 앵커 주변으로 제한합니다.
float3 HybridCorrectDeformed(float3 anchor, float3 normal)
{
    float3 initial = HybridLegacyDeform(anchor, normal);
    float3 best = initial;
    float residual = abs(HybridCorrectionScalar(best));
    float radius = clamp(length(HybridRegionSize() / max(16, _HybridObject.w)) * 0.5, 16, 256);
    [loop]
    for (int iteration = 0; iteration < 2; iteration++)
    {
        float value = HybridCorrectionScalar(best);
        float derivative = (HybridCorrectionScalar(best + normal * 4)
            - HybridCorrectionScalar(best - normal * 4)) * 0.125;
        if (abs(derivative) < 0.05 || !isfinite(derivative))
        {
            break;
        }
        float3 candidate = best - normal * clamp(value / derivative, -radius, radius);
        candidate = initial + normal * clamp(dot(candidate - initial, normal), -radius, radius);
        float next = abs(HybridCorrectionScalar(candidate));
        if (next > residual)
        {
            candidate = (candidate + best) * 0.5;
            next = abs(HybridCorrectionScalar(candidate));
        }
        if (!all(isfinite(candidate)) || next >= residual)
        {
            break;
        }
        best = candidate;
        residual = next;
    }
    return best;
}

// 보정과 볼륨은 같은 보간 밀도장을 사용합니다. 해석적 원식과의 잔차는 별도 GPU 진단으로 기록합니다.
float3 HybridDeformVertex(float3 position, float3 normal)
{
    if (_HybridDeformation.x > 0.5 && _HybridObject.x > 0.5)
    {
        return HybridCorrectDeformed(position, normal);
    }
    return HybridLegacyDeform(position, normal);
}

#endif
