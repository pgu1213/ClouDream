Shader "ClouDream/Strata/LowerCloudFloor"
{
    Properties
    {
        _DeckPatternTex ("Optional Painted Cloud-Floor Sheet (R=SDF, G=Core)", 2D) = "white" {}
        _UseDeckTexture ("Use Painted Deck Texture Blend", Range(0.0, 1.0)) = 1.0
        _DeckCoverage ("Primary Sheet Coverage", Range(0.25, 0.88)) = 0.56
        _DeckScale ("World Pattern Scale", Range(0.0001, 0.005)) = 0.00068
        _DeckStretch ("Wind Ribbon Stretch", Range(1.0, 6.0)) = 1.25
        _DeckEdgeCrispness ("Graphic Edge Crispness", Range(0.01, 0.22)) = 0.115
        _DeckSheetSpacing ("Parallax Sub-Sheet Spacing (m)", Range(10.0, 120.0)) = 38.0
        _DeckOpacity ("Master Opacity", Range(0.0, 1.0)) = 0.96
    }

    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal

    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
    #include "Assets/ClouDream/Shaders/Common/CloudCommon.hlsl"
    #include "Assets/ClouDream/Shaders/Common/CloudColorRamp.hlsl"

    TEXTURE2D(_DeckPatternTex);
    SAMPLER(sampler_DeckPatternTex);

    float _UseDeckTexture;
    float _DeckCoverage;
    float _DeckScale;
    float _DeckStretch;
    float _DeckEdgeCrispness;
    float _DeckSheetSpacing;
    float _DeckOpacity;

    float DeckHash21(float2 p)
    {
        return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453123);
    }

    float DeckNoise2D(float2 p)
    {
        float2 i = floor(p);
        float2 f = frac(p);
        float2 u = f * f * (3.0 - 2.0 * f);

        float a = DeckHash21(i);
        float b = DeckHash21(i + float2(1.0, 0.0));
        float c = DeckHash21(i + float2(0.0, 1.0));
        float d = DeckHash21(i + float2(1.0, 1.0));

        return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
    }

    // 2D inverted Worley billow for scalloped cloud-shelf cutouts
    float DeckWorleyBillow2D(float2 p)
    {
        float2 cell = floor(p);
        float2 local = frac(p);
        float minSq = 4.0;

        [unroll]
        for (int y = -1; y <= 1; y++)
        {
            [unroll]
            for (int x = -1; x <= 1; x++)
            {
                float2 off = float2(x, y);
                float2 rnd = float2(DeckHash21(cell + off), DeckHash21(cell + off + float2(19.3, 47.1)));
                float2 diff = off + (0.15 + 0.70 * rnd) - local;
                minSq = min(minSq, dot(diff, diff));
            }
        }

        float f1 = sqrt(minSq);
        float b = saturate(1.0 - f1 * 0.90);
        return b * b * (3.0 - 2.0 * b);
    }

    float DeckFbm2D(float2 p)
    {
        float sum = 0.0;
        float amp = 0.52;
        float2x2 rot = float2x2(0.82, -0.57, 0.57, 0.82);
        for (int i = 0; i < 4; i++)
        {
            sum += amp * DeckNoise2D(p);
            p = mul(rot, p) * 2.08 + float2(9.1, 17.4);
            amp *= 0.5;
        }
        return sum;
    }

    float SampleDeckShape(float2 worldXZ, float2 windDir, float2 windPerp, float layerSeed, out float puffDetail)
    {
        puffDetail = 0.5;
        float shape = 0.0;
        float2 windVec = _ClouDreamWindParams.xz;
        float2 scrollXZ = worldXZ - windVec * (_ClouDreamWindParams.w * (1.2 + layerSeed * 0.15));

        float along = dot(scrollXZ, windDir);
        float across = dot(scrollXZ, windPerp);
        float2 uv = float2(along / _DeckStretch, across) * _DeckScale + float2(layerSeed * 0.18, layerSeed * 0.27);

        if (_UseDeckTexture > 0.99)
        {
            // Clean SDF-packed painted AI lower-deck island lookup (preserves crisp Ghibli silhouettes without cross-hatch)
            float2 uvPrimary = uv * 0.65;
            float2 uvMacro = uvPrimary * 0.33 + float2(0.37, 0.59);

            float4 t1 = SAMPLE_TEXTURE2D_LOD(_DeckPatternTex, sampler_DeckPatternTex, uvPrimary, 0);
            float4 t2 = SAMPLE_TEXTURE2D_LOD(_DeckPatternTex, sampler_DeckPatternTex, uvMacro, 0);
            shape = saturate(t1.r + (t2.r - 0.5) * 0.16);
            puffDetail = saturate(t1.g * 0.72 + t2.g * 0.28);
        }
        else
        {
            // Fallback procedural swept FBM + Worley
            float warpX = (DeckNoise2D(uv * 0.65 + float2(5.2, 8.9)) - 0.5) * 0.24;
            float warpY = (DeckNoise2D(uv * 0.65 + float2(17.3, 23.1)) - 0.5) * 0.20;
            float2 warpedUV = uv + float2(warpX, warpY);

            float rawRibbons = DeckFbm2D(warpedUV * float2(1.0, 1.35));
            float ribbons = smoothstep(0.28, 0.74, rawRibbons);
            float billows = DeckWorleyBillow2D(warpedUV * float2(2.2, 2.7));

            shape = saturate(ribbons * 0.58 + billows * 0.42);
            puffDetail = billows;

            if (_UseDeckTexture > 0.001)
            {
                float4 tex = SAMPLE_TEXTURE2D_LOD(_DeckPatternTex, sampler_DeckPatternTex, uv * 0.65, 0);
                shape = lerp(shape, tex.r, _UseDeckTexture);
                puffDetail = lerp(puffDetail, tex.g, _UseDeckTexture);
            }
        }

        return shape;
    }

    float4 EvaluateDeckSheet(
        float sheetAltitude,
        float sheetCoverage,
        float layerSeed,
        float softnessScale,
        bool isSubSheet,
        float3 rayDirWS,
        float sceneLinearDepth,
        bool hasOpaqueDepth,
        float2 windDir,
        float2 windPerp,
        float3 sunDir)
    {
        float camY = _WorldSpaceCameraPos.y;
        float deltaY = sheetAltitude - camY;

        // Ray must point toward the plane
        if (deltaY * rayDirWS.y <= 0.0001)
        {
            return float4(0, 0, 0, 0);
        }

        float t = deltaY / rayDirWS.y;
        if (t <= 1.0 || t > 22000.0)
        {
            return float4(0, 0, 0, 0);
        }

        // Soft depth feather against opaque terrain/aircraft
        float depthFade = 1.0;
        if (hasOpaqueDepth)
        {
            depthFade = saturate((sceneLinearDepth - t) / 20.0);
            if (depthFade <= 0.001)
            {
                return float4(0, 0, 0, 0);
            }
        }

        float2 hitXZ = _WorldSpaceCameraPos.xz + rayDirWS.xz * t;

        float puffDetail;
        float shape = SampleDeckShape(hitXZ, windDir, windPerp, layerSeed, puffDetail);

        // SDF contour sits at R=0.50 for the AI painted texture; fallback sits at 1.0 - sheetCoverage
        float threshold = (_UseDeckTexture > 0.99)
            ? clamp(0.50 + (0.56 - sheetCoverage) * 0.65, 0.20, 0.80)
            : (1.0 - sheetCoverage);

        // Distance & grazing-angle analytic AA width (velvety painterly cutouts, smooth shimmer-free horizon)
        float footprintAA = (t * _DeckScale / max(0.05, abs(rayDirWS.y))) * 0.0026;
        float aaWidth = clamp(max(0.085, _DeckEdgeCrispness) * softnessScale + footprintAA, 0.085, 0.20);
        float alpha = smoothstep(threshold - aaWidth, threshold + aaWidth, shape);

        if (alpha <= 0.001)
        {
            return float4(0, 0, 0, 0);
        }

        // Sunward directional slope for crisp painted shadow lips on cloud-floor edges
        float probeStep = 48.0;
        float dummyPuff;
        float shapeTowardSun = SampleDeckShape(hitXZ + sunDir.xz * probeStep, windDir, windPerp, layerSeed, dummyPuff);
        float shapeAwaySun = SampleDeckShape(hitXZ - sunDir.xz * probeStep, windDir, windPerp, layerSeed, dummyPuff);

        float sunSlope = saturate((shape - shapeTowardSun) * 5.2 + 0.5);
        float shadowLip = saturate((shapeAwaySun - shape) * 4.5);

        bool viewingFromAbove = (camY >= sheetAltitude);
        // Neutral-tonemap-compensated radiance scale -> sunlit cream hits L* >= 93.5 (#FDF0E1), shadows stay saturated cyan (C* >= 16)!
        float radianceScale = max(1.95, _ClouDreamThicknessParams.w * 1.60);
        float3 topCream = _ClouDreamLowerDeckTopColor.rgb * radianceScale;
        float3 shadowCyan = CloudBoostChroma(_ClouDreamLowerDeckShadowColor.rgb, 0.45) * (_ClouDreamThicknessParams.w * 1.12);
        float3 edgeWarm = _ClouDreamLowerDeckEdgeColor.rgb * (radianceScale * 0.98);

        float3 color;
        if (viewingFromAbove)
        {
            // Top surface: bright luminous warm cream interior with saturated cerulean-cyan shadow lip (zero grey midtones!)
            float innerFull = smoothstep(threshold, threshold + 0.07, shape);
            float shadowStep = smoothstep(0.47, 0.56, saturate((1.0 - sunSlope) * 0.65 + shadowLip * 0.65));
            if (isSubSheet)
            {
                // Parallax sub-sheets stay rich saturated cerulean-cyan underneath the bright cream top layer
                color = lerp(shadowCyan, topCream * 0.96, smoothstep(0.64, 0.80, sunSlope) * innerFull * 0.35);
            }
            else
            {
                // Crisp cel-stepped transition routed through warm edge tint (eliminates grey complementary mixing)
                float edgeBand = (1.0 - innerFull) * 0.70;
                float3 creamBody = lerp(topCream, edgeWarm, edgeBand * 0.40);
                color = lerp(creamBody, shadowCyan, shadowStep * (1.0 - innerFull * 0.82));
            }
        }
        else
        {
            // Viewed from underneath the cloud floor: luminous cerulean-cyan underside + warm backlit edges near sun
            float sunAlign = pow(saturate(dot(rayDirWS, sunDir)), 3.0);
            float edgeThin = 1.0 - smoothstep(threshold, threshold + 0.14, shape);
            color = lerp(shadowCyan * 0.96, _ClouDreamLowerBounceColor.rgb * radianceScale * 0.85, puffDetail * 0.35);
            color += _ClouDreamBacklitRimColor.rgb * (edgeThin * (0.25 + 0.85 * sunAlign) * 0.55);
        }

        // Smooth horizon aerial perspective fade (starts after 1600m so foreground cream/rifts stay razor-crisp)
        float hazeStart = max(1600.0, _ClouDreamHazeParams.x);
        float hazeEnd = max(hazeStart + 1000.0, _ClouDreamHazeParams.y);
        float distT = saturate((t - hazeStart) / (hazeEnd - hazeStart));
        float distHaze = (1.0 - exp(-distT * distT * 2.1)) * _ClouDreamHazeParams.w;
        float sunAlignHaze = pow(max(1e-5, saturate(dot(rayDirWS, sunDir))), 3.0);
        float3 hazeTarget = lerp(_ClouDreamHorizonHazeColor.rgb, _ClouDreamSunCoronaColor.rgb * 0.96, sunAlignHaze * 0.22) * _ClouDreamThicknessParams.w;
        color = lerp(color, hazeTarget, distHaze);

        // Smooth camera crossing fade + grazing horizon fade
        float camCrossFade = smoothstep(5.0, 28.0, abs(deltaY));
        float farFade = 1.0 - smoothstep(13000.0, 21000.0, t);

        float finalAlpha = alpha * camCrossFade * farFade * depthFade;
        return float4(color * finalAlpha, finalAlpha);
    }

    float4 FragLowerDeck(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

        PositionInputs posInput = GetPositionInput(input.positionCS.xy, _ScreenSize.zw, 0.5, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
        float3 rayDirWS = normalize(-GetWorldSpaceNormalizeViewDir(posInput.positionWS));

        float baseAlt = _ClouDreamStrataAltitudes.x;
        float camY = _WorldSpaceCameraPos.y;

        // Early out if camera is above deck and ray points upward into sky
        if (camY > baseAlt + 5.0 && rayDirWS.y > 0.01)
        {
            return float4(0, 0, 0, 0);
        }
        // Early out if camera is below deepest sub-sheet and ray points downward
        if (camY < baseAlt - _DeckSheetSpacing * 2.2 && rayDirWS.y < -0.01)
        {
            return float4(0, 0, 0, 0);
        }

        uint2 pixelCoord = uint2(input.positionCS.xy);
        float rawDepth = LoadCameraDepth(pixelCoord);
        bool hasOpaqueDepth = abs(rawDepth - UNITY_RAW_FAR_CLIP_VALUE) > 1e-5;
        float sceneLinearDepth = hasOpaqueDepth ? LinearEyeDepth(rawDepth, _ZBufferParams) : 1e6;

        float2 windVec = _ClouDreamWindParams.xz;
        float windLen = length(windVec);
        float2 windDir = windLen > 0.001 ? (windVec / windLen) : float2(0.84, 0.54);
        float2 windPerp = float2(-windDir.y, windDir.x);
        float3 sunDir = normalize(_ClouDreamSunDir.xyz);

        float alt0 = baseAlt;
        float alt1 = baseAlt - _DeckSheetSpacing;
        float alt2 = baseAlt - _DeckSheetSpacing * 2.2;

        // Primary cream sheet (s0) + sparse offset cyan parallax sub-sheet (s1) leaving vivid sky rifts open!
        float4 s0 = EvaluateDeckSheet(alt0, _DeckCoverage, 0.0, 1.0, false, rayDirWS, sceneLinearDepth, hasOpaqueDepth, windDir, windPerp, sunDir);
        float4 s1 = EvaluateDeckSheet(alt1, saturate(_DeckCoverage * 0.72), 0.85, 1.5, true, rayDirWS, sceneLinearDepth, hasOpaqueDepth, windDir, windPerp, sunDir);

        // Distant horizon soft cloud-sea layer only fades in past 1800m so foreground rifts show clean cerulean sky
        float4 s2 = EvaluateDeckSheet(alt2, saturate(_DeckCoverage * 0.68), 2.3, 2.8, true, rayDirWS, sceneLinearDepth, hasOpaqueDepth, windDir, windPerp, sunDir);
        float t2 = abs((alt2 - camY) / (abs(rayDirWS.y) + 1e-4));
        float distSeaMask = smoothstep(1800.0, 5200.0, t2) * 0.45;
        s2 *= distSeaMask;

        float4 accum = float4(0, 0, 0, 0);
        if (camY >= alt0)
        {
            // Back-to-front from above: s2 -> s1 -> s0
            accum = s2;
            accum = s1 + accum * (1.0 - s1.a);
            accum = s0 + accum * (1.0 - s0.a);
        }
        else if (camY <= alt2)
        {
            // Back-to-front from below: s0 -> s1 -> s2
            accum = s0;
            accum = s1 + accum * (1.0 - s1.a);
            accum = s2 + accum * (1.0 - s2.a);
        }
        else
        {
            // Camera between sheets: composite only visible sheets seamlessly
            accum = s2;
            accum = s1 + accum * (1.0 - s1.a);
            accum = s0 + accum * (1.0 - s0.a);
        }

        return accum * _DeckOpacity;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "LowerCloudFloorPass"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragLowerDeck
            ENDHLSL
        }
    }
}
