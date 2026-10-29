Shader "Hidden/ClouDream/LocalizedPaint"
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
            float PaintFilteredField(float3 position, float lodBias);
            #define CLOUD_COTTON_FILTERED_FIELD PaintFilteredField
            #include "CloudPainterlyLighting.hlsl"
            #include "CloudLocalizedPaintField.hlsl"
            #include "CloudLocalizedPaintLighting.hlsl"
            #define CLOUD_COTTON_LIGHT_FUNCTION LocalizedPaintLight
            #define CLOUD_SURFACE_LAYER_LIGHT LocalizedPaintLight
            #define CLOUD_COTTON_BOUNDARY_GUARD (_HybridSculptNoise.y * 1.4 + _PainterlyBody.y * 2)
            #include "CloudSurfaceRefinementVolume.hlsl"
            #include "CloudLocalizedPaintVolume.hlsl"
            #define CLOUD_COTTON_RAY_FUNCTION LocalizedPaintRay
            #include "CloudPainterlyCottonSurface.hlsl"
            ENDHLSL
        }
    }
}
