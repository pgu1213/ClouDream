#ifndef CLOUD_PAINTERLY_RELIEF_INCLUDED
#define CLOUD_PAINTERLY_RELIEF_INCLUDED

// x: enabled relief strength, y: meso normal radius metres, z: cavity strength, w: penumbra softness.
// Coarse and meso probes use the actual formation; subvoxel wrinkles only bend the normal.
// No color noise or screen-space random values are used.
float4 _PainterlyReliefSettings;
float4 _PainterlyPenumbra;

#include "CloudPainterlyDensity.hlsl"

// Two stretched 3D frequencies create small connected folds rather than round color spots.
float PainterlyWrinkleField(float3 position, float period)
{
    float3 coordinate = position / float3(period, period * 1.2, period * 0.94);
    float first = _SculptNoise.SampleLevel(sampler_linear_repeat, coordinate + 0.217, 1.5).r;
    float3 crossed = float3(coordinate.y + coordinate.x * 0.37, coordinate.z * 0.91, coordinate.x - coordinate.y * 0.23);
    float second = _SculptNoise.SampleLevel(sampler_linear_repeat, crossed * 1.73 + 0.613, 2).r;
    return first * 0.5 + second * 0.5;
}

// The tangent gradient changes diffuse relief only; silhouettes, density and cavity probes keep the existing geometry.
float3 PainterlyWrinkleNormal(float3 position, float3 normal)
{
    float period = max(50, _PainterlyMicro.x * 0.20);
    float epsilon = period * 0.02;
    float4 values = float4(
        PainterlyWrinkleField(position + float3(1, -1, -1) * epsilon, period),
        PainterlyWrinkleField(position + float3(-1, -1, 1) * epsilon, period),
        PainterlyWrinkleField(position + float3(-1, 1, -1) * epsilon, period),
        PainterlyWrinkleField(position + float3(1, 1, 1) * epsilon, period));
    float3 gradient = float3(values.x - values.y - values.z + values.w,
        -values.x - values.y + values.z + values.w, -values.x + values.y - values.z + values.w);
    gradient *= 0.25 / 0.02;
    gradient -= normal * dot(gradient, normal);
    // Fade folds that are smaller than two output pixels so distant motion cannot turn them into crawling speckles.
    float footprint = length(position - _HybridCamera.xyz) * 2 * length(_HybridUp.xyz) / max(1, _HybridOutputSize.y);
    float resolved = smoothstep(0.55, 1.2, period * 0.25 / max(1, footprint * 2));
    return normalize(normal - gradient * min(0.10, _PainterlyMicro.y * 0.9) * resolved);
}

// Probe neighboring surface layers along the formation normal to distinguish connected folds and open crests.
float PainterlyFormationCavity(float3 position, float3 normal)
{
    float occlusion = 0;
    [unroll]
    for (int index = 0; index < 3; index++)
    {
        float distance = 120;
        float weight = 0.5;
        if (index == 1)
        {
            distance = 260;
            weight = 0.3;
        }
        else if (index == 2)
        {
            distance = 620;
            weight = 0.2;
        }
        float field = HybridBaseField(position + normal * distance).x;
        occlusion += saturate((distance - field - 30) / distance) * weight;
    }
    return saturate(occlusion * _PainterlyReliefSettings.z);
}

// Approximate a broad light source with widening formation probes. The shadow stays on the geometry as the camera moves.
float PainterlyFormationSunVisibility(float3 position, float3 normal)
{
    float3 direction = normalize(_HybridLightDirection.xyz);
    float visibility = 1;
    [unroll]
    for (int index = 0; index < 4; index++)
    {
        float distance = 260 + index * index * 180;
        float cone = 70 + distance * lerp(0.12, 0.27, _PainterlyReliefSettings.w);
        float field = HybridBaseField(position + normal * 100 + direction * distance).x;
        visibility = min(visibility, smoothstep(-cone * 0.7, cone, field));
    }
    return visibility;
}

// Resolve deep creases, body blue, raised blue, blue-grey penumbra and cream crests with continuous overlapping ramps.
float3 PainterlyLayeredLight(float3 position)
{
    float3 lightDirection = normalize(_HybridLightDirection.xyz);
    float3 broadNormal = PainterlyFieldNormal(position, max(100, _PainterlyShadowShape.y));
    float3 mesoNormal = PainterlyFieldNormal(position, max(40, _PainterlyReliefSettings.y));
    float3 wrinkleNormal;
    if (PainterlyCottonActive())
    {
        mesoNormal = normalize(lerp(mesoNormal, PainterlyCottonNormal(position), _PainterlyBodyDetail.y));
        wrinkleNormal = mesoNormal;
    }
    else
    {
        wrinkleNormal = PainterlyWrinkleNormal(position, mesoNormal);
    }
    float3 keyNormal = normalize(lerp(broadNormal, mesoNormal, 0.50));

    float sky = PainterlySkyVisibility(position, broadNormal);
    float cavity = PainterlyFormationCavity(position, mesoNormal);
    float upward = saturate(broadNormal.y * 0.5 + 0.5);
    float relief = dot(mesoNormal - broadNormal, lightDirection) * 0.22 * _PainterlyReliefSettings.x;
    relief += dot(wrinkleNormal - mesoNormal, lightDirection) * 0.35 * _PainterlyReliefSettings.x;

    // Signed local light response survives inside the blue shadow instead of being clamped to one flat color.
    float shadowCoordinate = saturate(0.28 + sky * 0.25 + upward * 0.14 + relief - cavity * 0.45);
    float3 deepShadow = _PainterlyShadow.rgb * float3(0.68, 0.66, 0.78);
    float3 blue = lerp(deepShadow, _PainterlyShadow.rgb, smoothstep(0.05, 0.48, shadowCoordinate));
    float3 raisedBlue = lerp(_PainterlyMid.rgb, _PainterlyPenumbra.rgb, 0.20);
    blue = lerp(blue, raisedBlue, smoothstep(0.34, 0.90, shadowCoordinate));
    blue *= 1 - cavity * 0.16;

    float visibility = PainterlyFormationSunVisibility(position, mesoNormal);
    float facing = dot(keyNormal, lightDirection);
    float wrapped = saturate((facing + 0.42) / 1.42);
    float direct = pow(wrapped, 0.85) * visibility;
    float softness = _PainterlyReliefSettings.w;
    float penumbra = smoothstep(0.32 - softness * 0.06, 0.83 + softness * 0.04, direct);
    float highlight = smoothstep(0.72 - softness * 0.06, 0.99, direct);

    float3 shade = lerp(blue, _PainterlyPenumbra.rgb, penumbra);
    shade = lerp(shade, _PainterlyLight.rgb, highlight);

    // A small forward-scattering rim responds to the moving viewpoint while body lighting remains world anchored.
    float3 viewDirection = normalize(_HybridCamera.xyz - position);
    float3 rimNormal = normalize(lerp(broadNormal, mesoNormal, 0.25));
    float silhouette = pow(saturate(1 - abs(dot(rimNormal, viewDirection))), 4);
    float backlight = pow(saturate(dot(-lightDirection, viewDirection)), 2);
    // A thin cloud boundary can scatter light even when the direct surface probe is occluded.
    float silver = silhouette * backlight * lerp(0.35, 1, visibility) * 0.85;
    return lerp(shade, _PainterlyLight.rgb, silver);
}

#endif
