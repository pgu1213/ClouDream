#ifndef CLOUD_SURFACE_RESOLVE_INCLUDED
#define CLOUD_SURFACE_RESOLVE_INCLUDED

Texture2D<float4> _HybridVolumeLight;
// x: 실제 적분 첫 hit (표면 조기 반환은 표면 깊이), y: 해당 저해상도 표본의 장면 device depth.
Texture2D<float2> _HybridVolumeDepth;
float4 _HybridVolumeSize;

// 같은 장면 깊이의 네 표본만 사용합니다. 표면 앞/뒤가 다른 볼륨을 가까운 표면에 섞지 않습니다.
float4 ReconstructObjectVolume(float2 uv, float surfaceDistance, float cameraDensity, float4 fallback)
{
    float sceneDepth = LoadCameraDepth((uint2)(uv * _ScreenSize.xy));
    float2 address = uv * _HybridVolumeSize.xy - 0.5;
    int2 first = (int2)floor(address);
    float2 fraction = frac(address);
    float4 sum = 0;
    float total = 0;
    [unroll]
    for (int y = 0; y < 2; y++)
    {
        [unroll]
        for (int x = 0; x < 2; x++)
        {
            int2 pixel = clamp(first + int2(x, y), 0, (int2)_HybridVolumeSize.xy - 1);
            float2 depth = _HybridVolumeDepth.Load(int3(pixel, 0));
            float weight = lerp(1 - fraction.x, fraction.x, (float)x) * lerp(1 - fraction.y, fraction.y, (float)y);
            if ((sceneDepth == 0) != (depth.y == 0))
            {
                weight = 0;
            }
            else if (sceneDepth != 0)
            {
                float distance = LinearEyeDepth(sceneDepth, _ZBufferParams);
                float difference = abs(LinearEyeDepth(depth.y, _ZBufferParams) - distance);
                weight *= 1 - smoothstep(max(1, distance * 0.01), max(2, distance * 0.03), difference);
            }
            if (surfaceDistance > 1 && surfaceDistance < 500000 && cameraDensity <= 0.02 && fallback.a < 0.99)
            {
                float tolerance = max(100, surfaceDistance * 0.03);
                weight *= 1 - smoothstep(tolerance, tolerance * 2, abs(depth.x - surfaceDistance));
            }
            sum += _HybridVolumeLight.Load(int3(pixel, 0)) * weight;
            total += weight;
        }
    }
    if (total <= 0.0001)
    {
        return fallback;
    }
    return sum / total;
}

// 외형은 실제 표면이 담당하며 60~220m 진입 구간 또는 같은 밀도장 내부에서만 볼륨으로 연결합니다.
float4 ResolveSurfaceAndVolume(Varyings input) : SV_Target
{
    float2 uv = input.positionCS.xy * _HybridOutputSize.zw;
    float4 surface = _HybridSurfaceLight.SampleLevel(sampler_linear_clamp, uv, 0);
    if (_HybridVolumeAllowed < 0.5)
    {
        return surface;
    }
    float oldWeight = HybridVolumeWeight();
    if (oldWeight <= 0)
    {
        return surface;
    }
    // 해상도만 분리한 기존 적분도 내부 표면 뒷면 깊이와 첫 볼륨 hit가 다릅니다. 내부에서는 깊이 소유권 검사를 적용하지 않습니다.
    float cameraDensity = HybridDensity(_HybridCamera.xyz);
    bool exterior = _HybridExterior.x > 0.5 && _HybridObject.x > 0.5;
    float surfaceDistance = _HybridSurfaceDepth.SampleLevel(sampler_linear_clamp, uv, 0).x;
    if (exterior)
    {
        if (cameraDensity <= 0.02 && (surface.a >= 0.99 || surfaceDistance >= _HybridExterior.z))
        {
            return surface;
        }
    }
    float4 volume = ReconstructObjectVolume(uv, surfaceDistance, cameraDensity, surface);
    if (exterior)
    {
        float weight = smoothstep(0.02, 0.5, cameraDensity);
        if (surface.a < 0.99 && surfaceDistance > 1)
        {
            weight = max(weight, 1 - smoothstep(_HybridExterior.y, _HybridExterior.z, surfaceDistance));
        }
        return lerp(surface, volume, weight);
    }
    if (_HybridObject.x < 0.5 && surface.a > 0.999 && volume.a <= 0.02)
    {
        // 운해 하부 연속성은 해상도 실험에서도 보존합니다.
        oldWeight = 1;
    }
    return lerp(surface, volume, oldWeight);
}

#endif
