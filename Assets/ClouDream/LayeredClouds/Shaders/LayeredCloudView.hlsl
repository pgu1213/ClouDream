#ifndef CLOUDREAM_LAYERED_VIEW_INCLUDED
#define CLOUDREAM_LAYERED_VIEW_INCLUDED

float4 _CloudSize, _CloudOutputSize, _CameraForward;
static const float OpenSkyDepth = 65504;
static const float OpenSkyEdgeDepth = 65472;

float3 CameraRay(float2 pixel)
{
    PositionInputs p = GetPositionInput(pixel, _CloudOutputSize.zw, .5, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
    return -GetWorldSpaceNormalizeViewDir(p.positionWS);
}

float OpaqueDistance(float2 pixel, float3 ray)
{
    float depth = LoadCameraDepth((uint2)min(pixel, _CloudOutputSize.xy - 1));
    if (depth == UNITY_RAW_FAR_CLIP_VALUE) return OpenSkyDepth;
    return min(LinearEyeDepth(depth, _ZBufferParams) * _FieldSettings.x /
        max(.001, dot(ray, _CameraForward.xyz)), OpenSkyDepth * .5);
}

bool SameSceneDepth(float a, float b)
{
    if (max(a, b) >= OpenSkyEdgeDepth) return min(a, b) >= OpenSkyEdgeDepth;
    return abs(a - b) < max(.16, min(a, b) * .021);
}

#endif
