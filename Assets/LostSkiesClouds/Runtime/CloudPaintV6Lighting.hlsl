#ifndef CLOUD_PAINT_V6_LIGHTING_INCLUDED
#define CLOUD_PAINT_V6_LIGHTING_INCLUDED

// Keep all slider values finite even when local and parent normals happen to oppose one another.
float3 PaintV6BlendNormal(float3 parent, float3 local, float amount)
{
    float3 blended = lerp(parent, local, amount);
    float magnitude = dot(blended, blended);
    if (magnitude < 0.0001)
    {
        return parent;
    }
    return blended * rsqrt(magnitude);
}

// The fixed light cone blends densities rather than moving the hull/skin zero sets.
float PaintV6Sun(float3 position, float3 normal, float dimensionality)
{
    float depth = 0;
    float previous = 0;
    float3 light = normalize(_HybridLightDirection.xyz);
    [loop]
    for (int index = 0; index < 11; index++)
    {
        float distance = 35 + index * 45 + index * index * 21;
        float3 probe = position + normal * 70 + light * distance;
        float width = 12 + distance * 0.012;
        float parentDensity = 1 - smoothstep(-width, width, PaintV6Hull(probe));
        float density = parentDensity;
        if (dimensionality > 0.001)
        {
            float skinDensity = 1 - smoothstep(-width, width, PaintV6Field(probe, 1));
            density = lerp(parentDensity, skinDensity, dimensionality);
        }
        depth += density * (distance - previous);
        previous = distance;
    }
    return exp(-depth * 0.0011);
}

// Measure actual negative curvature at two scales; normal disagreement alone cannot distinguish a convex cap from a valley.
float PaintV6Cavity(float3 position, float3 normal)
{
    float3 tangent = cross(normal, float3(0, 1, 0));
    if (dot(tangent, tangent) < 0.01)
    {
        tangent = cross(normal, float3(1, 0, 0));
    }
    tangent = normalize(tangent);
    float3 bitangent = cross(normal, tangent);
    float center = PaintV6Field(position, 1) * 2;
    float nearA = PaintV6Field(position + tangent * 140, 1) + PaintV6Field(position - tangent * 140, 1);
    float nearB = PaintV6Field(position + bitangent * 140, 1) + PaintV6Field(position - bitangent * 140, 1);
    float farA = PaintV6Field(position + tangent * 320, 1) + PaintV6Field(position - tangent * 320, 1);
    float farB = PaintV6Field(position + bitangent * 320, 1) + PaintV6Field(position - bitangent * 320, 1);
    float nearFold = smoothstep(12, 75, center - min(nearA, nearB));
    float farFold = smoothstep(30, 160, center - min(farA, farB));
    return nearFold * farFold;
}

// Require a real nearby occluder on the light/up side; distant probes cannot paint a detached floating smudge.
float PaintV6Contact(float3 position, float3 normal, float3 light, float cavity)
{
    float3 direction = normalize(light * 0.7 + float3(0, 0.4, 0));
    float facing = dot(normal, direction);
    float receiver = smoothstep(0.02, 0.22, facing);
    // A grouped direct normal may illuminate a locally overhung lip. Admit it only when the real field confirms concavity.
    receiver = max(receiver, cavity * (1 - smoothstep(-0.35, 0.35, facing)) * 0.7);
    float3 origin = position + normal * 30;
    float first = PaintV6Field(origin + direction * 80, 1);
    float second = PaintV6Field(origin + direction * 140, 1);
    float farField = PaintV6Field(origin + direction * 320, 1);
    float nearContact = max(1 - smoothstep(-14, 4, first), 1 - smoothstep(-20, 6, second));
    float extension = (1 - smoothstep(-45, 8, farField)) * nearContact * 0.25;
    return saturate(nearContact + extension) * receiver;
}

// Continuous, filtered noise replaces the discontinuous cell-ID paint. Two fixed charts blend smoothly into a rising surface flow.
float PaintV6Flow(float3 position, float3 normal)
{
    float3 local;
    float3 radius;
    PaintV6Coordinates(position, local, radius);
    float period = clamp(_PainterlyBrush.y, 90, 220) * 4;
    float mip = max(1, PainterlyDensityMip(position, period, 128));
    float side = _SculptNoise.SampleLevel(sampler_linear_repeat,
        local * float3(0.9, 0.33, 1.1) / period + 0.173, mip).r;
    float crown = _SculptNoise.SampleLevel(sampler_linear_repeat,
        local * float3(0.33, 1, 0.9) / period + 0.531, mip).r;
    float upward = pow(abs(normal.y), 4);
    return (lerp(side, crown, upward) - 0.5) * 2;
}

// Soft three-level brush bands preserve crisp paint without discontinuous voxel cell IDs.
float PaintV6Brush(float3 position, float3 normal)
{
    float raw = PaintV6Flow(position, normal);
    float bands = smoothstep(-0.16, -0.06, raw) + smoothstep(0.06, 0.16, raw) - 1;
    return lerp(raw, bands * 0.45, 0.55);
}

// Group broad sunlight while preserving deep shadow folds, crisp attached seams and quiet cap interiors.
float3 PaintV6Color(float3 position, float3 ray, float thinTransmission)
{
    float dimensionality = saturate(_PainterlyPaint.x);
    float3 parent = PaintV6Normal(position, true);
    float3 local = parent;
    if (dimensionality > 0.001)
    {
        local = PaintV6Normal(position, false);
    }
    float3 directNormal = PaintV6BlendNormal(parent, local, dimensionality);
    float3 fillNormal = PaintV6BlendNormal(parent, local, dimensionality * 0.25);
    float3 fine = local;
    if (dimensionality > 0.001)
    {
        fine = PaintV6RippleNormal(position);
        float3 ripple = fine - local;
        ripple -= directNormal * dot(ripple, directNormal);
        directNormal = PaintV6BlendNormal(directNormal, normalize(directNormal + ripple * 0.45), dimensionality);
    }
    float3 light = normalize(_HybridLightDirection.xyz);
    float transmission = PaintV6Sun(position, directNormal, dimensionality);
    float direct = saturate(dot(directNormal, light) * 0.78 + 0.12)
        * lerp(1, transmission, _PainterlyPaint.y);

    float3 localPosition;
    float3 radius;
    PaintV6Coordinates(position, localPosition, radius);
    float baseDistance = localPosition.y - _HybridSculptDetail.y;
    float height = saturate(baseDistance / max(1, _HybridSculptDetail.w));
    float lowerNormal = lerp(smoothstep(-0.25, 0.12, directNormal.y), 1, smoothstep(600, 1500, baseDistance));
    float bottomGate = smoothstep(80, 500, baseDistance) * lowerNormal;
    float thin = sqrt(saturate(thinTransmission)) * dimensionality * bottomGate;
    float cavity = 0;
    float contact = 0;
    if (dimensionality > 0.001)
    {
        float detailed = smoothstep(0, 0.30, dimensionality);
        cavity = PaintV6Cavity(position, local) * detailed;
        contact = PaintV6Contact(position, local, light, cavity) * detailed;
    }
    float sky = saturate(fillNormal.y * 0.5 + 0.5);
    float fill = saturate(0.10 + height * 0.20 + sky * 0.36 + transmission * 0.08 + thin * 0.10);
    float brightShadow = smoothstep(0.34, 0.56, fill) * (1 - cavity * 0.72) * lerp(0.12, 1, bottomGate);
    // A small blue bounce reveals the rolled rim without re-enabling white thin-layer flashes underneath.
    float rollBounce = smoothstep(-1, -0.2, fillNormal.y) * 0.18
        * (1 - bottomGate) * (1 - cavity) * smoothstep(60, 650, baseDistance);
    brightShadow = max(brightShadow, rollBounce);
    float rippleFill = clamp(dot(fine - local, normalize(float3(0, 0.7, 0) + light * 0.3)), -0.10, 0.10);
    brightShadow = saturate(brightShadow + rippleFill * dimensionality * 0.5 * bottomGate);
    float3 deepShadow = lerp(_PainterlyMid.rgb, _PainterlyShadow.rgb, saturate(_PainterlyPaint.w / 0.70));
    float3 shade = lerp(deepShadow, _PainterlyMid.rgb, brightShadow);

    float threshold = 0.27;
    float softness = max(0.030, _PainterlyPaint.z);
    float terminator = 1 - smoothstep(0.04, 0.12, abs(direct - threshold));
    float painted = direct + PaintV6Brush(position, directNormal) * min(0.08, _PainterlyBrush.x)
        * terminator * _PainterlyBrush.z;
    float warm = smoothstep(threshold - softness, threshold + softness, painted) * bottomGate;
    float peak = smoothstep(0.64, 0.72, direct) * bottomGate;
    shade = lerp(shade, _PainterlyPenumbra.rgb, warm);
    float3 peakColor = _PainterlyLight.rgb * 1.13 * float3(1.02, 1, 0.98);
    shade = lerp(shade, peakColor, peak);
    float seam = smoothstep(0.12, 0.42, contact * _PainterlyBrush.w) * warm * bottomGate;
    shade = lerp(shade, _PainterlyMid.rgb, seam * 0.96);
    float rim = thin * pow(saturate(dot(ray, light)), 3) * transmission;
    return lerp(shade, _PainterlyLight.rgb, rim * 0.08);
}

// Supply the shared integrator's position-only hook.
float3 PaintV6Light(float3 position)
{
    return PaintV6Color(position, normalize(position - _HybridCamera.xyz), 0);
}

// All light and crease probes run per visible optical layer, outside the camera ray loop.
float3 PaintV6LayerShade(float3 position, float3 ray, float transmission)
{
    return PainterlyFinishSurface(PaintV6Color(position, ray, transmission), position);
}

#endif
