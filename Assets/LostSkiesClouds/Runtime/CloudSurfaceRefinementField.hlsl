#ifndef CLOUD_SURFACE_REFINEMENT_FIELD_INCLUDED
#define CLOUD_SURFACE_REFINEMENT_FIELD_INCLUDED

// Resolve physical feature sizes against the output footprint; the noise texture contains four cells per tile.
float SurfaceRefinementWorley(float3 position, float feature, float lodBias, float offset)
{
    float period = feature * 4;
    float mip = max(0.5, PainterlyDensityMip(position, period, 128) + lodBias);
    return _SculptNoise.SampleLevel(sampler_linear_repeat, position / period + offset, mip).r;
}

// Add connected meso billows and small density folds to matter, so both silhouettes and self-shadowing can change.
float SurfaceRefinementFilteredField(float3 position, float lodBias)
{
    if (_HybridSculptNoise.x <= 0)
    {
        return PainterlyCottonFilteredField(position, lodBias);
    }
    float amount = saturate(_HybridSculptNoise.x);
    float feature = max(100, _HybridSculptNoise.w);
    float3 flow = _PainterlyDensityFlow.SampleLevel(sampler_linear_repeat, position / (feature * 8), 1).rgb;
    flow /= max(1, length(flow));
    float3 warped = position + flow * _HybridSculptNoise.y * 0.30 * amount;
    float broad = SurfaceRefinementWorley(warped, feature, lodBias, 0.173);
    float secondary = SurfaceRefinementWorley(warped, feature * 0.43, lodBias, 0.613);
    float3 fibrePosition = warped * float3(0.94, 1.23, 1.07);
    float small = SurfaceRefinementWorley(fibrePosition, feature * 0.20, lodBias + 0.35, 0.379);
    float finest = SurfaceRefinementWorley(fibrePosition, feature * 0.095, lodBias + 0.5, 0.797);
    float body = HybridBaseField(warped).x;
    float relief = ((broad - 0.46) * 1.15 + (secondary - 0.46) * 0.48) * _HybridSculptNoise.y;
    float fibres = ((small - 0.51) * 1.5 + (finest - 0.51) * 0.55) * _HybridSculptNoise.z;
    return body + (relief + fibres) * amount;
}

// Use a separate normal bandwidth for shadow planes and light-catching tissue rather than colouring random points.
float3 SurfaceRefinementNormal(float3 position, float radius, float lodBias)
{
    float4 values = float4(
        SurfaceRefinementFilteredField(position + float3(1, -1, -1) * radius, lodBias),
        SurfaceRefinementFilteredField(position + float3(-1, -1, 1) * radius, lodBias),
        SurfaceRefinementFilteredField(position + float3(-1, 1, -1) * radius, lodBias),
        SurfaceRefinementFilteredField(position + float3(1, 1, 1) * radius, lodBias));
    return HybridTetrahedralNormal(values);
}

#endif
