Shader "ClouDream/Strata/StylizedSunCorona"
{
    Properties
    {
        _SunDiscSize ("Sun Disc Angular Radius", Range(0.005, 0.08)) = 0.024
        _SunDiscSoftness ("Sun Disc Edge Softness", Range(0.004, 0.04)) = 0.016
        _SunCoreIntensity ("Sun Core HDR Intensity", Range(1.0, 12.0)) = 4.8
        _CoronaStrength ("Sun Corona Strength", Range(0.0, 2.5)) = 1.15
        _RayStrength ("Radial Starburst Sunbeam Strength", Range(0.0, 1.0)) = 0.38
        _SkyReplacementBlend ("Stylized Sky Gradient Blend", Range(0.0, 1.0)) = 1.0
    }

    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal

    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
    #include "Assets/ClouDream/Shaders/Common/CloudCommon.hlsl"
    #include "Assets/ClouDream/Shaders/Common/CloudColorRamp.hlsl"

    float _SunDiscSize;
    float _SunDiscSoftness;
    float _SunCoreIntensity;
    float _CoronaStrength;
    float _RayStrength;
    float _SkyReplacementBlend;

    float4 FragSunCorona(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

        uint2 pixelCoord = uint2(input.positionCS.xy);
        float rawDepth = LoadCameraDepth(pixelCoord);

        // Only affect sky background pixels (never overwrite opaque scene objects)
        if (abs(rawDepth - UNITY_RAW_FAR_CLIP_VALUE) > 1e-5)
        {
            discard;
        }

        PositionInputs posInput = GetPositionInput(input.positionCS.xy, _ScreenSize.zw, 0.5, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
        float3 rayDirWS = normalize(-GetWorldSpaceNormalizeViewDir(posInput.positionWS));

        // Base stylized azure-to-aqua sky gradient matching calibrated zenith/mid/horizon palette
        float up = saturate(rayDirWS.y);
        float horizonFactor = pow(1.0 - up, 2.35);
        float midFactor = smoothstep(0.0, 0.50, up);
        float3 skyColor = lerp(_ClouDreamSkyMidColor.rgb, _ClouDreamSkyZenithColor.rgb, midFactor);
        skyColor = lerp(skyColor, _ClouDreamSkyHorizonColor.rgb, horizonFactor);

        // Below horizon: transition back toward rich cerulean sky-blue so lower-deck rifts show vivid sky underneath
        float belowHorizon = smoothstep(0.0, 0.42, -rayDirWS.y);
        skyColor = lerp(skyColor, lerp(_ClouDreamSkyMidColor.rgb, _ClouDreamSkyZenithColor.rgb, 0.25), belowHorizon * 0.82);

        // Subtle horizon luminosity band strictly near rayDirWS.y ~ 0
        float horizonGlow = exp(-abs(rayDirWS.y) * 14.0) * 0.12;
        skyColor = lerp(skyColor, _ClouDreamHorizonHazeColor.rgb, horizonGlow);

        // Radiant golden-peach starburst sun disc + warm bloom corona + painterly diagonal sun-glare rays (Ref Images 1 & 2)
        float3 sunDir = normalize(_ClouDreamSunDir.xyz);
        float cosSun = dot(rayDirWS, sunDir);
        float angDist = acos(clamp(cosSun, -1.0, 1.0));

        // Soft glowing cream-ivory core (smooth Gaussian feather instead of hard white dot)
        float softCore = exp(-(angDist * angDist) / max(1e-5, _SunDiscSize * _SunDiscSize * 0.85));
        float innerDisc = 1.0 - smoothstep(_SunDiscSize * 0.45, _SunDiscSize + _SunDiscSoftness, angDist);
        float discMask = saturate(softCore * 0.72 + innerDisc * 0.55);

        // Multi-ring warm golden-peach atmospheric bloom corona
        float innerHalo = exp(-angDist * 13.5) * 1.35;
        float peachCorona = exp(-angDist * 5.2) * 0.42;
        float wideAura = pow(max(1e-5, saturate(cosSun)), 8.0) * 0.11;

        // Painterly radial starburst & crepuscular glare rays emerging from the solar core
        float3 refUp = abs(sunDir.y) < 0.95 ? float3(0, 1, 0) : float3(1, 0, 0);
        float3 sunRight = normalize(cross(refUp, sunDir));
        float3 sunUp = cross(sunDir, sunRight);
        float2 localSunPlane = float2(dot(rayDirWS, sunRight), dot(rayDirWS, sunUp));
        float angleAroundSun = atan2(localSunPlane.y, localSunPlane.x);

        float rayPrimary = pow(0.5 + 0.5 * cos(angleAroundSun * 6.0 + 0.55), 3.0);
        float raySecondary = pow(0.5 + 0.5 * cos(angleAroundSun * 11.0 - 1.15), 4.0);
        float rayTertiary = 0.5 + 0.5 * sin(angleAroundSun * 17.0 + 2.1);
        float starburst = rayPrimary * 0.65 + raySecondary * 0.35 + rayTertiary * 0.18;
        float beamMask = exp(-angDist * 5.6) * smoothstep(0.008, 0.055, angDist) * starburst * _RayStrength;

        float3 peachGold = lerp(_ClouDreamSunCoronaColor.rgb, float3(1.0, 0.84, 0.58), 0.48);
        float3 coronaColor = peachGold * ((innerHalo * 0.75 + peachCorona + wideAura + beamMask) * _CoronaStrength)
                           + _ClouDreamSunColor.rgb * (innerHalo * 0.42 * _CoronaStrength);
        float3 coreColor = _ClouDreamSunColor.rgb * (discMask * _SunCoreIntensity);

        float3 finalSky = skyColor + coronaColor + coreColor;
        return float4(max(0.0, finalSky), _SkyReplacementBlend);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "StylizedSkyAndSunCorona"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragSunCorona
            ENDHLSL
        }
    }
}
