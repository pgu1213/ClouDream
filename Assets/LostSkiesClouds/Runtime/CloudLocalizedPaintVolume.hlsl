#ifndef CLOUD_LOCALIZED_PAINT_VOLUME_INCLUDED
#define CLOUD_LOCALIZED_PAINT_VOLUME_INCLUDED

// Border coverage is evaluated after bounded optical integration, never inside each ray step or the shared shadow density.
float4 LocalizedPaintRay(float3 start, float3 ray, float sceneLimit, out float firstHit, out float thickness)
{
    float4 result = SurfaceRefinementRay(start, ray, sceneLimit, firstHit, thickness);
    float opacity = 1 - result.a;
    if (opacity > 0.002 && opacity < 0.98 && firstHit < sceneLimit)
    {
        float3 position = start + ray * firstHit;
        float3 normal = PaintLocalNormal(position, 55);
        float grazing = pow(saturate(1 - abs(dot(normal, ray))), 2);
        float strokes = saturate(PaintBrush(position, normal) * 0.7 + 0.5);
        float coverage = 1 - grazing * strokes * _PainterlyBrush.z * smoothstep(0.02, 0.75, result.a);
        result.rgb *= coverage;
        result.a = 1 - opacity * coverage;
    }
    return result;
}

#endif
