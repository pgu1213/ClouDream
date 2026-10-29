#ifndef CLOUD_LOCALIZED_PAINT_FIELD_INCLUDED
#define CLOUD_LOCALIZED_PAINT_FIELD_INCLUDED

// Low-bandwidth density relief changes the large skin only; brush texture is handled in the light ramp.
float PaintFilteredField(float3 position, float lodBias)
{
    float feature = max(240, _HybridSculptNoise.w);
    float period = feature * 4;
    float mip = max(1, PainterlyDensityMip(position, period, 128) + lodBias);
    float a = _SculptNoise.SampleLevel(sampler_linear_repeat, position / period + 0.173, mip).r;
    float b = _SculptNoise.SampleLevel(sampler_linear_repeat, position / (period * 0.55) + 0.613, mip + 0.5).r;
    return HybridBaseField(position).x + ((a - 0.46) + (b - 0.46) * 0.35) * _HybridSculptNoise.y;
}

// Density normals intentionally omit the old high-frequency fibre octaves.
float3 PaintLocalNormal(float3 position, float radius)
{
    float4 values = float4(
        PaintFilteredField(position + float3(1, -1, -1) * radius, 0.5),
        PaintFilteredField(position + float3(-1, -1, 1) * radius, 0.5),
        PaintFilteredField(position + float3(-1, 1, -1) * radius, 0.5),
        PaintFilteredField(position + float3(1, 1, 1) * radius, 0.5));
    return HybridTetrahedralNormal(values);
}

#endif
