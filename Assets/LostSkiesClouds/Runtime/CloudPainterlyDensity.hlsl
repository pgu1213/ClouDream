#ifndef CLOUD_PAINTERLY_DENSITY_INCLUDED
#define CLOUD_PAINTERLY_DENSITY_INCLUDED

// Body: enabled, boundary width metres, density erosion metres, extinction per metre.
// Detail: noise period metres, density normal blend, thin-boundary scattering, ray sample budget.
float4 _PainterlyBody;
float4 _PainterlyBodyDetail;
Texture3D<float4> _PainterlyDensityNoise;
Texture3D<float4> _PainterlyDensityFlow;

// Only the independent coated-cloud study uses this optical boundary; other shapes keep their original surface.
bool PainterlyCottonActive()
{
    return _PainterlyBody.x > 0.5 && _PainterlySettings.x > 0.5 && _PainterlyReliefSettings.x > 0
        && _HybridSculpt.x > 1.5 && _HybridSculpt.x < 2.5 && _HybridObject.x > 0.5 && _HybridObject.x < 1.5;
}

// Choose noise mip levels from a world-space pixel footprint, retaining near fibres without distant scintillation.
float PainterlyDensityMip(float3 position, float period, float size)
{
    float footprint = length(position - _HybridCamera.xyz) * 2 * length(_HybridUp.xyz) / max(1, _HybridOutputSize.y);
    return max(0, log2(max(1, footprint * size / period)));
}

// Curl-warped Perlin layers erode the existing signed field; they modulate matter, never multiply the blue color.
float PainterlyCottonFilteredField(float3 position, float lodBias)
{
    float period = max(200, _PainterlyBodyDetail.x);
    float3 flow = _PainterlyDensityFlow.SampleLevel(sampler_linear_repeat, position / (period * 0.75), 0).rgb;
    flow /= max(1, length(flow));
    float3 warped = position + flow * 25;
    float coarseMip = max(0.5, PainterlyDensityMip(position, period, 64) + lodBias);
    float finePeriod = period * 0.275;
    float fineMip = max(1, PainterlyDensityMip(position, finePeriod, 64) + lodBias);
    float coarse = _PainterlyDensityNoise.SampleLevel(sampler_linear_repeat, warped / period + 0.173, coarseMip).r;
    float fine = _PainterlyDensityNoise.SampleLevel(sampler_linear_repeat, warped / finePeriod + 0.713, fineMip).r;
    float turbulence = (coarse * 0.65 + fine * 0.35 - 0.5) * 2.4;
    return HybridBaseField(position).x - turbulence * _PainterlyBody.z;
}

// Visibility uses the full resolved density; normal probes below intentionally use a smoother bandwidth.
#ifndef CLOUD_COTTON_FILTERED_FIELD
#define CLOUD_COTTON_FILTERED_FIELD PainterlyCottonFilteredField
#endif

float PainterlyCottonField(float3 position)
{
    return CLOUD_COTTON_FILTERED_FIELD(position, 0);
}

// Negative field values become a dense interior; the outer band varies continuously into empty space.
float PainterlyCottonDensity(float field)
{
    float width = max(15, _PainterlyBody.y);
    return 1 - smoothstep(-width, width * 0.35, field);
}

// Density gradients create small optical folds connected to the porous boundary rather than an engraved surface texture.
float3 PainterlyCottonNormal(float3 position)
{
    float step = 18;
    float4 values = float4(
        CLOUD_COTTON_FILTERED_FIELD(position + float3(1, -1, -1) * step, 1),
        CLOUD_COTTON_FILTERED_FIELD(position + float3(-1, -1, 1) * step, 1),
        CLOUD_COTTON_FILTERED_FIELD(position + float3(-1, 1, -1) * step, 1),
        CLOUD_COTTON_FILTERED_FIELD(position + float3(1, 1, 1) * step, 1));
    return HybridTetrahedralNormal(values);
}

#endif
