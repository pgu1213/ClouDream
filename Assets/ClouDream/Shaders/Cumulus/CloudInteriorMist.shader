Shader "Hidden/ClouDream/CloudInteriorMist"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch

    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
    #include "../Common/CloudCommon.hlsl"

    Texture3D<float4> _ClouDreamDetailVolume;
    SamplerState sampler_ClouDreamDetailVolume;

    struct Attributes
    {
        uint vertexID : SV_VertexID;
    };

    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float2 uv         : TEXCOORD0;
    };

    Varyings VertMist(Attributes input)
    {
        Varyings output;
        output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
        output.uv = GetFullScreenTriangleTexCoord(input.vertexID);
        return output;
    }

    float4 FragMist(Varyings input) : SV_Target
    {
        float mistFactor = _ClouDreamInteriorMistParams.x;
        if (mistFactor <= 0.001)
            discard;

        // Reconstruct world-space view ray for sun-directional luminous glow inside cloud
        float2 ndc = input.uv * 2.0 - 1.0;
        #if UNITY_UV_STARTS_AT_TOP
        ndc.y = -ndc.y;
        #endif
        float4 clipPos = float4(ndc, UNITY_RAW_FAR_CLIP_VALUE, 1.0);
        float4 viewPos = mul(UNITY_MATRIX_I_VP, clipPos);
        float3 rayDirWS = normalize(viewPos.xyz / max(1e-5, viewPos.w));

        float3 sunDirWS = normalize(_ClouDreamSunDir.xyz);
        float sunAlign = pow(saturate(dot(rayDirWS, sunDirWS) * 0.5 + 0.5), 2.5);

        // Soft drifting 3D volumetric wisp modulation so flying inside feels alive & tactile
        float3 camPos = _WorldSpaceCameraPos.xyz;
        float3 uvw = (camPos * 0.008) + rayDirWS * 0.35 + float3(0, 0, _ClouDreamWindParams.w * 0.04);
        float4 noise = _ClouDreamDetailVolume.SampleLevel(sampler_ClouDreamDetailVolume, uvw, 0);
        float wisp = lerp(0.84, 1.08, noise.r * 0.65 + noise.b * 0.35);

        float3 mistColor = lerp(_ClouDreamInteriorMistColor.rgb, _ClouDreamInteriorMistSunTint.rgb, sunAlign * 0.78);
        mistColor *= wisp * _ClouDreamThicknessParams.w;

        // Gentle radial vignette softens edges when entering cloud boundary
        float2 centered = input.uv - 0.5;
        float vignette = saturate(0.85 + 0.30 * dot(centered, centered));

        float alpha = saturate(mistFactor * _ClouDreamInteriorMistParams.y * vignette);
        return float4(mistColor * alpha, alpha);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "CloudInteriorMist"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex VertMist
            #pragma fragment FragMist
            ENDHLSL
        }
    }
    Fallback Off
}
