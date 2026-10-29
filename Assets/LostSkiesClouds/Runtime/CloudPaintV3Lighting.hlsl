#ifndef CLOUD_PAINT_V3_LIGHTING_INCLUDED
#define CLOUD_PAINT_V3_LIGHTING_INCLUDED

// Sample the sun only after selecting a visible optical layer; no light loop runs inside the camera ray loop.
float PaintV3Sun(float3 position, float3 normal, float dimensionality)
{
    float depth = 0;
    float previous = 0;
    float3 light = normalize(_HybridLightDirection.xyz);
    [loop]
    for (int index = 0; index < 11; index++)
    {
        float distance = 35 + index * 45 + index * index * 21;
        float3 probe = position + normal * 70 + light * distance;
        float field = PaintV3Hull(probe);
        if (dimensionality > 0.001)
        {
            field = lerp(field, PaintV3Field(probe, 1), dimensionality);
        }
        float width = 9 + distance * 0.012;
        depth += (1 - smoothstep(-width, width, field)) * (distance - previous);
        previous = distance;
    }
    return exp(-depth * 0.0011);
}

// A convex cap has a positive tangent-pair sum. Only a broad concave junction retains the cyan overlap seam.
float PaintV3Overlap(float3 position, float3 normal)
{
    float3 tangent = cross(normal, float3(0, 1, 0));
    if (dot(tangent, tangent) < 0.01)
    {
        tangent = cross(normal, float3(1, 0, 0));
    }
    tangent = normalize(tangent);
    float3 bitangent = cross(normal, tangent);
    float3 origin = position + normal * 25;
    float a = PaintV3Field(origin + tangent * 520, 1) + PaintV3Field(origin - tangent * 520, 1);
    float b = PaintV3Field(origin + bitangent * 520, 1) + PaintV3Field(origin - bitangent * 520, 1);
    return smoothstep(25, 170, -min(a, b));
}

// Four narrow paint ramps stay stable on convex caps; brush variation is limited to the actual terminator.
float3 PaintV3Color(float3 position, float3 ray, float thinTransmission)
{
    float dimensionality = saturate(_PainterlyPaint.x);
    float3 hull = PaintV3Normal(position, true);
    float3 local = hull;
    if (dimensionality > 0.001)
    {
        local = PaintV3Normal(position, false);
    }
    float3 normal = normalize(lerp(hull, local, dimensionality));
    float3 light = normalize(_HybridLightDirection.xyz);
    float transmission = PaintV3Sun(position, normal, dimensionality);
    float direct = saturate(dot(normal, light) * 0.78 + 0.12) * lerp(1, transmission, _PainterlyPaint.y);
    float3 localPosition;
    float3 radius;
    PaintV3Coordinates(position, localPosition, radius);
    float height = saturate((localPosition.y - _HybridSculptDetail.y) / max(1, _HybridSculptDetail.w));
    // Confine the downward-normal mask to the inversion layer: upper cap undersides must still receive direct sunlight.
    float baseDistance = localPosition.y - _HybridSculptDetail.y;
    float lowerNormal = lerp(smoothstep(-0.25, 0.12, normal.y), 1, smoothstep(600, 1500, baseDistance));
    float bottomGate = smoothstep(80, 500, baseDistance) * lowerNormal;
    float thin = sqrt(saturate(thinTransmission)) * dimensionality * bottomGate;
    float sky = saturate(normal.y * 0.5 + 0.5);
    float fill = saturate(0.22 + height * 0.18 + sky * 0.30 + transmission * 0.14 + thin * 0.15);
    float brightShadow = smoothstep(0.478, 0.492, fill);
    brightShadow *= lerp(0.12, 1, bottomGate);
    float3 shade = lerp(_PainterlyShadow.rgb, _PainterlyMid.rgb, brightShadow);
    float softness = max(0.018, _PainterlyPaint.z);
    float threshold = 0.27;
    float terminator = 1 - smoothstep(0.025, 0.065, abs(direct - threshold));
    float stroke = (PaintV3Patch(position, max(400, _PainterlyBrush.y)) - 0.5) * 2;
    float painted = direct + stroke * min(0.065, _PainterlyBrush.x) * terminator * _PainterlyBrush.z;
    float warm = smoothstep(threshold - softness, threshold + softness, painted) * bottomGate;
    float peak = smoothstep(0.64, 0.72, direct) * bottomGate;
    shade = lerp(shade, _PainterlyPenumbra.rgb, warm);
    shade = lerp(shade, _PainterlyLight.rgb, peak);
    float overlap = 0;
    if (dimensionality > 0.001)
    {
        overlap = PaintV3Overlap(position, local) * dimensionality * _PainterlyBrush.w * bottomGate;
    }
    // Structural depth remains in front light, but never paints a black ring around every small puff.
    shade = lerp(shade, _PainterlyMid.rgb, smoothstep(0.04, 0.50, overlap) * 0.90);
    float rim = thin * pow(saturate(dot(ray, light)), 3) * transmission;
    return lerp(shade, _PainterlyLight.rgb, rim * 0.08);
}

// Supply the shared integrator's position-only lighting hook.
float3 PaintV3Light(float3 position)
{
    return PaintV3Color(position, normalize(position - _HybridCamera.xyz), 0);
}

// Evaluate the complete paint model once per visible optical stratum, then apply the existing aerial perspective.
float3 PaintV3LayerShade(float3 position, float3 ray, float transmission)
{
    return PainterlyFinishSurface(PaintV3Color(position, ray, transmission), position);
}

#endif
