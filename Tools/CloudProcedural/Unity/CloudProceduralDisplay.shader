Shader "Hidden/CloudTransfer/ProceduralDisplay"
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
            Texture2D<float4> _CloudMoments;
            Texture2D<float> _CloudDepthMoments;
            Texture2D<float4> _SceneColor;
            Texture2DArray<float> _SceneDepth;
            SamplerState sampler_linear_clamp;
            float2 _OutputSize;
            float _AerialDensity;
            float _SkyEnvironmentBlend;
            float3 _SunDirection;
            float3 _SkyForward, _SkyRight, _SkyUp;
            float2 _SkyTan;
            int _ReversedZ;
            struct Varyings { float4 positionCS : SV_POSITION; };

            // Preserve the previously evaluated continuous painterly palette for the unified world.
            float3 Palette(float value)
            {
                const float stops[8] = { .08, .29, .43, .57, .72, .83, .93, .995 };
                const float3 colors[8] = {
                    float3(.035, .052, .15), float3(.075, .115, .27), float3(.15, .23, .43),
                    float3(.28, .34, .54), float3(.74, .55, .43), float3(.90, .71, .51),
                    float3(.99, .89, .70), float3(1, .96, .82)
                };
                if (value <= stops[0]) { return colors[0]; }
                for (int index = 1; index < 8; index++)
                {
                    if (value <= stops[index])
                    {
                        return lerp(colors[index - 1], colors[index], saturate((value - stops[index - 1]) / (stops[index] - stops[index - 1])));
                    }
                }
                return colors[7];
            }

            // Cover the HDRP camera target after normal opaque rendering.
            Varyings Vertex(uint vertexID : SV_VertexID)
            {
                Varyings output;
                output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                return output;
            }

            // Composite premultiplied cloud radiance over real scene color, with distance-limited atmospheric tint.
            float4 Fragment(Varyings input) : SV_Target
            {
                float2 uv = input.positionCS.xy / _OutputSize;
                float4 moments = _CloudMoments.SampleLevel(sampler_linear_clamp, uv, 0);
                float depthMoment = _CloudDepthMoments.SampleLevel(sampler_linear_clamp, uv, 0);
                float fine = moments.x / max(moments.y, .00001);
                float paint = moments.z / max(moments.w, .00001);
                float light = lerp(fine, paint, saturate((moments.w * .98 - .01) / .09));
                float t = saturate((light - .58) / .27);
                light += (fine - light) * .16 * t * t * t * (t * (t * 6 - 15) + 10);
                float3 skyRay = normalize(_SkyForward + _SkyRight * ((uv.x * 2 - 1) * _SkyTan.x)
                    + _SkyUp * ((uv.y * 2 - 1) * _SkyTan.y));
                float3 sky = lerp(float3(.24, .34, .49), float3(.092, .196, .32), smoothstep(-.12, .65, skyRay.y));
                float horizon = exp(-abs(skyRay.y) * 4.2);
                float sunCosine = saturate(dot(skyRay, normalize(_SunDirection)));
                float3 environmentSky = lerp(float3(.045, .13, .29), float3(.42, .49, .57), horizon);
                environmentSky += float3(.26, .16, .07) * pow(sunCosine, 24);
                environmentSky += float3(2.6, 2.0, 1.2) * smoothstep(.99992, .99996, sunCosine);
                float lowerHaze = 1 - smoothstep(-.35, .05, skyRay.y);
                environmentSky = lerp(environmentSky, float3(.29, .36, .49), lowerHaze * .65);
                sky = lerp(sky, environmentSky, _SkyEnvironmentBlend);
                float rawDepth = _SceneDepth.Load(int4(int2(input.positionCS.xy), 0, 0));
                bool opaque = rawDepth > .0000001;
                if (_ReversedZ == 0) { opaque = rawDepth < .9999999; }
                float3 background = sky;
                if (opaque) { background = _SceneColor.SampleLevel(sampler_linear_clamp, uv, 0).rgb; }
                float distance = depthMoment / max(moments.y, .00001);
                float aerialLimit = lerp(.72, .98, _SkyEnvironmentBlend);
                float aerial = (1 - exp(-distance * _AerialDensity)) * aerialLimit;
                float3 cloud = lerp(Palette(light) * .98, sky, aerial);
                return float4(cloud * moments.y + background * (1 - moments.y), 1);
            }
            ENDHLSL
        }
    }
}
