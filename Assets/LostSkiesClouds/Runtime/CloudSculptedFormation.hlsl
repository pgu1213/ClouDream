#ifndef CLOUD_SCULPTED_FORMATION_INCLUDED
#define CLOUD_SCULPTED_FORMATION_INCLUDED

// x: 활성화, y: 어깨 폭, z: 상단 성장, w: 큰 덩어리 결합 폭 비율입니다.
float4 _HybridSculpt;
// 중간 굴곡 비중, 비대칭, 밑면 평탄화, 방향(라디안)입니다. 카메라와 시간은 입력하지 않습니다.
float4 _HybridSculptDetail;
// 중간/작은 굴곡의 강도와 주기입니다. 큰 봉우리와 별도로 날카로운 요철을 제한합니다.
float4 _HybridSculptNoise;
Texture3D<float> _HybridSculptVolume;

// 카메라 독립적인 입체 코팅 필드를 읽습니다. 정규화 도메인은 오프라인 생성기와 동일합니다.
float SculptedVolumeField(float3 position, float3 radius)
{
    float3 uvw = (position / radius - float3(-1.35, -1.15, -1.35)) / float3(2.7, 2.5, 2.7);
    if (any(uvw < 0) || any(uvw > 1))
    {
        return 60000;
    }
    return _HybridSculptVolume.SampleLevel(sampler_linear_clamp, uvw, 0) * min(radius.x, min(radius.y, radius.z));
}

// 넓은 하나의 밑단 위로 비대칭 봉우리와 어깨를 배치합니다. 모든 반경은 동일한 월드 미터 계약입니다.
void SculptedParent(int index, float3 radius, out float3 center, out float3 size)
{
    if (_HybridSculpt.x > 2.5)
    {
        // 레퍼런스의 분리된 두 기둥과 낮은 연결부를 가진 비대칭 골격입니다.
        center = float3(-0.02, -0.53, 0.02);
        size = float3(0.69, 0.15, 0.37);
        if (index == 1)
        {
            center = float3(-0.51, -0.31, 0.14);
            size = float3(0.27, 0.26, 0.29);
        }
        else if (index == 2)
        {
            center = float3(-0.57, 0.04, 0.16);
            size = float3(0.27, 0.25, 0.27);
        }
        else if (index == 3)
        {
            center = float3(0.24, -0.23, -0.08);
            size = float3(0.34, 0.33, 0.34);
        }
        else if (index == 4)
        {
            center = float3(0.31, 0.20, -0.12);
            size = float3(0.31, 0.39, 0.31);
        }
        else if (index == 5)
        {
            center = float3(0.35, 0.57, -0.10);
            size = float3(0.37, 0.28, 0.34);
        }
        else if (index == 6)
        {
            center = float3(-0.81, -0.51, 0.16);
            size = float3(0.19, 0.16, 0.22);
        }
        else if (index == 7)
        {
            center = float3(0.65, -0.46, -0.08);
            size = float3(0.25, 0.19, 0.25);
        }
        center.x *= _HybridSculpt.y;
        center.y *= _HybridSculpt.z;
        center *= radius;
        size *= radius;
        return;
    }
    center = float3(0, -0.45, 0);
    size = float3(0.80, 0.26, 0.62);
    if (index == 1)
    {
        center = float3(-0.46, -0.27, 0.06);
        size = float3(0.44, 0.32, 0.43);
    }
    else if (index == 2)
    {
        center = float3(0.46, -0.25, 0.02);
        size = float3(0.37, 0.29, 0.43);
    }
    else if (index == 3)
    {
        center = float3(-0.14, 0.02, -0.05);
        size = float3(0.48, 0.48, 0.47);
    }
    else if (index == 4)
    {
        center = float3(-0.20, 0.48, -0.07);
        size = float3(0.38, 0.38, 0.37);
    }
    else if (index == 5)
    {
        center = float3(0.39, 0.10, 0.10);
        size = float3(0.32, 0.35, 0.32);
    }
    if (index < 3)
    {
        center.x *= _HybridSculpt.y;
        size.x *= _HybridSculpt.y;
    }
    if (index >= 3)
    {
        center.y *= _HybridSculpt.z;
        size.y *= lerp(1, _HybridSculpt.z, 0.5);
    }
    center.x += center.y * _HybridSculptDetail.y * 0.12;
    center *= radius;
    size *= radius;
}

// 독립된 구체를 덧그리지 않고 같은 음수/양수 필드에 중간 크기 어깨를 융합합니다.
float SculptedCloudField(float3 position, float3 radius, int2 cell, out float characteristic)
{
    float sine, cosine;
    sincos(_HybridSculptDetail.w, sine, cosine);
    position.xz = float2(position.x * cosine - position.z * sine,
        position.x * sine + position.z * cosine);
    characteristic = min(radius.x, min(radius.y, radius.z)) * 0.32;
    float join = characteristic * _HybridSculpt.w;
    float field = 60000;
    [loop]
    for (int parent = 0; parent < 8; parent++)
    {
        if (parent >= 6 && _HybridSculpt.x < 2.5)
        {
            break;
        }
        float3 center;
        float3 size;
        SculptedParent(parent, radius, center, size);
        float body = ConceptEllipsoidField(position - center, size);
        // 구름의 몸체 법선이 중간 굴곡을 포함하므로 생성 후 큰 표면 변위가 필요하지 않습니다.
        if (body < characteristic)
        {
            [loop]
            for (int lobe = 0; lobe < 12; lobe++)
            {
                uint salt = 700u + (uint)(parent * 12 + lobe) * 7u;
                float3 direction = float3(CellRandom(cell, salt), CellRandom(cell, salt + 1u),
                    CellRandom(cell, salt + 2u)) * 2 - 1;
                if (parent == 0)
                {
                    // 넓은 밑단에서는 아래로 작은 구슬이 매달리지 않도록 상부와 옆면에만 조직을 둡니다.
                    direction.y = abs(direction.y) * 0.65 + 0.10;
                }
                direction *= rsqrt(max(0.0001, dot(direction, direction)));
                float scale = min(size.x, min(size.y, size.z));
                float lobeRadius = scale * lerp(0.29, 0.48, CellRandom(cell, salt + 3u)) * _HybridSculptDetail.x;
                float3 lobeCenter = center + size * direction * lerp(0.94, 1.06, CellRandom(cell, salt + 4u));
                float3 lobeSize = lobeRadius * float3(1, lerp(0.86, 1.1, CellRandom(cell, salt + 5u)), 1.03);
                float lobeField = ConceptEllipsoidField(position - lobeCenter, lobeSize);
                body = SmoothCloudUnion(body, lobeField, join * 0.42);
            }
        }
        field = SmoothCloudUnion(field, body, join);
    }
    // 중간 주파수 굴곡도 생성 필드에 포함합니다. 생성 후 정점을 밀지 않아 접힘과 삼각형 자국을 줄입니다.
    float billow = _SculptNoise.SampleLevel(sampler_linear_repeat, position / max(1000, _HybridSculptNoise.z) + 0.173, 1).r;
    float tissue = _SculptNoise.SampleLevel(sampler_linear_repeat, position / max(500, _HybridSculptNoise.w) + 0.613, 1.5).r;
    float upperMask = smoothstep(-0.72, -0.40, position.y / radius.y);
    field += ((billow - 0.48) * characteristic * _HybridSculptNoise.x
        + (tissue - 0.48) * characteristic * _HybridSculptNoise.y)
        * _HybridSculptDetail.x * upperMask;
    // 부드럽게 납작해지는 하단입니다. 거친 상자나 지지 타원체로 봉우리를 잘라내지 않습니다.
    float bottom = -radius.y * lerp(0.83, 0.68, _HybridSculptDetail.z);
    float plane = bottom - position.y;
    field = -SmoothCloudUnion(-field, -plane, join * 0.55);
    return field;
}

#endif
