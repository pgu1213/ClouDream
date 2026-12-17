// Shared by the voyage island and tree shaders: cloud palette light, the same air as the
// cloud composite, integer-hash noise that stays stable far from the origin, LOD dither.
#ifndef CLOUDREAM_VOYAGE_COMMON
#define CLOUDREAM_VOYAGE_COMMON

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

Texture2D<float4> _VoyageRampA, _VoyageRampB;
SamplerState sampler_LinearClamp;
// _VoyageParams: x palette blend, y dusk weight, z time of day (0 day, 1 sunset, 2 night).
float4 _VoyageSun, _VoyageSkyTop, _VoyageSkyMid, _VoyageSkyHorizon, _VoyageParams;

float3 VoyageRamp(float key)
{
    float2 uv = float2(saturate(key), .5);
    return lerp(_VoyageRampA.SampleLevel(sampler_LinearClamp, uv, 0).rgb,
                _VoyageRampB.SampleLevel(sampler_LinearClamp, uv, 0).rgb, _VoyageParams.x);
}

float3 VoyageSunDir()
{
    float3 s = _VoyageSun.xyz;
    return dot(s, s) > 1e-6 ? normalize(s) : float3(0, .5, .866);
}

// Same sky and dusk air as the cloud composite, without the sun disc.
float3 VoyageAir(float3 ray, float3 sun, float dusk)
{
    float3 sky = lerp(_VoyageSkyHorizon.rgb, _VoyageSkyMid.rgb, smoothstep(-.03, .19, ray.y));
    sky = lerp(sky, _VoyageSkyTop.rgb, smoothstep(.12, .59, ray.y));
    float3 d = lerp(float3(.95, .46, .17), float3(.15, .155, .25), smoothstep(-.025, .155, ray.y));
    d = lerp(d, float3(.073, .044, .092), smoothstep(0, .39, -ray.y));
    d = lerp(d, float3(.009, .015, .047), smoothstep(.07, .39, ray.y));
    sky = lerp(sky, d, dusk * .97);
    float front = pow(saturate(dot(ray, sun)), 4);
    float3 haze = lerp(float3(.232, .126, .198), float3(.74, .34, .233), 1 - smoothstep(-.025, .52, abs(ray.y + .028)));
    haze = lerp(haze, float3(.062, .055, .137), smoothstep(.04, .53, ray.y)) + float3(.079, .054, .038) * front;
    return lerp(sky, haze, dusk * .76);
}

float3 VoyageHaze(float3 color, float3 ray, float range, float perKm)
{
    return lerp(color, VoyageAir(ray, VoyageSunDir(), _VoyageParams.y), 1 - exp2(-perKm * .001 * range));
}

float3 VoyageCameraRelative(float3 positionWS)
{
#if SHADEROPTIONS_CAMERA_RELATIVE_RENDERING == 0
    return positionWS - _WorldSpaceCameraPos;
#else
    return positionWS;
#endif
}

float VoyageHash(int3 c)
{
    uint3 v = asuint(c) * uint3(1597334673u, 3812015801u, 2798796415u);
    uint h = (v.x ^ v.y ^ v.z) * 1597334677u;
    h ^= h >> 16;
    return h * (1.0 / 4294967296.0);
}

// Smooth value noise, 0..1.
float VoyageNoise(float3 p)
{
    float3 i = floor(p), f = p - i;
    f = f * f * (3 - 2 * f);
    int3 c = (int3)i;
    float a = lerp(VoyageHash(c), VoyageHash(c + int3(1, 0, 0)), f.x);
    float b = lerp(VoyageHash(c + int3(0, 1, 0)), VoyageHash(c + int3(1, 1, 0)), f.x);
    float d = lerp(VoyageHash(c + int3(0, 0, 1)), VoyageHash(c + int3(1, 0, 1)), f.x);
    float e = lerp(VoyageHash(c + int3(0, 1, 1)), VoyageHash(c + int3(1, 1, 1)), f.x);
    return lerp(lerp(a, b, f.y), lerp(d, e, f.y), f.z);
}

float VoyageIGN(float2 pixel)
{
    return frac(52.9829189 * frac(dot(floor(pixel), float2(.06711056, .00583715))));
}

// LOD group cross-fade: the leaving and arriving levels take complementary pixels. The pattern
// steps with the TAA frame index so temporal AA resolves it into a fade instead of a stipple.
void VoyageDither(float4 positionCS)
{
#ifdef LOD_FADE_CROSSFADE
    float p = VoyageIGN(positionCS.xy + 5.588238 * fmod(_TaaFrameInfo.z, 64));
    float f = unity_LODFade.x;
    clip(f - (f >= 0 ? p : -p));
#endif
}

#endif
