Shader "ClouDream/Strata/UpperCirrusGraphic"
{
    Properties
    {
        _CirrusMaskTex ("Optional Painted Cirrus Mask (R=SDF, G=Core)", 2D) = "white" {}
        _UseCirrusTexture ("Use Painted Cirrus Texture Blend", Range(0.0, 1.0)) = 1.0
        _CirrusCoverage ("Cirrus Sky Coverage", Range(0.05, 0.65)) = 0.28
        _CirrusEdgeCrispness ("Graphic Edge Crispness", Range(0.01, 0.30)) = 0.22
        _CirrusScale ("World Pattern Scale", Range(0.00005, 0.003)) = 0.00062
        _CirrusStretch ("Wind Streak Stretch Ratio", Range(1.0, 8.0)) = 1.15
        _CirrusCurvature ("Horizon Canopy Curvature", Range(0.0, 0.00008)) = 0.000018
        _CirrusOpacity ("Master Opacity", Range(0.0, 1.0)) = 0.90
    }

    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal

    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
    #include "Assets/ClouDream/Shaders/Common/CloudCommon.hlsl"
    #include "Assets/ClouDream/Shaders/Common/CloudColorRamp.hlsl"

    TEXTURE2D(_CirrusMaskTex);
    SAMPLER(sampler_CirrusMaskTex);

    float _UseCirrusTexture;
    float _CirrusCoverage;
    float _CirrusEdgeCrispness;
    float _CirrusScale;
    float _CirrusStretch;
    float _CirrusCurvature;
    float _CirrusOpacity;
    float _LayeredCirrus;
    float4 _LayeredCirrusShade, _LayeredCirrusLight, _LayeredCirrusHorizon, _LayeredCirrusSun;

    float CirrusHash21(float2 p)
    {
        return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453123);
    }

    float CirrusNoise2D(float2 p)
    {
        float2 i = floor(p);
        float2 f = frac(p);
        float2 u = f * f * (3.0 - 2.0 * f);

        float a = CirrusHash21(i);
        float b = CirrusHash21(i + float2(1.0, 0.0));
        float c = CirrusHash21(i + float2(0.0, 1.0));
        float d = CirrusHash21(i + float2(1.0, 1.0));

        return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
    }

    float CirrusFbm(float2 p)
    {
        float sum = 0.0;
        float amp = 0.54;
        float2x2 rot = float2x2(0.86, -0.51, 0.51, 0.86);
        for (int i = 0; i < 4; i++)
        {
            sum += amp * CirrusNoise2D(p);
            p = mul(rot, p) * 2.12 + float2(13.7, 7.3);
            amp *= 0.5;
        }
        return sum;
    }

    float4 DrawLayeredCirrus(float2 pixel, float3 ray, float deltaY)
    {
        float angle = ray.y * (deltaY >= 0 ? 1 : -1);
        if (angle <= .024 || angle >= .255) return 0;
        float band = smoothstep(.024, .067, angle) * (1 - smoothstep(.135, .255, angle));
        float t = min(abs(deltaY) / (angle + .077 * (1 - angle)), 22000);
        float rawDepth = LoadCameraDepth((uint2)pixel);
        if (rawDepth != UNITY_RAW_FAR_CLIP_VALUE &&
            LinearEyeDepth(rawDepth, _ZBufferParams) < t * .98) return 0;

        float2 wind = _ClouDreamWindParams.xz;
        float2 alignment = normalize(wind + float2(.0084, .0054));
        float2 lateral = float2(-alignment.y, alignment.x);
        float2 xz = _WorldSpaceCameraPos.xz + ray.xz * t - wind * (_ClouDreamWindParams.w * 2.4);
        float2 p = float2(dot(xz, alignment) / (_CirrusStretch * 1.46), dot(xz, lateral)) * (_CirrusScale * .35);
        float2 macro = p * .48 + float2(4.17, 1.39);
        float gate = smoothstep(.48, .76, CirrusNoise2D(macro));
        float mask = _UseCirrusTexture > .5
            ? SAMPLE_TEXTURE2D(_CirrusMaskTex, sampler_CirrusMaskTex, p).r
            : CirrusNoise2D(p * float2(.6, 2.5) + float2(1.7, 4.4));
        float width = clamp(fwidth(mask) * .65, .075, .19);
        float coverage = smoothstep(.76 - width, .76 + width, mask);
        float alpha = coverage * gate * band * smoothstep(30, 155, abs(deltaY)) * .43;

        float towardSun = saturate(dot(ray, _LayeredCirrusSun.xyz));
        float light = saturate(smoothstep(.65, .94, mask) * .58 + towardSun * towardSun * .42);
        float3 tint = lerp(_LayeredCirrusShade.rgb, _LayeredCirrusLight.rgb, light);
        tint = lerp(tint, _LayeredCirrusHorizon.rgb, smoothstep(3000, 15500, t) * .64);
        return float4(tint * alpha, alpha);
    }

    float4 FragUpperCirrus(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

        PositionInputs posInput = GetPositionInput(input.positionCS.xy, _ScreenSize.zw, 0.5, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
        float3 rayDirWS = normalize(-GetWorldSpaceNormalizeViewDir(posInput.positionWS));

        float cirrusAlt = _ClouDreamStrataAltitudes.w;
        float camY = _WorldSpaceCameraPos.y;
        float deltaY = cirrusAlt - camY;
        if (_LayeredCirrus > .5)
            return DrawLayeredCirrus(input.positionCS.xy, rayDirWS, deltaY);

        // Determine if ray points toward the cirrus canopy side (above cam when below cirrus, or vice-versa)
        float raySign = deltaY >= 0.0 ? 1.0 : -1.0;
        if (rayDirWS.y * raySign <= 0.025)
        {
            return float4(0, 0, 0, 0);
        }

        // Monotonic, fold-free curved atmospheric canopy intersection
        float absDy = abs(deltaY);
        float absRy = max(0.025, abs(rayDirWS.y));
        float effRy = absRy + max(0.02, _CirrusCurvature * 3200.0) * (1.0 - absRy);
        float t = min(absDy / effRy, 24000.0);

        // Clip softly against opaque scene geometry
        uint2 pixelCoord = uint2(input.positionCS.xy);
        float rawDepth = LoadCameraDepth(pixelCoord);
        float depthFade = 1.0;
        if (abs(rawDepth - UNITY_RAW_FAR_CLIP_VALUE) > 1e-5)
        {
            float sceneLinearDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
            depthFade = saturate((sceneLinearDepth - t) / 45.0);
            if (depthFade <= 0.001)
            {
                return float4(0, 0, 0, 0);
            }
        }

        // Smooth camera-altitude fade when flying right through the cirrus altitude
        float camFade = smoothstep(25.0, 150.0, absDy);
        // Horizon fade to prevent distant sub-pixel shimmer while sweeping well down into upper-mid sky
        float horizonAngleFade = smoothstep(0.018, 0.095, absRy);

        // World XZ coordinate scrolled slowly with sky wind
        float2 worldXZ = _WorldSpaceCameraPos.xz + rayDirWS.xz * t;
        float2 windVec = _ClouDreamWindParams.xz;
        float windLen = length(windVec);
        float2 windDir = windLen > 0.001 ? (windVec / windLen) : float2(0.84, 0.54);
        float2 windPerp = float2(-windDir.y, windDir.x);

        // Rotate world coordinates into wind-aligned anisotropic cirrus space
        float2 scrollXZ = worldXZ - windVec * (_ClouDreamWindParams.w * 2.4);
        float along = dot(scrollXZ, windDir);
        float across = dot(scrollXZ, windPerp);
        float2 uvAniso = float2(along / _CirrusStretch, across) * _CirrusScale;

        float combinedMask = 0.0;
        float coreDetail = 0.5;
        bool usingTex = (_UseCirrusTexture > 0.99);
        if (usingTex)
        {
            // Clean SDF-packed painted AI cirrus sheet lookup (preserves crisp brush silhouettes without cross-hatch blur)
            float2 uvPrimary = uvAniso * 0.45;
            float2 uvMacro = uvPrimary * 0.37 + float2(0.41, 0.29);

            float4 t1 = SAMPLE_TEXTURE2D_LOD(_CirrusMaskTex, sampler_CirrusMaskTex, uvPrimary, 0);
            float4 t2 = SAMPLE_TEXTURE2D_LOD(_CirrusMaskTex, sampler_CirrusMaskTex, uvMacro, 0);
            combinedMask = saturate(t1.r + (t2.r - 0.5) * 0.14);
            coreDetail = t1.g;
        }
        else
        {
            // Fallback procedural swept FBM
            float warpX = (CirrusNoise2D(uvAniso * 0.65 + float2(3.1, 7.4)) - 0.5) * 0.22;
            float warpY = (CirrusNoise2D(uvAniso * 0.65 + float2(19.7, 11.3)) - 0.5) * 0.18;
            float2 warpedUV = uvAniso + float2(warpX, warpY);

            float rawMacro = CirrusFbm(warpedUV * float2(1.0, 1.35) + float2(2.1, 5.4));
            float macroField = smoothstep(0.30, 0.72, rawMacro);

            float rawStreak = CirrusFbm(warpedUV * float2(1.65, 2.85) + float2(macroField * 0.22, -1.7));
            float streakField = smoothstep(0.28, 0.74, rawStreak);

            combinedMask = saturate(lerp(macroField, streakField, 0.38));

            if (_UseCirrusTexture > 0.001)
            {
                float4 t1 = SAMPLE_TEXTURE2D_LOD(_CirrusMaskTex, sampler_CirrusMaskTex, uvAniso * 0.45, 0);
                combinedMask = lerp(combinedMask, t1.r, _UseCirrusTexture);
                coreDetail = lerp(0.5, t1.g, _UseCirrusTexture);
            }
        }

        // SDF contour sits at R=0.50 for the AI painted texture; fallback sits at 1.0 - _CirrusCoverage
        float threshold = usingTex
            ? clamp(0.50 + (0.28 - _CirrusCoverage) * 0.65, 0.20, 0.80)
            : (1.0 - _CirrusCoverage);
        float footprintAA = (t * _CirrusScale / max(0.08, absRy)) * 0.0022;
        float aaWidth = clamp(max(0.16, _CirrusEdgeCrispness) + footprintAA, 0.16, 0.28);
        float alpha = smoothstep(threshold - aaWidth, threshold + aaWidth, combinedMask);

        // Secondary delicate wispy inner ribbon variation for multi-tone anime cel shading
        float innerHighlight = saturate(smoothstep(threshold + aaWidth * 0.25, threshold + 0.16, combinedMask) * (0.65 + 0.35 * coreDetail));

        // Directional sunlit edge gradient toward the sun
        float3 sunDir = normalize(_ClouDreamSunDir.xyz);
        float2 sunDir2D = normalize(sunDir.xz + float2(1e-4, 1e-4));
        float sunSampleOffset;
        if (usingTex)
        {
            float2 uvSun = (uvAniso + float2(dot(sunDir2D, windDir) / _CirrusStretch, dot(sunDir2D, windPerp)) * 0.08) * 0.45;
            float4 ts = SAMPLE_TEXTURE2D_LOD(_CirrusMaskTex, sampler_CirrusMaskTex, uvSun, 0);
            sunSampleOffset = ts.r;
        }
        else
        {
            float rawSunOffset = CirrusFbm((uvAniso + float2(dot(sunDir2D, windDir) / _CirrusStretch, dot(sunDir2D, windPerp)) * 0.08) * float2(1.2, 1.6));
            sunSampleOffset = smoothstep(0.30, 0.72, rawSunOffset);
        }
        float sunEdgeGrad = saturate((combinedMask - sunSampleOffset) * 3.4 + 0.5);

        // Zero-Grey Neutral-Tonemap-Compensated Upper Cirrus Palette:
        // Luminous Ref-grade cream-ivory body (L* >= 90) + saturated sky-ice fill + bright rose-peach sun edge
        float sunProximity = pow(max(1e-5, saturate(dot(rayDirWS, sunDir) * 0.5 + 0.5)), 2.2);
        float3 fillIce = CloudBoostChroma(lerp(_ClouDreamSkyHorizonColor.rgb, _ClouDreamSunlitCrestColor.rgb, 0.55), 0.45) * 2.25;
        float3 sunlitIvory = lerp(_ClouDreamCirrusBaseColor.rgb, _ClouDreamSunlitCrestColor.rgb, 0.78) * 3.10;
        float3 roseRim = _ClouDreamCirrusSunTintColor.rgb * 2.55;

        float3 cirrusColor = lerp(fillIce, sunlitIvory, saturate(innerHighlight * 0.72 + sunEdgeGrad * 0.40));
        float roseMask = saturate((1.0 - innerHighlight * 0.35) * pow(sunProximity, 1.5));
        cirrusColor = lerp(cirrusColor, roseRim, roseMask * 0.52);

        // Brighten subtly when directly backlit near the solar corona
        float directBacklight = pow(saturate(dot(rayDirWS, sunDir)), 5.0);
        cirrusColor += _ClouDreamSunCoronaColor.rgb * (directBacklight * 0.24);

        // Apply gentle aerial horizon haze so cirrus stays vivid overhead and fades cleanly at the horizon
        float horizonHaze = pow(1.0 - saturate(absRy), 3.6) * 0.42;
        cirrusColor = lerp(cirrusColor, _ClouDreamHorizonHazeColor.rgb * 1.45, horizonHaze);

        float finalAlpha = alpha * _CirrusOpacity * camFade * horizonAngleFade * depthFade;
        // Premultiplied alpha output
        return float4(cirrusColor * finalAlpha, finalAlpha);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "UpperCirrusGraphicPass"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragUpperCirrus
            ENDHLSL
        }
    }
}
