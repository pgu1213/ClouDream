Shader "Hidden/ClouDream/CloudBilateralComposite"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch

    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    Texture2D<float4> _ClouDreamCloudColorTex;
    SamplerState sampler_ClouDreamCloudColorTex;
    float4 _ClouDreamTargetScale; // xy = scale, zw = invRes

    struct Attributes
    {
        uint vertexID : SV_VertexID;
    };

    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float2 uv         : TEXCOORD0;
    };

    Varyings VertComposite(Attributes input)
    {
        Varyings output;
        output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
        output.uv = GetFullScreenTriangleTexCoord(input.vertexID);
        return output;
    }

    float4 FragComposite(Varyings input) : SV_Target
    {
        float2 uv = input.uv * _ClouDreamTargetScale.xy;
        float2 texel = _ClouDreamTargetScale.zw;

        // Clean 4-tap sharpening tent filter preserves crisp painterly edges during adaptive scaling
        float4 c0 = _ClouDreamCloudColorTex.SampleLevel(sampler_ClouDreamCloudColorTex, uv, 0);
        float4 c1 = _ClouDreamCloudColorTex.SampleLevel(sampler_ClouDreamCloudColorTex, uv + float2( texel.x, 0.0), 0);
        float4 c2 = _ClouDreamCloudColorTex.SampleLevel(sampler_ClouDreamCloudColorTex, uv + float2(-texel.x, 0.0), 0);
        float4 c3 = _ClouDreamCloudColorTex.SampleLevel(sampler_ClouDreamCloudColorTex, uv + float2(0.0,  texel.y), 0);
        float4 c4 = _ClouDreamCloudColorTex.SampleLevel(sampler_ClouDreamCloudColorTex, uv + float2(0.0, -texel.y), 0);

        float4 avg = (c1 + c2 + c3 + c4) * 0.25;
        float4 result = max(0.0, c0 + (c0 - avg) * 0.22);
        return result;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "CloudBilateralComposite"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex VertComposite
            #pragma fragment FragComposite
            ENDHLSL
        }
    }
    Fallback Off
}
