#ifndef CLOUD_COMIC_LIGHTING_INCLUDED
#define CLOUD_COMIC_LIGHTING_INCLUDED

// Two normal scales keep the light boundary attached to large cloudlets, with restrained detail inside each color family.
float3 ComicCloudLight(float3 position)
{
    float3 lightDirection = normalize(_HybridLightDirection.xyz);
    float3 broad = PainterlyFieldNormal(position, 230);
    float3 meso = SurfaceRefinementNormal(position, 48, 0.65);
    float3 fine = SurfaceRefinementNormal(position, 18, 0);
    float3 keyNormal = normalize(lerp(broad, meso, 0.38));
    float transmission = SurfaceRefinementSun(position, meso);
    float facing = dot(keyNormal, lightDirection);
    float relief = dot(meso - broad, lightDirection);
    float shadowForm = saturate(0.28 + broad.y * 0.12 + relief * 0.25);
    float3 shadow = lerp(_PainterlyShadow.rgb * 0.86, _PainterlyMid.rgb, shadowForm);
    // A narrow but continuous terminator makes warm caps and blue bodies, rather than wrapping gray light around every bump.
    float direct = saturate(facing) * transmission;
    float transition = smoothstep(0.12, 0.34, direct);
    float cap = smoothstep(0.24, 0.47, direct);
    float3 shade = lerp(shadow, _PainterlyPenumbra.rgb, transition);
    float capForm = 0.70 + 0.30 * smoothstep(0.2, 0.88, direct);
    // Resolved density gradients add lit tissue within the cream family without breaking the broad blue shadow into colored dots.
    capForm *= clamp(0.94 + dot(fine - meso, lightDirection) * 0.32, 0.72, 1.10);
    float3 warm = _PainterlyLight.rgb * capForm;
    shade = lerp(shade, warm, cap);
    float textureLight = clamp(relief * 0.27, -0.08, 0.08);
    return shade * (1 + textureLight);
}

#endif
