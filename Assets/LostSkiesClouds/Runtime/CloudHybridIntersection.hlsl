#ifndef CLOUD_HYBRID_INTERSECTION_INCLUDED
#define CLOUD_HYBRID_INTERSECTION_INCLUDED

int _HybridRootSteps;

// 기존 교차 추정을 비교 기준으로 보존합니다. 이 값은 SDF 이동 거리가 아닙니다.
float3 HybridLinearIntersection(float3 a, float3 b, float fa, float fb)
{
    float difference = fa - fb;
    float weight = 0.5;
    if (abs(difference) > 0.000001)
    {
        weight = saturate(fa / difference);
    }
    return lerp(a, b, weight);
}

// 같은 공유 모서리는 입력 순서와 관계없이 같은 구간에서 보정합니다. 운해 연결은 기존 높이장을 유지합니다.
float3 HybridRefinedIntersection(float3 a, float3 b, float fa, float fb)
{
    float3 initial = HybridLinearIntersection(a, b, fa, fb);
    if (_HybridRootSteps <= 0 || _HybridObject.x < 0.5)
    {
        return initial;
    }
    if (a.x > b.x || (a.x == b.x && a.y > b.y) || (a.x == b.x && a.y == b.y && a.z > b.z))
    {
        float3 swap = a;
        a = b;
        b = swap;
    }
    fa = HybridBaseField(a).x;
    fb = HybridBaseField(b).x;
    if ((fa <= 0) == (fb <= 0))
    {
        return initial;
    }
    float3 probe = HybridLinearIntersection(a, b, fa, fb);
    float value = HybridBaseField(probe).x;
    float3 best = probe;
    float bestResidual = abs(value);
    [loop]
    for (int iteration = 0; iteration < min(2, _HybridRootSteps); iteration++)
    {
        if (bestResidual < 0.0001)
        {
            break;
        }
        if ((fa <= 0) == (value <= 0))
        {
            a = probe;
            fa = value;
        }
        else
        {
            b = probe;
            fb = value;
        }
        // 안전한 secant 비율만 사용합니다. 스칼라를 월드 이동 길이로 사용하지 않습니다.
        float ratio = 0.5;
        if (abs(fa - fb) > 0.000001)
        {
            ratio = clamp(fa / (fa - fb), 0.05, 0.95);
        }
        probe = lerp(a, b, ratio);
        value = HybridBaseField(probe).x;
        if (abs(value) < bestResidual)
        {
            best = probe;
            bestResidual = abs(value);
        }
    }
    return best;
}

#endif
