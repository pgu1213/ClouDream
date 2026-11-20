#ifndef CLOUD_PAINT_V6_FIELD_INCLUDED
#define CLOUD_PAINT_V6_FIELD_INCLUDED

Texture3D<float> _HybridSculptHull;
Texture3D<float> _PainterlyCellularPatch;
float4 _PainterlyPaint;
float4 _PainterlyBrush;

// Mirror the shared sky-cell coordinate contract; the hull and skin occupy exactly the same local domain.
void PaintV6Coordinates(float3 position, out float3 local, out float3 radius)
{
    int2 cell = (int2)_HybridObject.yz;
    float spacing = max(4000, _SkyPlacement.x);
    float2 jitter = (float2(CellRandom(cell, 1), CellRandom(cell, 2)) - 0.5) * 0.12;
    float2 center = (float2(cell) + 0.5 + jitter) * spacing;
    float altitude = lerp(_SkyAltitude.x, _SkyAltitude.y, CellRandom(cell, 3));
    local = position - float3(center.x, altitude, center.y);
    radius = float3(lerp(_SkyShape.x, _SkyShape.y, CellRandom(cell, 4)),
        lerp(_SkyAltitude.z, _SkyAltitude.w, CellRandom(cell, 6)),
        lerp(_SkyShape.x, _SkyShape.y, CellRandom(cell, 5)));
    radius.xz = min(radius.xz, spacing * 0.38);
}

// This field contains only the structural masses and cannot retain the small child normals.
float PaintV6Hull(float3 position)
{
    float3 local;
    float3 radius;
    PaintV6Coordinates(position, local, radius);
    float3 uvw = (local / radius + float3(1.35, 1.15, 1.35)) / float3(2.7, 2.5, 2.7);
    if (any(uvw < 0) || any(uvw > 1))
    {
        return 60000;
    }
    return _HybridSculptHull.SampleLevel(sampler_linear_clamp, uvw, 0) * min(radius.x, min(radius.y, radius.z));
}

// Eight cells per periodic texture tile; one filtered lookup replaces a per-pixel Voronoi neighbor search.
float PaintV6Patch(float3 position, float feature)
{
    float3 local;
    float3 radius;
    PaintV6Coordinates(position, local, radius);
    float period = max(80, feature) * 8;
    float mip = max(0, PainterlyDensityMip(position, period, 64));
    return _PainterlyCellularPatch.SampleLevel(sampler_linear_repeat,
        local * float3(0.85, 1.4, 1.05) / period + 0.173, mip).r;
}

// All geometric detail is convex growth baked offline. Paint patches never erode the density or its normal.
float PaintV6Field(float3 position, float lodBias)
{
    return HybridBaseField(position).x;
}

// Select the child-free hull or the visible skin before differentiating, rather than blurring the same child field twice.
float3 PaintV6Normal(float3 position, bool hull)
{
    float step = 55;
    float4 values;
    if (hull)
    {
        step = 100;
        values = float4(PaintV6Hull(position + float3(1, -1, -1) * step),
            PaintV6Hull(position + float3(-1, -1, 1) * step),
            PaintV6Hull(position + float3(-1, 1, -1) * step),
            PaintV6Hull(position + float3(1, 1, 1) * step));
    }
    else
    {
        values = float4(PaintV6Field(position + float3(1, -1, -1) * step, 1),
            PaintV6Field(position + float3(-1, -1, 1) * step, 1),
            PaintV6Field(position + float3(-1, 1, -1) * step, 1),
            PaintV6Field(position + float3(1, 1, 1) * step, 1));
    }
    return HybridTetrahedralNormal(values);
}

// Resolve shallow 24-46m surface growth without changing the broad parent form normal.
float3 PaintV6RippleNormal(float3 position)
{
    const float step = 28;
    float4 values = float4(PaintV6Field(position + float3(1, -1, -1) * step, 1),
        PaintV6Field(position + float3(-1, -1, 1) * step, 1),
        PaintV6Field(position + float3(-1, 1, -1) * step, 1),
        PaintV6Field(position + float3(1, 1, 1) * step, 1));
    return HybridTetrahedralNormal(values);
}

#endif
