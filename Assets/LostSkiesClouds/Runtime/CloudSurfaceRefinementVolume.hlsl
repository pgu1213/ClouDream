#ifndef CLOUD_SURFACE_REFINEMENT_VOLUME_INCLUDED
#define CLOUD_SURFACE_REFINEMENT_VOLUME_INCLUDED

#ifndef CLOUD_SURFACE_LAYER_LIGHT
#define CLOUD_SURFACE_LAYER_LIGHT SurfaceRefinementLight
#endif

#ifndef CLOUD_SURFACE_LAYER_SHADE
#define CLOUD_SURFACE_LAYER_SHADE SurfaceRefinementLayerLight
#endif

#ifndef CLOUD_SURFACE_SAFE_STEP
#define CLOUD_SURFACE_SAFE_STEP(value) (value)
#endif

#ifndef CLOUD_SURFACE_RAY_MULTIPLIER
#define CLOUD_SURFACE_RAY_MULTIPLIER 1
#endif

#ifndef CLOUD_SURFACE_MAX_SAMPLES
#define CLOUD_SURFACE_MAX_SAMPLES 256
#endif

// Shade the visible boundary of one optical layer; sparse layers use their own density-weighted position.
float3 SurfaceRefinementLayerLight(float3 position, float3 ray, float localTransmission)
{
    float3 normal = PainterlyCottonNormal(position);
    float field = PainterlyCottonField(position);
    position -= normal * clamp(field, -_PainterlyBody.y, _PainterlyBody.y);
    float3 shade = CLOUD_SURFACE_LAYER_LIGHT(position);
    float3 lightDirection = normalize(_HybridLightDirection.xyz);
    float forward = 0.25 + 0.75 * pow(saturate(dot(ray, lightDirection) * 0.5 + 0.5), 2);
    float firstDensity = PainterlyCottonDensity(PainterlyCottonField(position + lightDirection * 40));
    float secondDensity = PainterlyCottonDensity(PainterlyCottonField(position + lightDirection * 120));
    float lightTransmission = exp(-(firstDensity * 40 + secondDensity * 80) * _PainterlyBody.w);
    float sunFacing = saturate(dot(normal, lightDirection) * 0.5 + 0.5);
    float scatter = forward * (sqrt(saturate(localTransmission)) + lightTransmission * sunFacing * 0.4)
        * _PainterlyBodyDetail.z;
    shade = lerp(shade, _PainterlyLight.rgb, saturate(scatter));
    return PainterlyFinishSurface(shade, position);
}

// Collect optical strata first and shade them afterwards, keeping the light-probe loop outside the ray loop.
float4 SurfaceRefinementRay(float3 start, float3 ray, float sceneLimit, out float firstHit, out float thickness)
{
    float4 moments[4];
    float4 surfaces[4];
    float entries[4];
    [unroll]
    for (int layer = 0; layer < 4; layer++)
    {
        moments[layer] = 0;
        surfaces[layer] = 0;
        entries[layer] = 1;
    }
    float step = clamp(_PainterlyBody.y * 0.35, 8, 18);
    int budget = clamp((int)_PainterlyBodyDetail.w * CLOUD_SURFACE_RAY_MULTIPLIER, 24, CLOUD_SURFACE_MAX_SAMPLES);
    float transmission = 1;
    float travelled = 0;
    int active = 0;
    float previousField = 60000;
    float previousDistance = 0;
    firstHit = 1000000;
    thickness = 0;
    float guard = CLOUD_COTTON_BOUNDARY_GUARD;
    [loop]
    for (int index = 0; index < budget; index++)
    {
        if (travelled >= sceneLimit || transmission < 0.005)
        {
            break;
        }
        float3 probe = start + ray * travelled;
        float baseField = HybridBaseField(probe).x;
        if (baseField > guard + 20)
        {
            if (moments[active].w > 0 && active < 3)
            {
                active++;
                entries[active] = transmission;
            }
            float emptyStep = 125;
            if (baseField < 30000)
            {
                emptyStep = clamp(CLOUD_SURFACE_SAFE_STEP(baseField - guard) * 0.65, 20, 500);
            }
            previousField = baseField;
            previousDistance = travelled;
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
            if (moments[active].w > 0 && active < 3)
            {
                active++;
                entries[active] = transmission;
            }
            previousField = field;
            previousDistance = distance;
            travelled += max(step, min(45, CLOUD_SURFACE_SAFE_STEP(field) * 0.25));
            continue;
        }
        if (surfaces[active].w < 0.5 && field <= 0)
        {
            float low = previousDistance;
            float high = distance;
            if (previousField > 0)
            {
                // Interpolate the actual front boundary instead of taking a frame-dependent first occupied sample.
                [loop]
                for (int root = 0; root < 5; root++)
                {
                    float middle = (low + high) * 0.5;
                    if (PainterlyCottonField(start + ray * middle) > 0)
                    {
                        low = middle;
                    }
                    else
                    {
                        high = middle;
                    }
                }
            }
            surfaces[active] = float4(start + ray * high, 1);
        }
        density *= max(0, _HybridEnvironment.x * _HybridEnvironment.y * _SkyPlacement.w);
        float attenuation = exp(-density * step * _PainterlyBody.w);
        float weight = transmission * (1 - attenuation);
        moments[active] += float4(position * weight, weight);
        thickness += density * step;
        if (firstHit > 500000 && density > 0.001)
        {
            firstHit = distance;
        }
        transmission *= attenuation;
        previousField = field;
        previousDistance = distance;
        travelled += step;
    }
    float3 radiance = 0;
    [loop]
    for (int layer = 0; layer <= active; layer++)
    {
        float weight = moments[layer].w;
        if (weight <= 0.00001)
        {
            continue;
        }
        float3 position = moments[layer].xyz / weight;
        if (surfaces[layer].w > 0.5)
        {
            position = surfaces[layer].xyz;
        }
        float localTransmission = saturate(1 - weight / max(0.00001, entries[layer]));
        radiance += CLOUD_SURFACE_LAYER_SHADE(position, ray, localTransmission) * weight;
    }
    return float4(radiance, transmission);
}

#endif
