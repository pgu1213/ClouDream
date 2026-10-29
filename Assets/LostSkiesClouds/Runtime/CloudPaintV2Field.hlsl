#ifndef CLOUD_PAINT_V2_FIELD_INCLUDED
#define CLOUD_PAINT_V2_FIELD_INCLUDED

Texture3D<float> _HybridSculptHull;
Texture3D<float> _PainterlyCellularPatch;
float4 _PainterlyPaint;
float4 _PainterlyBrush;

// Mirror the shared sky-cell coordinate contract; the hull and skin occupy exactly the same local domain.
void PaintV2Coordinates(float3 position, out float3 local, out float3 radius)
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
float PaintV2Hull(float3 position)
{
    float3 local;
    float3 radius;
    PaintV2Coordinates(position, local, radius);
    float3 uvw = (local / radius + float3(1.35, 1.15, 1.35)) / float3(2.7, 2.5, 2.7);
    if (any(uvw < 0) || any(uvw > 1))
    {
        return 60000;
    }
    return _HybridSculptHull.SampleLevel(sampler_linear_clamp, uvw, 0) * min(radius.x, min(radius.y, radius.z));
}

// Eight cells per periodic texture tile; one filtered lookup replaces a per-pixel Voronoi neighbor search.
float PaintV2Patch(float3 position, float feature)
{
    float3 local;
    float3 radius;
    PaintV2Coordinates(position, local, radius);
    float period = max(80, feature) * 8;
    float mip = max(0, PainterlyDensityMip(position, period, 64));
    return _PainterlyCellularPatch.SampleLevel(sampler_linear_repeat,
        local * float3(0.85, 1.4, 1.05) / period + 0.173, mip).r;
}

// The skin is already sculpted offline. Only broad cellular removal modifies its thin optical boundary.
float PaintV2Field(float3 position, float lodBias)
{
    float body = HybridBaseField(position).x;
    float band = 1 - smoothstep(40, 120, abs(body));
    if (band <= 0.001)
    {
        return body;
    }
    float chisel = saturate((PaintV2Patch(position, 250) - 0.36) / 0.64);
    return body + chisel * 35 * _PainterlyBrush.z * band;
}

// Select the child-free hull or the visible skin before differentiating, rather than blurring the same child field twice.
float3 PaintV2Normal(float3 position, bool hull)
{
    float step = 55;
    float4 values;
    if (hull)
    {
        step = 100;
        values = float4(PaintV2Hull(position + float3(1, -1, -1) * step),
            PaintV2Hull(position + float3(-1, -1, 1) * step),
            PaintV2Hull(position + float3(-1, 1, -1) * step),
            PaintV2Hull(position + float3(1, 1, 1) * step));
    }
    else
    {
        values = float4(PaintV2Field(position + float3(1, -1, -1) * step, 1),
            PaintV2Field(position + float3(-1, -1, 1) * step, 1),
            PaintV2Field(position + float3(-1, 1, -1) * step, 1),
            PaintV2Field(position + float3(1, 1, 1) * step, 1));
    }
    return HybridTetrahedralNormal(values);
}

#endif
