#ifndef CLOUD_PAINT_V2_LIGHTING_INCLUDED
#define CLOUD_PAINT_V2_LIGHTING_INCLUDED

// A bounded light cone morphs from structural occlusion to detailed occlusion with the dimensionality control.
float PaintV2Sun(float3 position, float3 normal, float dimensionality)
{
    float depth = 0;
    float previous = 0;
    float3 light = normalize(_HybridLightDirection.xyz);
    [loop]
    for (int index = 0; index < 11; index++)
    {
        float distance = 35 + index * 45 + index * index * 21;
        float3 probe = position + normal * 70 + light * distance;
        float hull = PaintV2Hull(probe);
        float field = hull;
        if (dimensionality > 0.001)
        {
            field = lerp(hull, PaintV2Field(probe, 1), dimensionality);
        }
        float width = 9 + distance * 0.012;
        depth += (1 - smoothstep(-width, width, field)) * (distance - previous);
        previous = distance;
    }
    return exp(-depth * 0.0011);
}

// Concavity contributes only behind a local fold and is erased in strong direct illumination.
float PaintV2Crease(float3 position, float3 hullNormal, float3 localNormal, float3 light, float direct)
{
    float3 tangent = cross(hullNormal, float3(0, 1, 0));
    if (dot(tangent, tangent) < 0.01)
    {
        tangent = cross(hullNormal, float3(1, 0, 0));
    }
    tangent = normalize(tangent);
    float3 bitangent = cross(hullNormal, tangent);
    float a = HybridBaseField(position + tangent * 260).x + HybridBaseField(position - tangent * 260).x;
    float b = HybridBaseField(position + bitangent * 260).x + HybridBaseField(position - bitangent * 260).x;
    float concavity = saturate(-min(a, b) / 45);
    float orientation = saturate(dot(hullNormal - localNormal, light) * 2.5);
    float merge = 1 - smoothstep(0.32, 0.60, direct);
    return concavity * orientation * merge;
}

// Four color families preserve airy blue shadows, warm body planes, and a separate peak/rim highlight.
float3 PaintV2Color(float3 position, float3 ray, float thinTransmission)
{
    float dimensionality = saturate(_PainterlyPaint.x);
    float3 hull = PaintV2Normal(position, true);
    float3 local = hull;
    if (dimensionality > 0.001)
    {
        local = PaintV2Normal(position, false);
    }
    float3 normal = normalize(lerp(hull, local, dimensionality));
    float3 light = normalize(_HybridLightDirection.xyz);
    float transmission = PaintV2Sun(position, normal, dimensionality);
    float facing = dot(normal, light);
    float direct = saturate(facing * 0.78 + 0.12) * lerp(1, transmission, _PainterlyPaint.y);
    float crease = 0;
    if (dimensionality > 0.001)
    {
        crease = PaintV2Crease(position, hull, local, light, direct) * dimensionality * dimensionality * _PainterlyBrush.w;
    }
    float3 localPosition;
    float3 radius;
    PaintV2Coordinates(position, localPosition, radius);
    float height = saturate((localPosition.y - _HybridSculptDetail.y) / max(1, _HybridSculptDetail.w));
    float sky = saturate(normal.y * 0.5 + 0.5);
    float thin = sqrt(saturate(thinTransmission)) * dimensionality;
    float fill = saturate(0.25 + height * 0.20 + sky * 0.35 + transmission * 0.18 + thin * 0.35 - crease * 0.25);
    float brightShadow = smoothstep(0.34, 0.50, fill);
    float3 shade = lerp(_PainterlyShadow.rgb, _PainterlyMid.rgb, brightShadow);
    float threshold = 0.24;
    float softness = max(0.025, _PainterlyPaint.z);
    float term = 1 - smoothstep(softness, softness + 0.16, abs(direct - threshold));
    float stroke = (PaintV2Patch(position, max(400, _PainterlyBrush.y)) - 0.5) * 2;
    float painted = direct + stroke * _PainterlyBrush.x * term;
    float warm = smoothstep(threshold - softness, threshold + softness, painted);
    float peak = smoothstep(0.58, 0.78, direct);
    shade = lerp(shade, _PainterlyPenumbra.rgb, warm);
    shade = lerp(shade, _PainterlyLight.rgb, peak);
    shade = lerp(shade, _PainterlyShadow.rgb, crease * (1 - warm * 0.85));
    float rim = thin * pow(saturate(dot(ray, light)), 3) * transmission;
    return lerp(shade, _PainterlyLight.rgb, rim * 0.15);
}

// The legacy integrator declaration requires a one-position light function even when the custom layer shader is selected.
float3 PaintV2Light(float3 position)
{
    return PaintV2Color(position, normalize(position - _HybridCamera.xyz), 0);
}

// Apply custom art lighting only after collecting the visible optical layer, with no micro-light probes in the ray loop.
float3 PaintV2LayerShade(float3 position, float3 ray, float transmission)
{
    return PainterlyFinishSurface(PaintV2Color(position, ray, transmission), position);
}

#endif
