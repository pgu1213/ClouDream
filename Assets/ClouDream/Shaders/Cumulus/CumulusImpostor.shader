Shader "Hidden/ClouDream/CumulusImpostor"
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

    StructuredBuffer<CloudTowerGPU> _ClouDreamTowerBuffer;

    Texture2D<float4> _ClouDreamImpostorColorAtlas;
    Texture2D<float4> _ClouDreamImpostorNormalAtlas;
    SamplerState sampler_ClouDreamImpostorColorAtlas;

    int _ClouDreamInstanceOffset;

    struct Attributes
    {
        uint vertexID   : SV_VertexID;
        uint instanceID : SV_InstanceID;
    };

    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float2 uv         : TEXCOORD0;
        float3 absPosWS   : TEXCOORD1;
        nointerpolation uint towerIndex : TEXCOORD2;
        nointerpolation float4 sliceWeights : TEXCOORD3; // x=sliceA, y=sliceB, z=blend, w=fade
    };

    static const float2 kQuadCorners[6] =
    {
        float2(-1.0, -1.0),
        float2(-1.0,  1.0),
        float2( 1.0,  1.0),
        float2(-1.0, -1.0),
        float2( 1.0,  1.0),
        float2( 1.0, -1.0)
    };

    Varyings VertImpostor(Attributes input)
    {
        Varyings output;
        uint towerIdx = input.instanceID + (uint)_ClouDreamInstanceOffset;
        CloudTowerGPU tower = _ClouDreamTowerBuffer[towerIdx];

        float2 corner = kQuadCorners[input.vertexID % 6u];
        float3 camPosWS = _WorldSpaceCameraPos.xyz;
        float3 toCam = camPosWS - tower.positionScale.xyz;
        float dist = max(1.0, length(toCam));
        float3 viewFwd = toCam / dist;

        // Cylindrical-spherical hybrid basis: keeps cumulus towers upright even when aircraft banks/rolls!
        float3 worldUp = float3(0.0, 1.0, 0.0);
        float3 right = normalize(cross(worldUp, viewFwd));
        float3 up = normalize(lerp(worldUp, cross(viewFwd, right), 0.25));

        // Quad dimensions match bounding extents + 1.40 padding
        float horizExtent = max(tower.boundsExtentYaw.x, tower.boundsExtentYaw.z) * 1.40;
        float vertExtent  = tower.boundsExtentYaw.y * 1.40;

        float3 absPosWS = tower.positionScale.xyz + right * (corner.x * horizExtent) + up * (corner.y * vertExtent);
        float3 posRWS = CloudAbsoluteToRWS(absPosWS);

        // Compute relative azimuth angle for baked multi-angle atlas blending
        float3 localToCam = CloudInverseRotateY(viewFwd, tower.boundsExtentYaw.w);
        float azimuthRad = atan2(localToCam.x, localToCam.z); // [-PI, PI]
        if (azimuthRad < 0.0) azimuthRad += 6.283185307;

        float azCount = max(1.0, _ClouDreamImpostorAtlasParams.y);
        float azFloat = (azimuthRad / 6.283185307) * azCount;
        float sliceA = floor(azFloat);
        float sliceB = fmod(sliceA + 1.0, azCount);
        float azBlend = frac(azFloat);

        // Smooth LOD crossfade-in from Mid LOD and smooth far horizon fade-out
        float lodInFade = saturate(tower.visualParams.z - 1.0);
        float farStart = _ClouDreamLodParams.z * 0.84;
        float farEnd   = _ClouDreamLodParams.z;
        float farFade  = 1.0 - smoothstep(farStart, farEnd, dist);
        float totalFade = lodInFade * farFade * saturate(tower.visualParams.x);

        output.positionCS = TransformWorldToHClip(posRWS);
        output.uv = corner * 0.5 + 0.5;
        output.absPosWS = absPosWS;
        output.towerIndex = towerIdx;
        output.sliceWeights = float4(sliceA, sliceB, azBlend, totalFade);
        return output;
    }

    float4 FragImpostor(Varyings input) : SV_Target
    {
        float fade = input.sliceWeights.w;
        if (fade < 0.004)
            discard;

        CloudTowerGPU tower = _ClouDreamTowerBuffer[input.towerIndex];

        float3 rayOriginWS = _WorldSpaceCameraPos.xyz;
        float3 toFrag = input.absPosWS - rayOriginWS;
        float hitDistMeters = max(1.0, length(toFrag));
        float3 rayDirWS = toFrag / hitDistMeters;

        // Opaque depth check so distant mountains/aircraft occlude distant impostors cleanly
        uint2 pxCoord = uint2(input.positionCS.xy);
        float deviceDepth = LoadCameraDepth(pxCoord);
        float depthFade = 1.0;
        if (!IsSky(deviceDepth))
        {
            float linearEyeZ = LinearEyeDepth(deviceDepth, _ZBufferParams);
            float cosAngle = max(0.05, dot(rayDirWS, GetViewForwardDir()));
            float sceneRayDist = linearEyeZ / cosAngle;
            depthFade = saturate((sceneRayDist - hitDistMeters) / 45.0);
            if (depthFade < 0.01)
                discard;
        }

        float creviceAO, thickness, heightGrad, alpha, silRim;
        float3 localNormal;

        if (_ClouDreamImpostorAtlasParams.w > 0.5)
        {
            // Sample baked Multi-Azimuth Impostor Atlas (2-slice blend for smooth parallax!)
            float archCount = max(1.0, _ClouDreamImpostorAtlasParams.x);
            float azCount   = max(1.0, _ClouDreamImpostorAtlasParams.y);
            float archIdx   = min((float)tower.archetypeIndex, archCount - 1.0);

            float2 tileUV = clamp(input.uv, 0.004, 0.996);
            float u = (archIdx + tileUV.x) / archCount;
            float vA = (input.sliceWeights.x + tileUV.y) / azCount;
            float vB = (input.sliceWeights.y + tileUV.y) / azCount;
            float wB = input.sliceWeights.z;

            float4 cA = _ClouDreamImpostorColorAtlas.SampleLevel(sampler_ClouDreamImpostorColorAtlas, float2(u, vA), 0);
            float4 cB = _ClouDreamImpostorColorAtlas.SampleLevel(sampler_ClouDreamImpostorColorAtlas, float2(u, vB), 0);
            float4 nA = _ClouDreamImpostorNormalAtlas.SampleLevel(sampler_ClouDreamImpostorColorAtlas, float2(u, vA), 0);
            float4 nB = _ClouDreamImpostorNormalAtlas.SampleLevel(sampler_ClouDreamImpostorColorAtlas, float2(u, vB), 0);

            // Pick dominant-alpha blend so silhouettes never ghost or double-edge
            float alphaBlend = lerp(cA.a, cB.a, wB);
            float4 c = (cA.a < 0.02) ? cB : ((cB.a < 0.02) ? cA : lerp(cA, cB, wB));
            float4 n = (cA.a < 0.02) ? nB : ((cB.a < 0.02) ? nA : lerp(nA, nB, wB));

            creviceAO   = c.r;
            thickness   = c.g;
            heightGrad  = c.b;
            alpha       = smoothstep(0.18, 0.72, alphaBlend) * fade * depthFade;
            localNormal = normalize(n.xyz * 2.0 - 1.0);
            silRim      = n.a;
        }
        else
        {
            // Clean analytical 2.5D spherical-billow fallback if atlas is disabled
            float2 p = input.uv * 2.0 - 1.0;
            float r2 = dot(p, p);
            if (r2 > 0.95)
                discard;
            float z = sqrt(max(0.0, 0.95 - r2));
            alpha = smoothstep(0.95, 0.72, r2) * fade * depthFade;
            localNormal = normalize(float3(p.x, p.y, z));
            creviceAO = saturate(0.45 + 0.55 * z);
            thickness = saturate(z * 0.85);
            heightGrad = saturate(p.y * 0.5 + 0.5);
            silRim = saturate(1.0 - z);
        }

        if (alpha < 0.004)
            discard;

        // Rotate baked local normal into world space by tower yaw for 100% live dynamic sun lighting!
        float3 normalWS = normalize(CloudRotateY(localNormal, tower.boundsExtentYaw.w));
        float3 sunDirWS = normalize(_ClouDreamSunDir.xyz);
        float warmthOffset = CloudUnpackWarmthOffset(tower.flags);

        float3 litColor = EvaluatePainterlyCloudLighting(
            normalWS,
            rayDirWS,
            sunDirWS,
            creviceAO,
            heightGrad,
            thickness,
            silRim,
            warmthOffset);

        float3 finalColor = ApplyCloudAerialHaze(litColor, hitDistMeters, input.absPosWS.y, rayDirWS);
        return float4(finalColor * alpha, alpha);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "CumulusImpostor"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex VertImpostor
            #pragma fragment FragImpostor
            ENDHLSL
        }
    }
    Fallback Off
}
