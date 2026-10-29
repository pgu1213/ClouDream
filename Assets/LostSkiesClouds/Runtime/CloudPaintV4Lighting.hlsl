#ifndef CLOUD_PAINT_V4_LIGHTING_INCLUDED
#define CLOUD_PAINT_V4_LIGHTING_INCLUDED

// Eleven fixed probes model sun visibility after the camera ray has collected a visible layer.
float PaintV4Sun(float3 position, float3 normal, float dimensionality)
{
    float depth = 0;
    float previous = 0;
    float3 light = normalize(_HybridLightDirection.xyz);
    [loop]
    for (int index = 0; index < 11; index++)
    {
        float distance = 35 + index * 45 + index * index * 21;
        float3 probe = position + normal * 80 + light * distance;
        float width = 12 + distance * 0.012;
        float hullDensity = 1 - smoothstep(-width, width, PaintV4Hull(probe));
        float density = hullDensity;
        if (dimensionality > 0.001)
        {
            // Blend optical densities, not signed distances: interpolating hull/skin zero sets shrinks real cast shadows.
            float skinDensity = 1 - smoothstep(-width, width, PaintV4Field(probe, 1));
            density = lerp(hullDensity, skinDensity, dimensionality);
        }
        depth += density * (distance - previous);
        previous = distance;
    }
    return exp(-depth * 0.0011);
}

// Only material above/toward the sun can cast this overlap; there is no symmetric tangent-valley paint.
float PaintV4Overlap(float3 position, float3 normal, float3 hull, float3 light)
{
    float3 direction = normalize(light * 0.65 + float3(0, 0.75, 0));
    float3 origin = position + normal * 80;
    float nearField = PaintV4Field(origin + direction * 240, 1);
    float farField = PaintV4Field(origin + direction * 440, 1);
    float nearOcclusion = 1 - smoothstep(-60, 10, nearField);
    float farOcclusion = 1 - smoothstep(-80, 20, farField);
    // Reject rays travelling into their own convex host; only a receiver facing outward can get a neighbour's shadow.
    float receiver = smoothstep(-0.08, 0.22, dot(normal, direction));
    float fold = smoothstep(0.04, 0.30, dot(hull - normal, direction));
    return max(nearOcclusion, farOcclusion * 0.8) * receiver * lerp(0.45, 1, fold);
}

// Direct sunlight uses grouped form normals; ambient shadow fill stays smoother than the painted terminator.
float3 PaintV4Color(float3 position, float3 ray, float thinTransmission)
{
    float dimensionality = saturate(_PainterlyPaint.x);
    float3 hull = PaintV4Normal(position, true);
    float3 local = hull;
    if (dimensionality > 0.001)
    {
        local = PaintV4Normal(position, false);
    }
    float3 directNormal = normalize(lerp(hull, local, dimensionality));
    float3 fillNormal = normalize(lerp(hull, local, dimensionality * 0.25));
    float3 light = normalize(_HybridLightDirection.xyz);
    float transmission = PaintV4Sun(position, directNormal, dimensionality);
    float direct = saturate(dot(directNormal, light) * 0.78 + 0.12)
        * lerp(1, transmission, _PainterlyPaint.y);

    float3 localPosition;
    float3 radius;
    PaintV4Coordinates(position, localPosition, radius);
    float baseDistance = localPosition.y - _HybridSculptDetail.y;
    float height = saturate(baseDistance / max(1, _HybridSculptDetail.w));
    float lowerNormal = lerp(smoothstep(-0.25, 0.12, directNormal.y), 1, smoothstep(600, 1500, baseDistance));
    float bottomGate = smoothstep(80, 500, baseDistance) * lowerNormal;
    float thin = sqrt(saturate(thinTransmission)) * dimensionality * bottomGate;
    float sky = saturate(fillNormal.y * 0.5 + 0.5);
    float fill = saturate(0.18 + height * 0.18 + sky * 0.26 + transmission * 0.08 + thin * 0.15);
    float brightShadow = smoothstep(0.38, 0.58, fill) * lerp(0.12, 1, bottomGate);
    float3 deepShadow = lerp(_PainterlyMid.rgb, _PainterlyShadow.rgb, saturate(_PainterlyPaint.w / 0.70));
    float3 shade = lerp(deepShadow, _PainterlyMid.rgb, brightShadow);

    float threshold = 0.27;
    float softness = max(0.025, _PainterlyPaint.z);
    float terminator = 1 - smoothstep(0.045, 0.14, abs(direct - threshold));
    // The periodic texture contains eight cells per axis: this is 100-220m brushwork, not the whole tile period.
    float feature = clamp(_PainterlyBrush.y, 100, 220);
    float stroke = (PaintV4Patch(position, feature) - 0.5) * 2;
    float painted = direct + stroke * min(0.16, _PainterlyBrush.x) * terminator * _PainterlyBrush.z;
    float warm = smoothstep(threshold - softness, threshold + softness, painted) * bottomGate;
    float peak = smoothstep(0.64, 0.72, direct) * bottomGate;
    shade = lerp(shade, _PainterlyPenumbra.rgb, warm);
    shade = lerp(shade, _PainterlyLight.rgb, peak);

    float overlap = 0;
    if (dimensionality > 0.001)
    {
        // Keep receiver shadows independent of the direct-normal blend, so broad planes retain depth at the 0.4 default.
        overlap = PaintV4Overlap(position, local, hull, light) * _PainterlyBrush.w
            * smoothstep(0, 0.30, dimensionality) * bottomGate;
    }
    shade = lerp(shade, _PainterlyMid.rgb, smoothstep(0.08, 0.45, overlap) * warm * 0.80);
    float rim = thin * pow(saturate(dot(ray, light)), 3) * transmission;
    return lerp(shade, _PainterlyLight.rgb, rim * 0.08);
}

// Supply the shared camera integrator's position-only hook.
float3 PaintV4Light(float3 position)
{
    return PaintV4Color(position, normalize(position - _HybridCamera.xyz), 0);
}

// Apply the complete lighting model outside the ray loop, then the existing aerial perspective.
float3 PaintV4LayerShade(float3 position, float3 ray, float transmission)
{
    return PainterlyFinishSurface(PaintV4Color(position, ray, transmission), position);
}

#endif
