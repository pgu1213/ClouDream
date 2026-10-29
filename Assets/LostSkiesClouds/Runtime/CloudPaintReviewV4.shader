Shader "Hidden/ClouDream/PaintReviewV4"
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
            float PaintV4Field(float3 position, float lodBias);
            #define CLOUD_COTTON_FILTERED_FIELD PaintV4Field
            #include "CloudPainterlyLighting.hlsl"
            #include "CloudPaintV4Field.hlsl"
            #include "CloudPaintV4Lighting.hlsl"
            #define CLOUD_COTTON_LIGHT_FUNCTION PaintV4Light
            #define CLOUD_SURFACE_LAYER_LIGHT PaintV4Light
            #define CLOUD_SURFACE_LAYER_SHADE PaintV4LayerShade
            #define CLOUD_COTTON_BOUNDARY_GUARD (_PainterlyBody.y * 2)
            #define CLOUD_SURFACE_SAFE_STEP(value) ((value) / max(1, _HybridSculptDetail.x))
            #define CLOUD_SURFACE_RAY_MULTIPLIER 2
            #define CLOUD_SURFACE_MAX_SAMPLES 512
            #include "CloudSurfaceRefinementVolume.hlsl"

            #define CLOUD_COTTON_RAY_FUNCTION SurfaceRefinementRay
            #include "CloudPainterlyCottonSurface.hlsl"
            ENDHLSL
        }
    }
}

