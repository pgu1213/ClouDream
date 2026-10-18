#ifndef CLOUD_DIAGNOSTIC_RENDERING_INCLUDED
#define CLOUD_DIAGNOSTIC_RENDERING_INCLUDED

Texture2D<float> _HybridDiagnosticDepth;

// 실제 표면 draw의 깊이를 사용합니다. 별도의 밀도 추적기로 렌더 표면을 대체하지 않습니다.
float4 CaptureSurfaceWorld(Varyings input) : SV_Target
{
    float2 uv = input.positionCS.xy * _HybridOutputSize.zw;
    float distance = _HybridDiagnosticDepth.SampleLevel(sampler_linear_clamp, uv, 0);
    if (distance <= 1 || distance >= 500000)
    {
        return 0;
    }
    return float4(_HybridCamera.xyz + HybridRay(uv) * distance, distance);
}

// A의 독립 셀 표면은 min blend로 카메라에서 가장 가까운 실제 draw 깊이를 남깁니다.
float CaptureNearestSurface(Varyings input) : SV_Target
{
    float2 uv = input.positionCS.xy * _HybridOutputSize.zw;
    float4 surface = _HybridSurfaceLight.SampleLevel(sampler_linear_clamp, uv, 0);
    float distance = _HybridSurfaceDepth.SampleLevel(sampler_linear_clamp, uv, 0).x;
    if (surface.a >= 0.99 || distance <= 1)
    {
        return 1000000;
    }
    return distance;
}

#endif
