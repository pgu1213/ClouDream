#ifndef CLOUDREAM_COLOR_RAMP_HLSL
#define CLOUDREAM_COLOR_RAMP_HLSL

#include "CloudCommon.hlsl"

// ============================================================================
// ClouDream 4-Zone Painterly Lighting Ramp, Backlit SSS & Aerial Haze Library
// Calibrated for zero muddy grey shadows, luminous cerulean-cyan undersides,
// warm cream-ivory sunlit crests, peach-apricot terminator bounce, and
// radiant golden-cream backlit silver lining.
// ============================================================================

// Dual-lobe Henyey-Greenstein phase function normalized for stylized cloud scattering
float CloudHenyeyGreenstein(float cosTheta, float g)
{
    float g2 = g * g;
    float denom = max(1e-4, 1.0 + g2 - 2.0 * g * cosTheta);
    return (1.0 - g2) / (4.0 * 3.14159265 * pow(denom, 1.5));
}

float CloudDualLobePhase(float cosTheta, float gForward)
{
    float forwardSharp = CloudHenyeyGreenstein(cosTheta, clamp(gForward, 0.1, 0.92));
    float forwardBroad = CloudHenyeyGreenstein(cosTheta, 0.25);
    float backScatter  = CloudHenyeyGreenstein(cosTheta, -0.25);
    return lerp(forwardBroad, forwardSharp, 0.72) * 0.88 + backScatter * 0.12;
}

// Chroma-preserving saturation lift to guarantee shadows stay vibrant cerulean-cyan (never grey)
float3 CloudBoostChroma(float3 color, float boost)
{
    float luma = dot(color, float3(0.2126, 0.7152, 0.0722));
    return max(0.0, lerp(luma.xxx, color, 1.0 + boost));
}

// Evaluates stylized sky gradient for aerial perspective blending (both above & below horizon!)
float3 EvaluateStylizedSkyGradient(float3 viewDirWS)
{
    float up = saturate(viewDirWS.y);
    float down = saturate(-viewDirWS.y);
    float horizonFactor = pow(1.0 - up, 2.3);
    float midFactor = smoothstep(0.0, 0.52, up);
    float3 sky = lerp(_ClouDreamSkyMidColor.rgb, _ClouDreamSkyZenithColor.rgb, midFactor);
    sky = lerp(sky, _ClouDreamSkyHorizonColor.rgb, horizonFactor);

    // Looking below horizon through lower-deck rifts reveals rich cerulean sky-blue underneath!
    sky = lerp(sky, _ClouDreamSkyMidColor.rgb, saturate(down * 2.2));

    // Tight warm sun corona glow (avoid bleaching cerulean sky b* away from the sun disc!)
    float3 sunDir = normalize(_ClouDreamSunDir.xyz);
    float sunDot = saturate(dot(viewDirWS, sunDir));
    float corona = pow(sunDot, 12.0) * 0.16 + pow(sunDot, 36.0) * 0.36;
    sky += _ClouDreamSunCoronaColor.rgb * corona * 0.24;
    return sky;
}

// Applies distance + altitude-aware aqua-cyan aerial perspective haze (exposure-matched!)
float3 ApplyCloudAerialHaze(float3 cloudColor, float distanceMeters, float worldY, float3 viewDirWS)
{
    float startDist = _ClouDreamHazeParams.x;
    float endDist   = _ClouDreamHazeParams.y;
    float heightFalloff = _ClouDreamHazeParams.z;
    float maxBlend  = _ClouDreamHazeParams.w;

    float distT = saturate((distanceMeters - startDist) / max(1.0, endDist - startDist));
    // Exponential-smooth curve preserves crisp foreground contrast while melting distant towers into aqua horizon
    float distHaze = 1.0 - exp(-distT * distT * 2.05);

    // Higher altitudes have slightly clearer air than near the lower cloud deck
    float altDelta = max(0.0, worldY - _ClouDreamStrataAltitudes.x);
    float heightAtten = lerp(0.62, 1.0, exp(-altDelta * heightFalloff));

    float hazeFactor = saturate(distHaze * heightAtten) * maxBlend;

    // Blend toward horizon aqua haze slightly warmed toward the sun, scaled cleanly to exposureOutputScale
    float3 sunDir = normalize(_ClouDreamSunDir.xyz);
    float sunAlign = pow(saturate(dot(viewDirWS, sunDir)), 3.5);
    float3 hazeTarget = lerp(_ClouDreamHorizonHazeColor.rgb, _ClouDreamSunCoronaColor.rgb * 0.92, sunAlign * 0.28);
    hazeTarget *= _ClouDreamThicknessParams.w;

    return lerp(cloudColor, hazeTarget, hazeFactor);
}

// Master 4-Zone Painterly Cloud Lighting Evaluation with Directional Lobe Self-Shadowing
float3 EvaluatePainterlyCloudLightingShadowed(
    float3 normalWS,
    float3 viewDirWS,
    float3 sunDirWS,
    float creviceAO,
    float heightGrad,
    float sunThickness,
    float silhouetteRim,
    float warmthOffset,
    float directSunShadow)
{
    float ndotl = dot(normalWS, sunDirWS);

    // Sculpted 3/4 cross-lit wrapped diffuse + directional SDF cast shadows from upper/front cauliflower puffs!
    float halfLambert = ndotl * 0.5 + 0.5;
    float crownLift = (heightGrad - 0.35) * 0.14;
    float sunlitCrownGuard = 1.0 - saturate(ndotl) * 0.55;
    float thicknessShadow = smoothstep(0.35, 0.96, sunThickness) * 0.14 * sunlitCrownGuard;
    float creviceDrop = (1.0 - creviceAO) * 0.24 * _ClouDreamAoParams.x * sunlitCrownGuard;
    // Directional lobe self-shadow carves crisp cerulean pockets under overhanging sunlit puffs!
    float castShadowDrop = saturate(directSunShadow) * 0.36;
    float lightSignal = saturate(halfLambert + crownLift - creviceDrop - thicknessShadow - castShadowDrop);

    // Crisp painterly tonal break between bold warm cream-ivory sunlit puff clusters & luminous cerulean-cyan shadow
    float termOffset = _ClouDreamRampParams.x;
    float termWidth  = max(0.04, _ClouDreamRampParams.y);
    float softness   = max(0.04, _ClouDreamRampParams.z);
    float shadowSat  = _ClouDreamRampParams.w;

    float litCenter = 0.50 + termOffset;
    float litMask = smoothstep(litCenter - softness, litCenter + softness, lightSignal);
    // Crisp gouache S-curve gives unmistakable 40-55% warm cream sunlit faces vs lush cyan shadow pockets!
    litMask = lerp(litMask, smoothstep(0.10, 0.90, litMask), 0.62);

    // Shadow zone: deep saturated aqua-teal crevice AO -> luminous cerulean-turquoise shadow body
    float shadowDepth = saturate(creviceAO * (1.0 - directSunShadow * 0.28));
    float aoBlend = saturate(pow(shadowDepth, 0.85));
    float3 shadowColor = lerp(_ClouDreamCreviceAoColor.rgb, _ClouDreamShadowBodyColor.rgb, aoBlend);

    // Upward turquoise-aqua bounce light from the sunlit lower cloud floor on undersides
    float undersideMask = saturate(-normalWS.y * 0.65 + 0.35) * (1.0 - litMask * 0.85);
    shadowColor = lerp(shadowColor, _ClouDreamLowerBounceColor.rgb, undersideMask * _ClouDreamAoParams.z * (0.35 + 0.65 * creviceAO));

    // Guarantee luminous cyan-teal shadow chroma (C* >= 15, zero grey muddiness!)
    shadowColor = CloudBoostChroma(shadowColor, shadowSat);

    // Sunlit zone: bold luminous warm cream-ivory crest with delicate warm peach inner creases (lifts cleanly above L*>=89!)
    float peakHighlight = saturate(ndotl * 0.72 + 0.28) * saturate(0.55 + 0.45 * heightGrad);
    float3 sunlitColor = _ClouDreamSunlitCrestColor.rgb * lerp(1.05, 1.20, peakHighlight);
    sunlitColor = lerp(_ClouDreamTerminatorColor.rgb * 1.04, sunlitColor, saturate(0.52 + 0.48 * creviceAO));

    // Subtle per-tower temperature variation
    sunlitColor *= float3(1.0 + warmthOffset * 0.02, 1.0, 1.0 - warmthOffset * 0.025);

    // Route shadow -> sunlit transition cleanly THROUGH bright warm peach-apricot terminator bell curve
    float termDist = (lightSignal - litCenter) / termWidth;
    float terminatorBell = exp(-termDist * termDist * 2.8) * saturate(0.35 + 0.65 * creviceAO);

    float3 baseColor = lerp(shadowColor, sunlitColor, litMask);
    baseColor = lerp(baseColor, _ClouDreamTerminatorColor.rgb * 1.12, terminatorBell * 0.65);

    // Gentle sky-fill ambient lift on deep crevices so shadows stay luminous & breathable
    baseColor += _ClouDreamShadowBodyColor.rgb * _ClouDreamAoParams.w * (0.25 + 0.75 * (1.0 - litMask));

    // Backlit Golden-Cream Silver Lining & Forward-Scattering SSS
    float cosTheta = dot(viewDirWS, sunDirWS);
    float phaseForward = CloudDualLobePhase(cosTheta, _ClouDreamBacklitParams.y);
    float sunAlign = saturate(cosTheta * 0.5 + 0.5);
    float strongBacklight = pow(saturate(cosTheta), 2.1);

    // Optical transmission through thin outer cauliflower puffs toward sun
    float transmission = exp(-max(0.0, sunThickness) * _ClouDreamThicknessParams.y * 2.2);

    // Grazing Fresnel rim along cloud edges facing the sun
    float ndotv = saturate(dot(normalWS, -viewDirWS));
    float fresnelRim = pow(1.0 - ndotv, max(0.8, _ClouDreamBacklitParams.z));
    float rimMask = saturate(fresnelRim * 0.92 + silhouetteRim * 0.65);

    // Combine edge-confined warm forward-scattering glow + radiant golden-cream silver-lining
    // (Confining sssEnergy to thin outer rims keeps shaded tower faces pure sculpted cerulean-cyan!)
    float sssEnergy = pow(transmission, 2.0) * (0.12 + 0.88 * rimMask) * (0.20 + 0.80 * sunAlign) * _ClouDreamThicknessParams.z * 0.55;
    float silverLining = rimMask * (0.24 + 0.76 * transmission) * (0.18 + 1.65 * strongBacklight + phaseForward * 1.75);
    float totalBacklit = (silverLining + sssEnergy * (0.28 + 0.72 * strongBacklight)) * _ClouDreamBacklitParams.x;

    // HDR Bloom boost specifically on sun-aligned glowing crowns (like Ref Image 2 right tower!)
    float bloomBoost = 1.0 + _ClouDreamBacklitParams.w * strongBacklight * rimMask * transmission;
    float3 backlitGlow = _ClouDreamBacklitRimColor.rgb * totalBacklit * bloomBoost;

    // Modulate slightly by sun color, then scale into pre-exposed HDRP output space
    float3 sunTint = lerp(float3(1.0, 1.0, 1.0), _ClouDreamSunColor.rgb, 0.35);
    float3 finalColor = (baseColor * sunTint + backlitGlow) * _ClouDreamThicknessParams.w;

    return max(0.0, finalColor);
}

// Backwards-compatible 8-argument overload (used by Impostors & Strata shaders)
float3 EvaluatePainterlyCloudLighting(
    float3 normalWS,
    float3 viewDirWS,
    float3 sunDirWS,
    float creviceAO,
    float heightGrad,
    float sunThickness,
    float silhouetteRim,
    float warmthOffset)
{
    return EvaluatePainterlyCloudLightingShadowed(
        normalWS, viewDirWS, sunDirWS, creviceAO, heightGrad,
        sunThickness, silhouetteRim, warmthOffset, 0.0);
}

#endif // CLOUDREAM_COLOR_RAMP_HLSL
