Shader "Hidden/CloudTransfer/FieldComposite"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    Texture2D<float4> _Moments;
    Texture2D<float4> _FieldColor;
    SamplerState sampler_linear_clamp;
    float4 _Rectangle;
    float2 _OutputSize;

    struct Varyings
    {
        float4 positionCS : SV_POSITION;
    };

    // Retain the evaluated Blender/Unity transfer ramp for every field instance.
    float3 Palette(float value)
    {
        const float stops[8] = { .08, .29, .43, .57, .72, .83, .93, .995 };
        const float3 colors[8] = {
            float3(.035, .052, .15), float3(.075, .115, .27), float3(.15, .23, .43),
            float3(.28, .34, .54), float3(.74, .55, .43), float3(.90, .71, .51),
            float3(.99, .89, .70), float3(1, .96, .82)
        };
        if (value <= stops[0])
        {
            return colors[0];
        }
        for (int index = 1; index < 8; index++)
        {
            if (value <= stops[index])
            {
                return lerp(colors[index - 1], colors[index], saturate((value - stops[index - 1]) / (stops[index] - stops[index - 1])));
            }
        }
        return colors[7];
    }

    // Cover the current render target using HDRP's full-screen triangle convention.
    Varyings Vertex(uint vertexID : SV_VertexID)
    {
        Varyings output;
        output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
        return output;
    }

    // Shade one raw-moment field and alpha-compose it over already drawn, more distant clouds.
    float4 Composite(Varyings input) : SV_Target
    {
        float2 pixel = input.positionCS.xy;
        if (any(pixel < _Rectangle.xy) || any(pixel >= _Rectangle.zw))
        {
            discard;
        }
        float4 moments = _Moments.Load(int3(int2(pixel), 0));
        float fineLight = moments.x / max(moments.y, .00001);
        float proxyLight = moments.z / max(moments.w, .00001);
        float confidence = saturate((moments.w * .98 - .01) / .09);
        float light = lerp(fineLight, proxyLight, confidence);
        float t = saturate((light - .58) / (.85 - .58));
        float gate = t * t * t * (t * (t * 6 - 15) + 10);
        light += (fineLight - light) * .16 * gate;
        return float4(Palette(light) * (.98 * moments.y), moments.y);
    }

    // Upscale the composed field without accumulating stale screen-space history during flight.
    float4 Display(Varyings input) : SV_Target
    {
        float2 uv = input.positionCS.xy / _OutputSize;
        return float4(_FieldColor.SampleLevel(sampler_linear_clamp, uv, 0).rgb, 1);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Composite
            ENDHLSL
        }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Display
            ENDHLSL
        }
    }
}
