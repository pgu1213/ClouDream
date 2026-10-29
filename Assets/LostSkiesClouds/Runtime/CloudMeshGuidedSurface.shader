Shader "Hidden/ClouDream/MeshGuidedSurface"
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
            #include "CloudPainterlyLighting.hlsl"
            #include "CloudMeshGuidedLighting.hlsl"
            #define CLOUD_COTTON_LIGHT_FUNCTION MeshGuidedLayeredLight
            #include "CloudPainterlyCottonSurface.hlsl"
            ENDHLSL
        }
    }
}
