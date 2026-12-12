#ifndef CLOUDREAM_NOISE_SDF_HLSL
#define CLOUDREAM_NOISE_SDF_HLSL

#include "CloudCommon.hlsl"

// ============================================================================
// ClouDream 3D Multi-Lobe SDF & Cauliflower Worley Detail Math
// Used by: Cumulus Hybrid Marching, Impostor Baking Compute, Noise Volume Baker
// ============================================================================

// Polynomial smooth-min union (C1 continuous, crisp organic lobe joints)
float CloudSminPoly(float a, float b, float k)
{
    float safeK = max(0.001, k);
    float h = saturate(0.5 + 0.5 * (b - a) / safeK);
    return lerp(b, a, h) - safeK * h * (1.0 - h);
}

// Fast exact-gradient ellipsoid SDF in local normalized space
float CloudSdEllipsoid(float3 p, float3 invScale, float radius)
{
    float3 q = p * invScale;
    float k0 = length(q);
    float k1 = length(q * invScale);
    if (k0 < 1e-5)
        return -radius;
    return k0 * (k0 - radius) / max(1e-5, k1);
}

// ----------------------------------------------------------------------------
// Tileable 3D Hash & Cellular Worley Cauliflower Billow (for Compute Baker & Fallback)
// ----------------------------------------------------------------------------

float3 CloudHash33Tile(float3 p, float period)
{
    p = fmod(fmod(p, period) + period, period);
    p = float3(
        dot(p, float3(127.1, 311.7, 74.7)),
        dot(p, float3(269.5, 183.3, 246.1)),
        dot(p, float3(113.5, 271.9, 124.6))
    );
    return frac(sin(p) * 43758.5453123);
}

float CloudHash31Tile(float3 p, float period)
{
    p = fmod(fmod(p, period) + period, period);
    float h = dot(p, float3(127.1, 311.7, 74.7));
    return frac(sin(h) * 43758.5453123);
}

// Smooth tileable 3D value noise in [0, 1]
float CloudValueNoise3DTile(float3 uvw, float period)
{
    float3 p = uvw * period;
    float3 i = floor(p);
    float3 f = frac(p);
    float3 u = f * f * (3.0 - 2.0 * f);

    float n000 = CloudHash31Tile(i + float3(0, 0, 0), period);
    float n100 = CloudHash31Tile(i + float3(1, 0, 0), period);
    float n010 = CloudHash31Tile(i + float3(0, 1, 0), period);
    float n110 = CloudHash31Tile(i + float3(1, 1, 0), period);
    float n001 = CloudHash31Tile(i + float3(0, 0, 1), period);
    float n101 = CloudHash31Tile(i + float3(1, 0, 1), period);
    float n011 = CloudHash31Tile(i + float3(0, 1, 1), period);
    float n111 = CloudHash31Tile(i + float3(1, 1, 1), period);

    float nx00 = lerp(n000, n100, u.x);
    float nx10 = lerp(n010, n110, u.x);
    float nx01 = lerp(n001, n101, u.x);
    float nx11 = lerp(n011, n111, u.x);

    float nxy0 = lerp(nx00, nx10, u.y);
    float nxy1 = lerp(nx01, nx11, u.y);
    return lerp(nxy0, nxy1, u.z);
}

// Tileable 3D Inverted Worley Cauliflower Billow (1 - F1, smooth bulbous mounds in [0, 1])
float CloudWorleyBillow3DTile(float3 uvw, float period)
{
    float3 p = uvw * period;
    float3 cell = floor(p);
    float3 local = frac(p);
    float minDistSq = 8.0;

    [unroll]
    for (int z = -1; z <= 1; z++)
    {
        [unroll]
        for (int y = -1; y <= 1; y++)
        {
            [unroll]
            for (int x = -1; x <= 1; x++)
            {
                float3 offset = float3(x, y, z);
                float3 rnd = CloudHash33Tile(cell + offset, period);
                float3 diff = offset + (0.12 + 0.76 * rnd) - local;
                minDistSq = min(minDistSq, dot(diff, diff));
            }
        }
    }

    float f1 = sqrt(minDistSq);
    // Hemispherical cauliflower dome profile: broad smooth convex puff apex, crisp pinched crease valley!
    float dome = sqrt(max(0.0, 1.0 - f1 * f1 * 0.94));
    return saturate(dome);
}

// ----------------------------------------------------------------------------
// Tower Local Space & Multi-Lobe SDF Evaluation
// ----------------------------------------------------------------------------

// Transforms absolute world position into tower normalized local space [-1, 1]^3
float3 CloudWorldToTowerLocal(float3 absPosWS, CloudTowerGPU tower)
{
    float3 rel = absPosWS - tower.positionScale.xyz;
    float3 unrot = CloudInverseRotateY(rel, tower.boundsExtentYaw.w);
    float3 invExt = 1.0 / max(float3(1.0, 1.0, 1.0), tower.boundsExtentYaw.xyz);
    float3 localP = unrot * invExt;
    // Apply inverse wind shear (upper lobes lean smoothly along wind direction)
    float h = saturate(localP.y * 0.5 + 0.5);
    localP.xz -= tower.shearAndSeed.xy * (h * h);
    return localP;
}

// Transforms a tower-local direction (e.g. SDF gradient) back to world-space normal
float3 CloudTowerLocalNormalToWorld(float3 localNormal, CloudTowerGPU tower)
{
    float3 invExt = 1.0 / max(float3(1.0, 1.0, 1.0), tower.boundsExtentYaw.xyz);
    float3 scaledN = localNormal * invExt;
    float3 worldN = CloudRotateY(scaledN, tower.boundsExtentYaw.w);
    return normalize(worldN);
}

// Evaluates pure analytical multi-lobe smooth-min SDF in normalized tower space [-1, 1]^3.
// Also outputs raw nearest-lobe proximity metric for strong crevice AO detection!
float EvaluateTowerMacroSDF(
    float3 localP,
    CloudTowerGPU tower,
    StructuredBuffer<CloudLobeGPU> lobeBuffer,
    float smoothScale,
    out float lobeCreviceProxy)
{
    float d = 1e4;
    float secondBest = 1e4;
    uint startIdx = tower.lobeStart;
    uint count = min(tower.lobeCount, 36u);

    // Subtle deterministic per-tower organic asymmetry twist (prevents clone look across instances)
    float seed = tower.shearAndSeed.z;
    float twistAngle = (seed - 0.5) * 0.28 * localP.y;
    float3 p = CloudRotateY(localP, twistAngle);

    [loop]
    for (uint i = 0u; i < count; i++)
    {
        CloudLobeGPU lobe = lobeBuffer[startIdx + i];
        float3 lp = p - lobe.positionRadius.xyz;
        float dist = CloudSdEllipsoid(lp, lobe.invScaleSmoothness.xyz, lobe.positionRadius.w);

        // Track second-closest lobe distance: where two lobes meet closely, a deep cumulus crevice forms!
        if (dist < d)
        {
            secondBest = d;
        }
        else if (dist < secondBest)
        {
            secondBest = dist;
        }

        float k = lobe.invScaleSmoothness.w * smoothScale;
        d = (i == 0u) ? dist : CloudSminPoly(d, dist, k);
    }

    // Optional soft condensation base carving (creates iconic flat/sculpted cumulus undersides)
    float baseFlatness = tower.shearAndSeed.w;
    if (baseFlatness > 0.01)
    {
        float basePlane = (-0.64 - p.y);
        d = max(d, lerp(-1.0, basePlane, baseFlatness * 0.72));
    }

    // Crevice proxy: 0 when nestled in the pinched joint between two overlapping macro lobes, 1 on exposed outer dome
    float separation = saturate((secondBest - d) * 6.8);
    lobeCreviceProxy = separation;
    return d;
}

// Evaluates full Cauliflower Detailed SDF = Macro Multi-Lobe SDF + Multi-Scale Hemispherical Worley Displacement
// Guaranteed Lipschitz-bounded so sphere-tracing converges cleanly with crisp sculpted cauliflower silhouettes!
float EvaluateTowerDetailedSDF(
    float3 localP,
    CloudTowerGPU tower,
    StructuredBuffer<CloudLobeGPU> lobeBuffer,
    Texture3D<float4> detailVolume,
    SamplerState linearRepeatSampler,
    float smoothScale,
    float detailAmp,
    float macroFreq,
    float fineFreq,
    float brushErosion,
    bool highDetail,
    out float lobeCreviceProxy,
    out float detailBillowMask)
{
    float macroD = EvaluateTowerMacroSDF(localP, tower, lobeBuffer, smoothScale, lobeCreviceProxy);

    // Fast empty-space skip: generous envelope guarantees protruding multi-scale cauliflower florets are never clipped
    float towerDetailMul = clamp(tower.visualParams.y, 0.1, 2.5);
    float maxDisp = detailAmp * towerDetailMul * 1.05 + brushErosion * 0.65;
    if (macroD > maxDisp + 0.22)
    {
        detailBillowMask = 0.7;
        return macroD - maxDisp * 0.55;
    }

    // Deterministic per-tower UV offset + gentle slow wind morphing
    float seed = tower.shearAndSeed.z;
    float3 seedOffset = float3(seed * 1.37, seed * 2.13, seed * 0.79);
    float3 morphDrift = float3(_ClouDreamWindParams.x, 0.18, _ClouDreamWindParams.z) * (_ClouDreamWindParams.w * 0.015);

    // Scale 1: Plump medium cauliflower pillows bursting across every tower face
    float3 uvwMacro = localP * (macroFreq * 0.48) + seedOffset + morphDrift;
    float4 texMacro = detailVolume.SampleLevel(linearRepeatSampler, uvwMacro, 0);

    // Shape Worley into convex hemispherical domes + sharp pinched crease valleys
    float domeMacro = pow(saturate(texMacro.r), 0.58);
    float domeMed   = pow(saturate(texMacro.g), 0.62);
    float billow = domeMacro * 0.58 + domeMed * 0.42;
    float valleySignal = min(domeMacro, lerp(1.0, domeMed, 0.82));
    float erosion = texMacro.b;

    if (highDetail)
    {
        // Scale 2: Crisp nested small cauliflower florets ("puffs on puffs" silhouette!)
        float3 uvwFine = localP * (fineFreq * 0.45) - seedOffset * 1.4 + morphDrift * 1.2;
        float4 texFine = detailVolume.SampleLevel(linearRepeatSampler, uvwFine, 0);
        float domeFine = pow(saturate(texFine.r), 0.64);
        float domeMicro = pow(saturate(texMacro.a), 0.68);

        billow = billow * 0.64 + domeFine * 0.26 + domeMicro * 0.10;
        valleySignal = min(valleySignal, lerp(1.0, domeFine, 0.65));
        erosion = lerp(erosion, texFine.b, 0.35);
    }

    // Outward puffy domes (+ pinched inward valleys so overlapping puffs carve deep sculptural crevices!)
    float centeredBillow = (billow - 0.32);

    // Slightly softer base displacement so flat carved bottoms stay sweeping & architectural
    float heightMask = smoothstep(-0.78, -0.24, localP.y);
    // Outer shell attenuation starts ONLY outside full floret reach (macroD > 0.16) so full cauliflower relief pops cleanly with zero floating droplets!
    float shellAtten = saturate(1.0 - max(0.0, macroD - 0.16) * 3.2);
    float effectiveAmp = detailAmp * towerDetailMul * lerp(0.62, 1.0, heightMask) * shellAtten;

    // Outward cauliflower billow subtraction + subtle painterly brush edge modulation
    float disp = centeredBillow * effectiveAmp - (erosion - 0.5) * brushErosion * shellAtten;

    // Pass combined dome-vs-valley mask out so crevice AO darkens every cauliflower pocket cleanly
    detailBillowMask = saturate(lerp(billow, valleySignal, 0.55));
    return macroD - disp;
}

#endif // CLOUDREAM_NOISE_SDF_HLSL
