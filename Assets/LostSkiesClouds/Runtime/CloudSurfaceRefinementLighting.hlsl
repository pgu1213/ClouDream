#ifndef CLOUD_SURFACE_REFINEMENT_LIGHTING_INCLUDED
#define CLOUD_SURFACE_REFINEMENT_LIGHTING_INCLUDED

// The sun probes the same resolved density that the camera sees, with widening probes for a soft penumbra.
float SurfaceRefinementSun(float3 position, float3 normal)
{
    float opticalDepth = 0;
    float previous = 0;
    float3 direction = normalize(_HybridLightDirection.xyz);
    [loop]
    for (int index = 0; index < 11; index++)
    {
        float distance = 28 + index * 38 + index * index * 20;
        float field = PainterlyCottonField(position + normal * 55 + direction * distance);
        float cone = 25 + distance * 0.065;
        float density = 1 - smoothstep(-cone, cone, field);
        opticalDepth += density * (distance - previous);
        previous = distance;
    }
    return exp(-opticalDepth * 0.00165);
}

// Keep quiet, connected shadow planes while the actual clustered skin supplies intermediate relief and cream crests.
float3 SurfaceRefinementLight(float3 position)
{
    if (_HybridSculptNoise.x <= 0)
    {
        return MeshGuidedLayeredLight(position);
    }
    float3 lightDirection = normalize(_HybridLightDirection.xyz);
    float3 broad = PainterlyFieldNormal(position, 230);
    float3 meso = SurfaceRefinementNormal(position, 58, 0.6);
    float3 fine = SurfaceRefinementNormal(position, 22, 1);
    float3 keyNormal = normalize(lerp(broad, meso, 0.52));
    float facing = dot(keyNormal, lightDirection);
    float upward = saturate(broad.y * 0.5 + 0.5);
    float sky = PainterlySkyVisibility(position, broad);
    float transmission = SurfaceRefinementSun(position, meso);
    float cavity = saturate((125 - HybridBaseField(position + meso * 150).x) / 150);
    float fold = dot(meso - broad, lightDirection) * 0.18;
    float shadowForm = saturate(0.24 + sky * 0.22 + upward * 0.13 + fold - cavity * 0.16);
    float3 deep = _PainterlyShadow.rgb * float3(0.78, 0.85, 0.94);
    float3 shade = lerp(deep, _PainterlyMid.rgb, shadowForm);
    float wrapped = saturate((facing + 0.42) / 1.42);
    float direct = wrapped * transmission;
    direct += dot(fine - meso, lightDirection) * 0.065 * transmission;
    float penumbra = smoothstep(0.14, 0.72, direct);
    float highlight = smoothstep(0.58, 0.97, direct);
    shade = lerp(shade, _PainterlyPenumbra.rgb, penumbra);
    shade = lerp(shade, _PainterlyLight.rgb, highlight);

    float3 view = normalize(_HybridCamera.xyz - position);
    float rim = pow(saturate(1 - abs(dot(meso, view))), 4) * pow(saturate(dot(-lightDirection, view)), 3);
    // Thin optical transmission is handled by the integrator; internal folds must not all acquire a silver outline.
    return lerp(shade, _PainterlyLight.rgb, rim * transmission * 0.12);
}

#endif
