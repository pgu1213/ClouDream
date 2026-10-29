#ifndef CLOUD_LOCALIZED_PAINT_LIGHTING_INCLUDED
#define CLOUD_LOCALIZED_PAINT_LIGHTING_INCLUDED

float4 _PainterlyPaint; // dimensionality, self occlusion, ramp softness, shadow intensity.
float4 _PainterlyBrush; // terminator strength, physical feature size, border intensity, crease intensity.

// A fixed eleven-probe cone follows the same density as the camera; it is evaluated once per visible optical layer.
float PaintSunVisibility(float3 position, float3 normal)
{
    float depth = 0;
    float previous = 0;
    float3 light = normalize(_HybridLightDirection.xyz);
    [loop]
    for (int index = 0; index < 11; index++)
    {
        float distance = 25 + index * 35 + index * index * 18;
        float field = PaintFilteredField(position + normal * 45 + light * distance, 1);
        float width = 15 + distance * 0.03;
        depth += (1 - smoothstep(-width, width, field)) * (distance - previous);
        previous = distance;
    }
    return exp(-depth * 0.0015);
}

// Tangent probes enter neighboring lobes at a concave join, whereas a convex cap stays outside matter.
float PaintCavity(float3 position, float3 normal)
{
    float3 tangent = cross(normal, float3(0, 1, 0));
    if (dot(tangent, tangent) < 0.01)
    {
        tangent = cross(normal, float3(1, 0, 0));
    }
    tangent = normalize(tangent);
    float3 bitangent = cross(normal, tangent);
    float a = HybridBaseField(position + tangent * 230).x;
    float b = HybridBaseField(position - tangent * 230).x;
    float c = HybridBaseField(position + bitangent * 230).x;
    float d = HybridBaseField(position - bitangent * 230).x;
    return saturate(-min(a + b, c + d) / 65);
}

// A fixed 3D pattern stretches into brush strokes and filters against the actual output footprint.
float PaintBrush(float3 position, float3 normal)
{
    float feature = max(40, _PainterlyBrush.y);
    float period = feature * 4;
    float3 p = position * float3(0.72, 1.7, 0.88);
    float mip = max(0.5, PainterlyDensityMip(position, period, 128));
    float a = _SculptNoise.SampleLevel(sampler_linear_repeat, p / period + normal * 0.12 + 0.173, mip).r;
    float b = _SculptNoise.SampleLevel(sampler_linear_repeat, p / (period * 0.43) + 0.613, mip + 0.2).r;
    return (a * 0.7 + b * 0.3 - 0.47) * 2.8;
}

// Keep large color families quiet; only the terminator receives brush perturbation.
float3 LocalizedPaintLight(float3 position)
{
    float3 broad = PainterlyFieldNormal(position, 380);
    float3 local = PaintLocalNormal(position, 75);
    float3 effective = normalize(lerp(broad, local, saturate(_PainterlyPaint.x)));
    float3 light = normalize(_HybridLightDirection.xyz);
    float transmission = PaintSunVisibility(position, local);
    float cavity = PaintCavity(position, broad);
    float selfVisibility = lerp(1, transmission * (1 - cavity * _PainterlyBrush.w), _PainterlyPaint.y);
    float baseLight = saturate(dot(effective, light) * 0.7 + 0.22) * selfVisibility;
    float threshold = 0.38;
    float width = max(0.015, _PainterlyPaint.z);
    float termMask = 1 - smoothstep(width, width + 0.16, abs(baseLight - threshold));
    float painted = baseLight;
    if (termMask > 0.001)
    {
        painted += PaintBrush(position, effective) * _PainterlyBrush.x * termMask;
    }
    float lit = smoothstep(threshold - width, threshold + width, painted);
    float warm = smoothstep(threshold + width * 0.4, threshold + width * 2.1, painted);
    float shadowDepth = saturate(cavity * _PainterlyBrush.w + (1 - transmission) * 0.15);
    float3 shadow = lerp(_PainterlyMid.rgb, _PainterlyShadow.rgb, _PainterlyPaint.w);
    float shadowPlane = smoothstep(-0.6, 0.3, dot(broad, light));
    shadow = lerp(shadow * 0.88, shadow * 1.08, shadowPlane);
    shadow *= 1 - shadowDepth * 0.26;
    float3 shade = lerp(shadow, _PainterlyPenumbra.rgb, lit);
    float3 cap = _PainterlyLight.rgb * lerp(0.86, 1, smoothstep(0.60, 0.85, baseLight));
    shade = lerp(shade, cap, warm);
    float crease = smoothstep(0.24, 0.80, cavity) * _PainterlyBrush.w;
    return lerp(shade, shadow * 0.84, crease * 0.55);
}

#endif
