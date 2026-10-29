Shader "Hidden/ClouDream/ComicCloud"
{
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "Surface"
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 5.0
            #pragma use_dxc dx12
            #pragma only_renderers d3d11
            #pragma vertex SurfaceVertex
            #pragma fragment SurfaceFragment
            #define CLOUD_PAINTERLY_SURFACE 1
            #include "CloudHybridSurfacePass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "CottonVolume"
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 5.0
            #pragma use_dxc dx12
            #pragma only_renderers d3d11
            #pragma vertex Vert
            #pragma fragment PainterlyCottonBoundsFragment
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
            #include "CloudHybridRendering.hlsl"
            // Forward declaration allows density and normal wrappers to select the same custom field.
            float SurfaceRefinementFilteredField(float3 position, float lodBias);
            #define CLOUD_COTTON_FILTERED_FIELD SurfaceRefinementFilteredField
            #include "CloudPainterlyLighting.hlsl"
            #include "CloudSurfaceRefinementField.hlsl"
            #include "CloudMeshGuidedLighting.hlsl"
            #include "CloudSurfaceRefinementLighting.hlsl"
            #include "CloudComicLighting.hlsl"
            #define CLOUD_COTTON_LIGHT_FUNCTION ComicCloudLight
            #define CLOUD_SURFACE_LAYER_LIGHT ComicCloudLight
            #define CLOUD_COTTON_BOUNDARY_GUARD (max(_PainterlyBody.z * 1.2, _HybridSculptNoise.y * 1.5 + _HybridSculptNoise.z * 2 + _HybridSculptNoise.x * _HybridSculptDetail.x) + _PainterlyBody.y * 2)
            #include "CloudSurfaceRefinementVolume.hlsl"
            #define CLOUD_COTTON_RAY_FUNCTION SurfaceRefinementRay
            #include "CloudPainterlyCottonSurface.hlsl"
            ENDHLSL
        }
    }
}

