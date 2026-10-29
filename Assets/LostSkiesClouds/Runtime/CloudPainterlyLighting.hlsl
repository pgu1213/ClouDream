#ifndef CLOUD_PAINTERLY_LIGHTING_INCLUDED
#define CLOUD_PAINTERLY_LIGHTING_INCLUDED

// 별도 표면 연구의 선형 RGB 계약입니다. 메시·밀도·투과율과 광학 깊이 캐시는 기존 A가 소유합니다.
float4 _PainterlySettings; // amount, macro occlusion strength, brush variation, brush scale in metres
float4 _PainterlyShadow, _PainterlyMid, _PainterlyLight;
float4 _PainterlyMicro; // 3D grain period, normal strength, radiance gain, reserved
// x: shadow detail normal weight, y: form normal radius metres, z: optional shadow color grain, w: reserved
float4 _PainterlyShadowShape;

// 두 크기의 3D 텍스처를 고정 월드 좌표에서 합성합니다. 별도 2D 그림이나 빌보드는 필요하지 않습니다.
float PainterlyGrain(float3 position)
{
    float3 uvw = position / _PainterlyMicro.x;
    float first = _SculptNoise.SampleLevel(sampler_linear_repeat, uvw, 1.5).r;
    float second = _SculptNoise.SampleLevel(sampler_linear_repeat, uvw * 1.93 + 0.371, 2).r;
    return first * 0.72 + second * 0.28;
}

// 작은 표면 조직은 법선만 바꿉니다. 외곽선과 표면 깊이를 흔드는 생성 후 변위를 피합니다.
float3 PainterlyFieldNormal(float3 position, float step)
{
    float4 values = float4(
        HybridBaseField(position + float3(1, -1, -1) * step).x,
        HybridBaseField(position + float3(-1, -1, 1) * step).x,
        HybridBaseField(position + float3(-1, 1, -1) * step).x,
        HybridBaseField(position + float3(1, 1, 1) * step).x);
    return HybridTetrahedralNormal(values);
}

// 작은 입체 조직과 월드 고정 그레인을 합성합니다.
float3 PainterlyDetailNormal(float3 position, float3 normal)
{
    if (_HybridSculpt.x > 1.5 && _HybridSculpt.x < 2.5)
    {
        // 작은 덩어리의 실제 입체 기울기를 사용합니다. 단순한 요철 텍스처를 덧씌우지 않습니다.
        float3 detail = PainterlyFieldNormal(position, 14);
        normal = normalize(lerp(normal, detail, 0.72));
    }
    float epsilon = _PainterlyMicro.x * 0.025;
    float4 sample = float4(
        PainterlyGrain(position + float3(1, -1, -1) * epsilon),
        PainterlyGrain(position + float3(-1, -1, 1) * epsilon),
        PainterlyGrain(position + float3(-1, 1, -1) * epsilon),
        PainterlyGrain(position + float3(1, 1, 1) * epsilon));
    float3 gradient = float3(sample.x - sample.y - sample.z + sample.w,
        -sample.x - sample.y + sample.z + sample.w, -sample.x + sample.y - sample.z + sample.w);
    gradient *= 0.25 / 0.025;
    gradient -= normal * dot(normal, gradient);
    return normalize(normal - gradient * _PainterlyMicro.y);
}

// 카메라와 무관한 월드 표면 좌표에 색면을 고정합니다. 고주파 화면 그레인은 사용하지 않습니다.
float PainterlyBrush(float3 position)
{
    float3 uvw = position / _PainterlySettings.w;
    float broad = _SculptNoise.SampleLevel(sampler_linear_repeat, uvw, 2).r;
    float offset = _SculptNoise.SampleLevel(sampler_linear_repeat, uvw * 0.47 + 0.31, 2.5).r;
    return (broad * 0.7 + offset * 0.3 - 0.5) * 2;
}

// 넓은 구간의 입체 필드로 하늘광 가림을 근사합니다. 작은 색 노이즈 대신 큰 겹침과 오목한 부분을 구분합니다.
float PainterlySkyVisibility(float3 position, float3 normal)
{
    float3 direction = normalize(float3(0, 1, 0) + normal * 0.3);
    float visibility = 0;
    [unroll]
    for (int index = 0; index < 3; index++)
    {
        float distance = 450 + index * 550;
        float3 samplePosition = position + normal * 220 + direction * distance;
        float field = HybridBaseField(samplePosition).x;
        visibility += smoothstep(-180, distance * 0.45, field);
    }
    return visibility / 3;
}

#include "CloudPainterlyRelief.hlsl"

// 모든 회화풍 후보에 동일한 광량과 공기 원근을 마지막에 적용합니다.
float3 PainterlyFinishSurface(float3 shade, float3 position)
{
    shade *= (0.88 + 0.12 * saturate(_HybridLightSettings.x)) * _PainterlyMicro.z;
    float air = smoothstep(_HybridAir.x, max(_HybridAir.x + 1, _HybridAir.y),
        length(position - _HybridCamera.xyz)) * _HybridAir.z;
    return lerp(shade, _HybridAirColor.rgb, saturate(air));
}

// 이전 점무늬 제거 실험은 비교를 위해 유지합니다. 출력에는 opacity를 곱하지 않습니다.
float3 PainterlyLegacySurfaceLight(float3 position, float3 normal, float opticalDepth)
{
    normal = PainterlyDetailNormal(position, normal);
    float facing = dot(normal, normalize(_HybridLightDirection.xyz));
    float upward = saturate(normal.y * 0.5 + 0.5);
    float visibility = exp(-max(0, opticalDepth) * _PainterlySettings.y * 0.16);
    float detailLight = 1;
    float shadowForm = 1;
    if (_HybridSculpt.x > 1.5 && _HybridSculpt.x < 2.5)
    {
        // 그늘은 큰 덩어리의 방향으로 연결하고 작은 요철의 기울기는 직접 빛받는 면에 주로 남깁니다.
        float3 broadNormal = PainterlyFieldNormal(position, max(100, _PainterlyShadowShape.y));
        float broadFacing = dot(broadNormal, normalize(_HybridLightDirection.xyz));
        detailLight = smoothstep(-0.05, 0.65, broadFacing) * visibility;
        float detailWeight = lerp(_PainterlyShadowShape.x, 0.23, detailLight);
        facing = lerp(broadFacing, facing, detailWeight);
        upward = saturate(broadNormal.y * 0.5 + 0.5);
        float skyVisibility = PainterlySkyVisibility(position, broadNormal);
        shadowForm = lerp(0.80, 1.02, saturate(skyVisibility * 0.7 + upward * 0.3));
    }
    float wrapped = saturate((facing + 0.48) / 1.48);
    float brush = PainterlyBrush(position) * _PainterlySettings.z;
    float coordinate = saturate(wrapped * lerp(0.42, 1, visibility) + brush);
    if (_HybridSculpt.x > 1.5 && _HybridSculpt.x < 2.5)
    {
        // 코팅 연구는 넓은 청색 몸체와 좁은 밝은 면을 분리합니다. 화면 방향은 사용하지 않습니다.
        coordinate = saturate((facing * 0.72 + 0.23) * lerp(0.45, 1, visibility) + brush * detailLight);
    }
    float fill = 0.10 + upward * 0.12;
    float3 shadow = lerp(_PainterlyShadow.rgb, _PainterlyMid.rgb, fill);
    shadow *= shadowForm;
    float3 shade = lerp(shadow, _PainterlyMid.rgb, smoothstep(0.08, 0.58, coordinate));
    shade = lerp(shade, _PainterlyLight.rgb, smoothstep(0.42, 0.92, coordinate));
    if (_HybridSculpt.x > 1.5 && _HybridSculpt.x < 2.5)
    {
        // 색 그레인은 명시적으로 선택할 때만 사용합니다. 기본값 0은 그늘의 점무늬를 완전히 제거합니다.
        if (_PainterlyShadowShape.z > 0)
        {
            float tissue = 1 + (PainterlyGrain(position) - 0.5) * _PainterlyShadowShape.z;
            shade *= lerp(tissue, 1, smoothstep(0.25, 0.8, coordinate));
        }
    }
    return PainterlyFinishSurface(shade, position);
}

// 새 코팅 구름에서만 단계별 입체 명암을 선택합니다. 기존 형상과 기본 제작용 셰이더는 유지합니다.
float3 PainterlySurfaceLight(float3 position, float3 normal, float opticalDepth)
{
    if (_HybridSculpt.x > 1.5 && _HybridSculpt.x < 2.5 && _PainterlyReliefSettings.x > 0)
    {
        return PainterlyFinishSurface(PainterlyLayeredLight(position), position);
    }
    return PainterlyLegacySurfaceLight(position, normal, opticalDepth);
}

#endif
