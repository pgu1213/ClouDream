Shader "Hidden/CloudTransfer/Display"
{
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            Texture2D<float4> _CloudOutput;
            int _OutputTransfer;
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };
            // Apply the shared continuous ramp only after spatial and temporal optical moments have accumulated.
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
            // Cover the actual HDRP camera color target without any cloud card geometry.
            Varyings Vertex(uint vertexID : SV_VertexID)
            {
                Varyings output;
                output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                return output;
            }
            // Keep display transfer explicit so Standard Blender output can be compared without hidden tonemapping.
            float4 Fragment(Varyings input) : SV_Target
            {
                float4 moments = _CloudOutput.Load(int3(int2(input.positionCS.xy), 0));
                float fineLight = moments.x / max(moments.y, .00001);
                float proxyLight = moments.z / max(moments.w, .00001);
                float confidence = saturate((moments.w * .98 - .01) / .09);
                float light = lerp(fineLight, proxyLight, confidence);
                float t = saturate((light - .58) / (.85 - .58));
                float gate = t * t * t * (t * (t * 6 - 15) + 10);
                light += (fineLight - light) * .16 * gate;
                float3 color = Palette(light) * (moments.y * .98) + float3(.092, .196, .32) * (1 - moments.y);
                if (_OutputTransfer != 0)
                {
                    color = LinearToSRGB(color);
                }
                return float4(color, 1);
            }
            ENDHLSL
        }
    }
}
