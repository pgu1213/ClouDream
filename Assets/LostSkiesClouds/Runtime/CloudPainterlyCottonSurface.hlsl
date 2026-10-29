#ifndef CLOUD_PAINTERLY_COTTON_SURFACE_INCLUDED
#define CLOUD_PAINTERLY_COTTON_SURFACE_INCLUDED

// Independent studies may provide a density-based lighting function; the existing study keeps its original default.
#ifndef CLOUD_COTTON_LIGHT_FUNCTION
#define CLOUD_COTTON_LIGHT_FUNCTION PainterlyLayeredLight
#endif

// A custom density field declares its maximum outward displacement so empty-space skipping remains conservative.
#ifndef CLOUD_COTTON_BOUNDARY_GUARD
#define CLOUD_COTTON_BOUNDARY_GUARD (_PainterlyBody.z * 1.2 + _PainterlyBody.y * 2)
#endif

#ifndef CLOUD_COTTON_RAY_FUNCTION
#define CLOUD_COTTON_RAY_FUNCTION PainterlyCottonSurface
#endif

// Integrate the complete ray interval of the existing cloud bounds. RGB is premultiplied radiance, alpha is transmission.
float4 PainterlyCottonSurface(float3 start, float3 ray, float sceneLimit, out float firstHit, out float thickness)
{
    float step = clamp(_PainterlyBody.y * 0.35, 8, 18);
    int count = clamp((int)_PainterlyBodyDetail.w, 24, 256);
    float transmission = 1;
    float3 weightedPosition = 0;
    firstHit = 1000000;
    thickness = 0;
    float travelled = 0;
    float guard = CLOUD_COTTON_BOUNDARY_GUARD;
    [loop]
    for (int index = 0; index < count; index++)
    {
        if (travelled >= sceneLimit || transmission < 0.005)
        {
            break;
        }
        float3 probe = start + ray * travelled;
        float baseField = HybridBaseField(probe).x;
        if (baseField > guard + 20)
        {
            // Outside the baked field domain, its empty sentinel is not a usable distance bound.
            float emptyStep = 125;
            if (baseField < 30000)
            {
                emptyStep = clamp((baseField - guard) * 0.65, 20, 500);
            }
            travelled += min(emptyStep, sceneLimit - travelled);
            continue;
        }
        float distance = travelled + step * 0.5;
        if (distance > sceneLimit)
        {
            break;
        }
        float3 position = start + ray * distance;
        float field = PainterlyCottonField(position);
        float density = PainterlyCottonDensity(field);
        if (density < 0.0001)
        {
            travelled += max(step, min(45, field * 0.25));
            continue;
        }
        density *= max(0, _HybridEnvironment.x * _HybridEnvironment.y * _SkyPlacement.w);
        float attenuation = exp(-density * step * _PainterlyBody.w);
        float weight = transmission * (1 - attenuation);
        weightedPosition += position * weight;
        thickness += density * step;
        if (firstHit > 500000 && density > 0.001)
        {
            firstHit = distance;
        }
        transmission *= attenuation;
        travelled += step;
    }
    float opacity = 1 - transmission;
    if (opacity < 0.002)
    {
        return float4(0, 0, 0, 1);
    }

    // A continuous weighted position avoids shading jumps when the first non-empty sample changes during motion.
    float3 position = weightedPosition / opacity;
    float3 normal = PainterlyCottonNormal(position);
    float field = PainterlyCottonField(position);
    position -= normal * clamp(field, -_PainterlyBody.y, _PainterlyBody.y);
    float3 shade = CLOUD_COTTON_LIGHT_FUNCTION(position);
    float3 lightDirection = normalize(_HybridLightDirection.xyz);
    float forward = 0.25 + 0.75 * pow(saturate(dot(ray, lightDirection) * 0.5 + 0.5), 2);
    float thin = sqrt(saturate(transmission));
    // Short light-path transmission supplies soft skin illumination even when the full viewing ray is opaque.
    float firstDensity = PainterlyCottonDensity(PainterlyCottonField(position + lightDirection * 40));
    float secondDensity = PainterlyCottonDensity(PainterlyCottonField(position + lightDirection * 120));
    float lightTransmission = exp(-(firstDensity * 40 + secondDensity * 80) * _PainterlyBody.w);
    float sunFacing = saturate(dot(normal, lightDirection) * 0.5 + 0.5);
    float scattering = forward * (thin + lightTransmission * sunFacing * 0.4) * _PainterlyBodyDetail.z;
    shade = lerp(shade, _PainterlyLight.rgb, saturate(scattering));
    shade = PainterlyFinishSurface(shade, position);
    return float4(shade * opacity, transmission);
}

struct PainterlyCottonOutput
{
    float4 light : SV_Target0;
    float2 depth : SV_Target1;
};

// The scissored screen triangle covers every ray through the cloud, avoiding expanded-mesh folds and cracks.
PainterlyCottonOutput PainterlyCottonBoundsFragment(Varyings input)
{
    float2 uv = input.positionCS.xy * _HybridOutputSize.zw;
    float3 ray = HybridRay(uv);
    float start;
    float end;
    if (!HybridRayBounds(ray, start, end))
    {
        discard;
    }
    end = min(end, HybridSceneDistance(uv, ray));
    clip(end - start);
    float hit;
    float thickness;
    float4 result = CLOUD_COTTON_RAY_FUNCTION(_HybridCamera.xyz + ray * start, ray, end - start, hit, thickness);
    clip(0.998 - result.a);
    PainterlyCottonOutput output;
    output.light = result;
    output.depth = float2(start + hit, thickness);
    return output;
}

#endif
