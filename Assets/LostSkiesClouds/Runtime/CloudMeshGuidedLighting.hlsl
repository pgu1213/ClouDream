#ifndef CLOUD_MESH_GUIDED_LIGHTING_INCLUDED
#define CLOUD_MESH_GUIDED_LIGHTING_INCLUDED

// Integrate the generated volume towards the light. Increasing probe spacing approximates a soft extended source.
float MeshGuidedSunTransmission(float3 position, float3 normal)
{
    float3 direction = normalize(_HybridLightDirection.xyz);
    float opticalDepth = 0;
    float previousDistance = 0;
    [unroll]
    for (int index = 0; index < 10; index++)
    {
        float distance = 35 + index * 45 + index * index * 22;
        float3 probe = position + normal * 65 + direction * distance;
        float field = HybridBaseField(probe).x;
        float cone = 35 + distance * 0.07;
        float density = 1 - smoothstep(-cone, cone, field);
        opticalDepth += density * (distance - previousDistance);
        previousDistance = distance;
    }
    return exp(-opticalDepth * 0.0018);
}

// Use broad volume relief for quiet shadow planes and preserve the generated medium lobes in direct light.
float3 MeshGuidedLayeredLight(float3 position)
{
    float3 lightDirection = normalize(_HybridLightDirection.xyz);
    float3 broad = PainterlyFieldNormal(position, 230);
    float3 meso = PainterlyFieldNormal(position, 65);
    float3 normal = normalize(lerp(broad, meso, 0.42));
    float facing = dot(normal, lightDirection);
    float upward = saturate(broad.y * 0.5 + 0.5);
    float sky = PainterlySkyVisibility(position, broad);
    float transmission = MeshGuidedSunTransmission(position, meso);
    float wrapped = saturate((facing + 0.42) / 1.42);
    float direct = wrapped * transmission;

    float shadowForm = saturate(0.18 + sky * 0.22 + upward * 0.18 + facing * 0.13);
    float3 deep = _PainterlyShadow.rgb * float3(0.82, 0.89, 0.94);
    float3 shade = lerp(deep, _PainterlyMid.rgb, shadowForm);
    float penumbra = smoothstep(0.12, 0.72, direct);
    float highlight = smoothstep(0.56, 0.98, direct);
    shade = lerp(shade, _PainterlyPenumbra.rgb, penumbra);
    shade = lerp(shade, _PainterlyLight.rgb, highlight);

    float3 view = normalize(_HybridCamera.xyz - position);
    float edge = pow(saturate(1 - abs(dot(normal, view))), 4);
    float forward = pow(saturate(dot(-lightDirection, view)), 3);
    float rim = edge * forward * lerp(0.22, 0.65, transmission);
    return lerp(shade, _PainterlyLight.rgb, rim);
}

#endif
