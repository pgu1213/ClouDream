Shader "Hidden/ClouDream/CumulusHybridMarch"
{
    Properties
    {
        _ClouDreamInstanceOffset ("Instance Offset", Int) = 0
    }

    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch

    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
    #include "../Common/CloudCommon.hlsl"
    #include "../Common/CloudColorRamp.hlsl"
    #include "../Common/CloudNoiseSDF.hlsl"

    StructuredBuffer<CloudTowerGPU> _ClouDreamTowerBuffer;
    StructuredBuffer<CloudLobeGPU>  _ClouDreamLobeBuffer;

    Texture3D<float4> _ClouDreamDetailVolume;
    SamplerState sampler_ClouDreamDetailVolume;

    int _ClouDreamInstanceOffset;

    static const float BOX_PAD = 1.40;

    struct Attributes
    {
        float3 positionOS : POSITION;
        uint instanceID   : SV_InstanceID;
    };

    struct Varyings
    {
        float4 positionCS  : SV_POSITION;
        float3 absPosWS    : TEXCOORD0;
        nointerpolation uint towerIndex : TEXCOORD1;
    };

    Varyings VertCumulus(Attributes input)
    {
        Varyings output;
        uint towerIdx = input.instanceID + (uint)_ClouDreamInstanceOffset;
        CloudTowerGPU tower = _ClouDreamTowerBuffer[towerIdx];

        // Input mesh is a unit cube in [-0.5, +0.5]^3 -> scale to [-BOX_PAD, +BOX_PAD]^3
        float3 localCorner = input.positionOS * (2.0 * BOX_PAD);

        // Apply forward wind shear so tight bounding box hugs leaning columns cleanly
        float h = saturate(localCorner.y * 0.5 + 0.5);
        float3 sheared = localCorner;
        sheared.xz += tower.shearAndSeed.xy * (h * h);

        // Scale by world bounding half-extents, rotate by yaw, translate to world center
        float3 scaled = sheared * tower.boundsExtentYaw.xyz;
        float3 rotated = CloudRotateY(scaled, tower.boundsExtentYaw.w);
        float3 absPosWS = tower.positionScale.xyz + rotated;

        float3 posRWS = CloudAbsoluteToRWS(absPosWS);
        output.positionCS = TransformWorldToHClip(posRWS);
        output.absPosWS = absPosWS;
        output.towerIndex = towerIdx;
        return output;
    }

    float4 ShadeCumulusFragment(Varyings input, bool isHeroLod)
    {
        CloudTowerGPU tower = _ClouDreamTowerBuffer[input.towerIndex];

        // Ray origin & normalized direction in absolute world space
        float3 rayOriginWS = _WorldSpaceCameraPos.xyz;
        float3 toFrag = input.absPosWS - rayOriginWS;
        float fragDist = length(toFrag);
        if (fragDist < 1e-4)
            discard;
        float3 rayDirWS = toFrag / fragDist;

        // Read HDRP scene opaque depth and convert to exact linear ray distance
        uint2 pxCoord = uint2(input.positionCS.xy);
        float deviceDepth = LoadCameraDepth(pxCoord);
        float sceneRayDist = 1e7;
        if (!IsSky(deviceDepth))
        {
            float linearEyeZ = LinearEyeDepth(deviceDepth, _ZBufferParams);
            float3 camFwd = GetViewForwardDir();
            float cosAngle = max(0.05, dot(rayDirWS, camFwd));
            sceneRayDist = linearEyeZ / cosAngle;
        }

        // Transform ray into tower's normalized un-sheared local bounding space [-BOX_PAD, +BOX_PAD]^3
        float3 invExt = 1.0 / max(float3(1.0, 1.0, 1.0), tower.boundsExtentYaw.xyz);
        float3 roLocal = CloudInverseRotateY(rayOriginWS - tower.positionScale.xyz, tower.boundsExtentYaw.w) * invExt;
        float3 rdLocalRaw = CloudInverseRotateY(rayDirWS, tower.boundsExtentYaw.w) * invExt;
        float rdLocalLen = max(1e-6, length(rdLocalRaw));
        float localToWorldMeters = 1.0 / rdLocalLen;
        float3 rdLocal = rdLocalRaw * localToWorldMeters;

        // Expand box intersection slightly on XZ to cover wind-sheared upper peaks
        float2 shearAbs = abs(tower.shearAndSeed.xy);
        float3 boxExt = float3(BOX_PAD + shearAbs.x, BOX_PAD, BOX_PAD + shearAbs.y);
        float2 boxHit = CloudRayBoxIntersect(roLocal, rdLocal, boxExt);

        float tStart = max(0.0, boxHit.x);
        float sceneLocalDist = sceneRayDist / localToWorldMeters;
        float tEnd = min(boxHit.y, sceneLocalDist);

        if (tStart >= tEnd || boxHit.y <= 0.0)
            discard;

        // Parameters
        float detailAmp    = _ClouDreamDetailParams.x;
        float macroFreq    = _ClouDreamDetailParams.y;
        float fineFreq     = _ClouDreamDetailParams.z;
        float brushErosion = _ClouDreamDetailParams.w;
        float smoothScale  = _ClouDreamSurfaceParams.y;
        float normalSmooth = _ClouDreamSurfaceParams.x;
        float relax        = _ClouDreamMarchParams.z;
        float baseEdgeSoft = _ClouDreamMarchParams.w;

        int maxSteps    = isHeroLod ? (int)_ClouDreamMarchParams.x : max(8, (int)(_ClouDreamMarchParams.x * 0.52));
        int refineSteps = isHeroLod ? (int)_ClouDreamMarchParams.y : min(1, (int)_ClouDreamMarchParams.y);

        // Distance-scaled edge softness keeps ~2.2px velvety painterly gouache anti-aliasing at all distances
        float camDistMeters = max(10.0, tower.visualParams.w);
        float refScale = max(20.0, tower.positionScale.w);
        float pixelScaleLocal = clamp((camDistMeters / refScale) * 0.0080, 0.019, 0.072);
        float edgeSoftness = max(baseEdgeSoft, pixelScaleLocal);

        // Helper macro for sheared local point at ray distance tLocal
        float t = tStart;
        float tPrev = tStart;
        float minSdf = 1e4;
        float tBest = tStart;
        float bestCrevice = 1.0;
        float bestBillow = 0.5;
        bool hitSurface = false;

        // Smooth camera-inside-cloud fade so flying through a lobe hands off seamlessly to Interior Mist
        float camInsideFade = 1.0;
        if (boxHit.x <= 0.0)
        {
            float3 camP = roLocal;
            float camH = saturate(camP.y * 0.5 + 0.5);
            camP.xz -= tower.shearAndSeed.xy * (camH * camH);
            float cpCam, bmCam;
            float dCam = EvaluateTowerDetailedSDF(
                camP, tower, _ClouDreamLobeBuffer,
                _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume,
                smoothScale, detailAmp, macroFreq, fineFreq, brushErosion,
                false, cpCam, bmCam);

            if (dCam < -0.02)
            {
                // Already deep inside cloud lobe — interior mist pass handles full-screen veil cleanly
                camInsideFade = smoothstep(-0.22, -0.01, dCam);
                if (camInsideFade < 0.01)
                    discard;
                // Advance slightly forward so near-camera clipping never produces flat near-plane cuts
                t = min(tEnd, 0.08);
            }
        }

        // Adaptive Lipschitz-Safe Distance-Aided Sphere Tracing
        [loop]
        for (int i = 0; i < 48; i++)
        {
            if (i >= maxSteps || t > tEnd)
                break;

            float3 p = roLocal + rdLocal * t;
            float h = saturate(p.y * 0.5 + 0.5);
            p.xz -= tower.shearAndSeed.xy * (h * h);

            float cp, bm;
            float d = EvaluateTowerDetailedSDF(
                p, tower, _ClouDreamLobeBuffer,
                _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume,
                smoothScale, detailAmp, macroFreq, fineFreq, brushErosion,
                isHeroLod, cp, bm);

            if (d < minSdf)
            {
                minSdf = d;
                tBest = t;
                bestCrevice = cp;
                bestBillow = bm;
            }

            if (d < 0.002)
            {
                // Bisection refinement locks onto exact zero-isosurface (zero banding / zero slivers!)
                float lo = tPrev;
                float hi = t;
                [loop]
                for (int r = 0; r < 4; r++)
                {
                    if (r >= refineSteps)
                        break;
                    float mid = 0.5 * (lo + hi);
                    float3 pm = roLocal + rdLocal * mid;
                    float hm = saturate(pm.y * 0.5 + 0.5);
                    pm.xz -= tower.shearAndSeed.xy * (hm * hm);
                    float cp2, bm2;
                    float dm = EvaluateTowerDetailedSDF(
                        pm, tower, _ClouDreamLobeBuffer,
                        _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume,
                        smoothScale, detailAmp, macroFreq, fineFreq, brushErosion,
                        isHeroLod, cp2, bm2);
                    if (dm < 0.0)
                        hi = mid;
                    else
                        lo = mid;
                }
                tBest = 0.5 * (lo + hi);
                // Re-sample exact crevice & billow masks at converged surface point!
                float3 pHit = roLocal + rdLocal * tBest;
                float hh = saturate(pHit.y * 0.5 + 0.5);
                pHit.xz -= tower.shearAndSeed.xy * (hh * hh);
                EvaluateTowerDetailedSDF(
                    pHit, tower, _ClouDreamLobeBuffer,
                    _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume,
                    smoothScale, detailAmp, macroFreq, fineFreq, brushErosion,
                    isHeroLod, bestCrevice, bestBillow);
                hitSurface = true;
                break;
            }

            tPrev = t;
            float minStep = isHeroLod ? 0.014 : 0.026;
            t += max(minStep, d * relax);
        }

        if (!hitSurface && minSdf >= edgeSoftness)
            discard;

        // Crisp-yet-velvety gouache silhouette coverage
        float alpha = hitSurface ? 1.0 : smoothstep(edgeSoftness, 0.0, minSdf);
        alpha *= camInsideFade * saturate(tower.visualParams.x);

        // LOD crossfade with Far Impostors near lod1MaxDistance
        float lodFade = saturate(1.0 - max(0.0, tower.visualParams.z - 1.0));
        alpha *= lodFade;
        if (alpha < 0.004)
            discard;

        // Exact hit point in sheared tower local space and world space
        float3 hitLocalRaw = roLocal + rdLocal * tBest;
        float hitH = saturate(hitLocalRaw.y * 0.5 + 0.5);
        float3 hitP = hitLocalRaw;
        hitP.xz -= tower.shearAndSeed.xy * (hitH * hitH);

        float hitDistMeters = tBest * localToWorldMeters;
        float3 hitWorldPos = rayOriginWS + rayDirWS * hitDistMeters;

        // Soft depth feathering where cloud intersects solid terrain / aircraft
        float depthDelta = sceneRayDist - hitDistMeters;
        float depthFade = saturate(depthDelta / 16.0);
        alpha *= depthFade;
        if (alpha < 0.004)
            discard;

        // --------------------------------------------------------------------
        // Surface Shading: Smoothed Painterly Normals + Crevice AO + Sun SSS
        // --------------------------------------------------------------------
        float eps = isHeroLod ? normalSmooth : normalSmooth * 1.35;
        float cpN, bmN;
        float3 k0 = float3( 1, -1, -1);
        float3 k1 = float3(-1, -1,  1);
        float3 k2 = float3(-1,  1, -1);
        float3 k3 = float3( 1,  1,  1);

        float3 gradLocal =
            k0 * EvaluateTowerDetailedSDF(hitP + k0 * eps, tower, _ClouDreamLobeBuffer, _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume, smoothScale, detailAmp, macroFreq, fineFreq, brushErosion, isHeroLod, cpN, bmN) +
            k1 * EvaluateTowerDetailedSDF(hitP + k1 * eps, tower, _ClouDreamLobeBuffer, _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume, smoothScale, detailAmp, macroFreq, fineFreq, brushErosion, isHeroLod, cpN, bmN) +
            k2 * EvaluateTowerDetailedSDF(hitP + k2 * eps, tower, _ClouDreamLobeBuffer, _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume, smoothScale, detailAmp, macroFreq, fineFreq, brushErosion, isHeroLod, cpN, bmN) +
            k3 * EvaluateTowerDetailedSDF(hitP + k3 * eps, tower, _ClouDreamLobeBuffer, _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume, smoothScale, detailAmp, macroFreq, fineFreq, brushErosion, isHeroLod, cpN, bmN);

        float3 localNormal = normalize(gradLocal + float3(0, 1e-4, 0));
        float3 normalWS = CloudTowerLocalNormalToWorld(localNormal, tower);

        // Velvety grazing silhouette feather on exposed outer domes (eliminates 1px hard cutout spikes while keeping inner lobe joints 100% solid!)
        float ndotvSil = saturate(dot(normalWS, -rayDirWS));
        float edgeVelvet = smoothstep(0.0, 0.20, ndotvSil);
        float outerRimWeight = smoothstep(0.22, 0.62, bestCrevice);
        alpha *= lerp(1.0, lerp(0.42, 1.0, edgeVelvet), outerRimWeight);

        // Multi-Radius 3D SDF Crevice Ambient Occlusion (sculpts deep aqua-teal lobe joints!)
        float aoRad = _ClouDreamAoParams.y;
        float dAo1 = EvaluateTowerDetailedSDF(hitP + localNormal * (aoRad * 0.45), tower, _ClouDreamLobeBuffer, _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume, smoothScale, detailAmp, macroFreq, fineFreq, brushErosion, false, cpN, bmN);
        float dAo2 = EvaluateTowerDetailedSDF(hitP + localNormal * aoRad, tower, _ClouDreamLobeBuffer, _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume, smoothScale, detailAmp, macroFreq, fineFreq, brushErosion, false, cpN, bmN);
        float sdfAO = saturate((dAo1 / max(0.02, aoRad * 0.45)) * 0.52 + (dAo2 / max(0.02, aoRad)) * 0.48);

        if (isHeroLod)
        {
            // Third upward zenith probe deepens undersides and overhanging shelves
            float dAoUp = EvaluateTowerDetailedSDF(hitP + float3(0, 1, 0) * (aoRad * 0.85), tower, _ClouDreamLobeBuffer, _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume, smoothScale, detailAmp, macroFreq, fineFreq, brushErosion, false, cpN, bmN);
            float upAO = saturate(dAoUp / max(0.02, aoRad * 0.85));
            sdfAO = sdfAO * 0.72 + upAO * 0.28;
        }

        // Combine SDF AO + macro lobe joints + crisp Worley cauliflower valley pockets!
        float billowValleyAO = pow(saturate(bestBillow), 1.45);
        float creviceAO = saturate(sdfAO * lerp(0.42, 1.0, bestCrevice) * lerp(0.50, 1.0, billowValleyAO));

        // Real 2-Tap Directional SDF Self-Shadowing + Sunward Optical Thickness Probe
        float3 sunDirWS = normalize(_ClouDreamSunDir.xyz);
        float3 sunDirLocal = normalize(CloudInverseRotateY(sunDirWS, tower.boundsExtentYaw.w) * invExt);
        float probeDist = _ClouDreamThicknessParams.x;

        // 2-tap directional cast shadow (0.09 detailed floret shadow + 0.24 overhanging macro shoulder shadow!)
        float dShadNear = EvaluateTowerDetailedSDF(
            hitP + sunDirLocal * 0.09, tower, _ClouDreamLobeBuffer,
            _ClouDreamDetailVolume, sampler_ClouDreamDetailVolume,
            smoothScale, detailAmp, macroFreq, fineFreq, brushErosion, false, cpN, bmN);
        float dShadFar = EvaluateTowerMacroSDF(hitP + sunDirLocal * 0.24, tower, _ClouDreamLobeBuffer, smoothScale, cpN);
        float shadowNear = smoothstep(0.038, -0.055, dShadNear);
        float shadowFar  = smoothstep(0.060, -0.085, dShadFar);
        float directSunShadow = saturate(shadowNear * 0.72 + shadowFar * 0.58);

        // Optical depth toward sun for golden backlit SSS & silver lining
        float dSunDeep = EvaluateTowerMacroSDF(hitP + sunDirLocal * (probeDist * 0.90), tower, _ClouDreamLobeBuffer, smoothScale, cpN);
        float sunThickness = saturate(max(0.0, -dShadFar) * 1.40 + max(0.0, -dSunDeep) * 1.25);

        if (isHeroLod)
        {
            float dSun3 = EvaluateTowerMacroSDF(hitP + sunDirLocal * (probeDist * 1.45), tower, _ClouDreamLobeBuffer, smoothScale, cpN);
            sunThickness = saturate(sunThickness * 0.76 + max(0.0, -dSun3) * 0.95);
        }

        float heightGrad = saturate(hitP.y * 0.55 + 0.52);
        float silRim = hitSurface ? 0.0 : saturate(1.0 - alpha);
        float warmthOffset = CloudUnpackWarmthOffset(tower.flags);

        // Evaluate 4-Zone Painterly Ramp + Directional Self-Shadowing + Backlit Golden SSS Rim
        float3 litColor = EvaluatePainterlyCloudLightingShadowed(
            normalWS,
            rayDirWS,
            sunDirWS,
            creviceAO,
            heightGrad,
            sunThickness,
            silRim,
            warmthOffset,
            directSunShadow);

        // Apply Distance + Altitude Aqua-Cyan Aerial Haze
        float3 finalColor = ApplyCloudAerialHaze(litColor, hitDistMeters, hitWorldPos.y, rayDirWS);

        // Premultiplied alpha output (zero dark fringes against bright azure sky!)
        return float4(finalColor * alpha, alpha);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        // Pass 0: Hero LOD (Full 2-Octave Cauliflower SDF + 3-Tap AO + 3-Tap Sun Thickness)
        Pass
        {
            Name "CumulusHero"
            Cull Front
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex VertCumulus
            #pragma fragment FragHero

            float4 FragHero(Varyings input) : SV_Target
            {
                return ShadeCumulusFragment(input, true);
            }
            ENDHLSL
        }

        // Pass 1: Mid LOD (Fast 1-Octave Coarse SDF + 2-Tap AO + 2-Tap Sun Thickness)
        Pass
        {
            Name "CumulusMid"
            Cull Front
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex VertCumulus
            #pragma fragment FragMid

            float4 FragMid(Varyings input) : SV_Target
            {
                return ShadeCumulusFragment(input, false);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
