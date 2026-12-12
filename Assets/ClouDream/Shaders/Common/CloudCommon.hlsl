#ifndef CLOUDREAM_COMMON_HLSL
#define CLOUDREAM_COMMON_HLSL

// ============================================================================
// ClouDream Shared HLSL Common Definitions & HDRP 17.7.0 Coordinate Utilities
// Owned by @architect | Shared by Cumulus, Lower Deck, Cirrus, and Sky shaders
// ============================================================================

struct CloudLobeGPU
{
    float4 positionRadius;      // xyz = local normalized center in [-1, 1], w = normalized radius
    float4 invScaleSmoothness;  // xyz = inverse ellipsoid scale (1/sx, 1/sy, 1/sz), w = smooth-min k
};

struct CloudTowerGPU
{
    float4 positionScale;       // xyz = absolute world position, w = reference radius
    float4 boundsExtentYaw;     // xyz = world-space bounding half-extents, w = yaw radians
    float4 shearAndSeed;        // xy = horizontal wind shear XZ, z = per-tower seed, w = base flatness
    float4 visualParams;        // x = densityScale, y = detailAmp, z = lodBlend [0..2], w = cameraDist
    uint   lobeStart;
    uint   lobeCount;
    uint   archetypeIndex;
    uint   flags;
};

// Shared Global Uniforms (populated by CloudLightingProfile & CloudRendererManager)
float4 _ClouDreamSunDir;            // xyz = normalized dir toward sun, w = sun intensity
float4 _ClouDreamSunColor;
float4 _ClouDreamSunCoronaColor;
float4 _ClouDreamSkyZenithColor;
float4 _ClouDreamSkyMidColor;
float4 _ClouDreamSkyHorizonColor;
float4 _ClouDreamHorizonHazeColor;
float4 _ClouDreamHazeParams;        // x = startDist, y = endDist, z = heightFalloff, w = maxHazeBlend
float4 _ClouDreamWindParams;        // xyz = windDir * windSpeed, w = morphTime
float4 _ClouDreamStrataAltitudes;   // x = lowerDeck, y = cumulusMin, z = cumulusMax, w = cirrus

// 4-Zone Painterly Ramp Uniforms
float4 _ClouDreamSunlitCrestColor;
float4 _ClouDreamTerminatorColor;
float4 _ClouDreamShadowBodyColor;
float4 _ClouDreamCreviceAoColor;
float4 _ClouDreamLowerBounceColor;
float4 _ClouDreamRampParams;        // x = termOffset, y = termWidth, z = stepSoftness, w = shadowSatBoost
float4 _ClouDreamAoParams;          // x = aoStrength, y = aoRadius, z = lowerBounceStrength, w = ambientLift

// Backlit SSS & Silver Lining Uniforms
float4 _ClouDreamBacklitRimColor;
float4 _ClouDreamBacklitParams;     // x = intensity, y = phaseG, z = rimSharpness, w = hdrBloomBoost
float4 _ClouDreamThicknessParams;   // x = probeDist, y = thicknessScale, z = forwardScatterBoost, w = exposureOutputScale

// Strata Palette Uniforms (for Lower Cloud Floor & Upper Cirrus shaders)
float4 _ClouDreamLowerDeckTopColor;
float4 _ClouDreamLowerDeckShadowColor;
float4 _ClouDreamLowerDeckEdgeColor;
float4 _ClouDreamCirrusBaseColor;
float4 _ClouDreamCirrusSunTintColor;
float4 _ClouDreamCirrusShadowTintColor;

// Interior Fly-Through Mist Uniforms
float4 _ClouDreamInteriorMistColor;
float4 _ClouDreamInteriorMistSunTint;
float4 _ClouDreamInteriorMistParams; // x = mistFactor, y = maxAlpha, z = sunGlow, w = unused

// Cumulus Marching & LOD Uniforms
float4 _ClouDreamMarchParams;       // x = maxSteps, y = refineSteps, z = stepRelaxation, w = edgeSoftness
float4 _ClouDreamDetailParams;      // x = detailAmp, y = macroFreq, z = fineFreq, w = brushErosion
float4 _ClouDreamSurfaceParams;     // x = normalSmooth, y = sdfSmoothScale, z = lod0Dist, w = lod1Dist
float4 _ClouDreamLodParams;         // x = lod0Dist, y = lod1Dist, z = maxDist, w = lodTransitionWidth
float4 _ClouDreamImpostorAtlasParams; // x = archetypeCount, y = azimuthCount, z = elevationCount, w = hasBakedAtlas

// ----------------------------------------------------------------------------
// Coordinate & Rotation Helpers
// ----------------------------------------------------------------------------

float3 CloudRotateY(float3 v, float angleRad)
{
    float s, c;
    sincos(angleRad, s, c);
    return float3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z);
}

float3 CloudInverseRotateY(float3 v, float angleRad)
{
    float s, c;
    sincos(angleRad, s, c);
    return float3(c * v.x - s * v.z, v.y, s * v.x + c * v.z);
}

// Converts an absolute world-space position into HDRP camera-relative space (RWS)
float3 CloudAbsoluteToRWS(float3 absPosWS)
{
#if defined(SHADEROPTIONS_CAMERA_RELATIVE_RENDERING) && (SHADEROPTIONS_CAMERA_RELATIVE_RENDERING != 0)
    return absPosWS - _WorldSpaceCameraPos.xyz;
#else
    return absPosWS;
#endif
}

// Ray vs Axis-Aligned Box intersection in local box space [-boxExtents, +boxExtents]
// Returns float2(tEnter, tExit). Miss if tEnter > tExit or tExit < 0.
float2 CloudRayBoxIntersect(float3 rayOrigin, float3 rayDir, float3 boxExtents)
{
    float3 invDir = 1.0 / (abs(rayDir) < 1e-6 ? (rayDir >= 0.0 ? 1e-6 : -1e-6) : rayDir);
    float3 t0 = (-boxExtents - rayOrigin) * invDir;
    float3 t1 = ( boxExtents - rayOrigin) * invDir;
    float3 tMin = min(t0, t1);
    float3 tMax = max(t0, t1);
    float tEnter = max(max(tMin.x, tMin.y), tMin.z);
    float tExit  = min(min(tMax.x, tMax.y), tMax.z);
    return float2(tEnter, tExit);
}

// Unpacks per-tower warmth variation stored in bits 8..15 of CloudTowerGPU.flags
float CloudUnpackWarmthOffset(uint flags)
{
    uint byteVal = (flags >> 8) & 0xFFu;
    return ((float)byteVal / 255.0) * 2.0 - 1.0;
}

#endif // CLOUDREAM_COMMON_HLSL
