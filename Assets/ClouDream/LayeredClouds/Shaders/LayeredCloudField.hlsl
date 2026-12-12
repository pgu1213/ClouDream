#ifndef CLOUDREAM_LAYERED_FIELD_INCLUDED
#define CLOUDREAM_LAYERED_FIELD_INCLUDED

struct CloudInstance
{
    float4 centerAndShape;
    float4 inverseScaleAndDistance;
    float4 rotation;
};

struct CloudCell
{
    uint offset;
    uint count;
    float bottom;
    float top;
};

StructuredBuffer<CloudInstance> _Instances;
StructuredBuffer<CloudCell> _CloudCells;
StructuredBuffer<float4> _CloudRegions;
StructuredBuffer<uint> _CloudIndices;
StructuredBuffer<float4> _ShapeBounds;
Texture3D<float> _TowerNear, _SeaNear, _IsleNear;
// Distance, distance blurred over a puff, over a mass, random per puff.
Texture3D<float4> _TowerFar, _SeaFar, _IsleFar;
Texture2D<float4> _CloudSurface;
Texture2D<float> _CeilingCoverage;
Texture2D<float4> _FarSeaRelief;
SamplerState sampler_LinearClamp;
SamplerState sampler_FarSeaRelief;
float4 _TowerMinimum, _TowerInverseSize, _TowerNearDims, _TowerFarDims;
float4 _SeaMinimum, _SeaInverseSize, _SeaNearDims, _SeaFarDims;
float4 _IsleMinimum, _IsleInverseSize, _IsleNearDims, _IsleFarDims;
float4 _CloudGrid, _FieldAltitude, _FieldSettings, _MarchSettings;
float4 _SkyGridOffsets; // Sky cell and region offsets into the shared buffers.
float4 _SkySublayers; // Raft bottom/top, ceiling bottom/top.
float4 _FarSeaReliefScale;
// Height range of the encoded surface, top of the distant sea slab, ceiling
// base, height of the hills. The original field is 9.7, 18.5, 33 and 0.
float4 _LayoutSettings;
// The hills alone and their height over the hills around them, in shape
// units. Their shading: extra tilt of the near sea, tilt of the far banks,
// slope step, 1 when the field has hills; then 1 / crest height and the crest
// on the open shade, on the lit tone and on the light threshold; then the
// shade of a slope that faces away from the sun on the light threshold and on
// the lit tone, and the shade of a hollow on the same two.
Texture2D<float2> _CloudRelief;
float4 _HillSettings, _HillTone, _HillShade;
float4 _SunDirection, _SkySun, _SkyTop, _SkyMid, _SkyHorizon;
// Three-face painting, see Docs/CloudArtStyle. The key is a palette position.
float4 _StyleNormals; // raw, puff, mass, up
float4 _StyleEdge; // wrap, threshold, puff jitter, border softness
float4 _StyleHide; // sky occlusion, puff gap, cast shadow, shadow softness
float4 _StyleLit; // low, high, two-tone shade
float4 _StyleShade; // low, high, fill towards the sun, rim towards the sun
float4 _StyleBrush; // frequency, coarse, fine, on the cast shadow
float4 _StyleOutline; // width at the lit side, at the shade side, at the foot
float4 _StyleDistance; // start, end, fog distance, fog amount
float _RaySpread;
int _CloudRegionWidth;

// Up to ten ground and ten sky slots share a ray-ordered interval list.
#define CLOUD_CELL_CAPACITY 20
#define CLOUD_REGION_SHIFT 3

float3 ToField(float3 world)
{
    return (world.xzy - float3(0, 0, _FieldSettings.y)) * _FieldSettings.x;
}

float HillHeight(float2 position)
{
    return _CloudRelief.SampleLevel(sampler_LinearClamp, position / (2 * _CloudGrid.x) + .5, 0).x;
}

// +1 on a crest, -1 at the foot of a hill or in a hollow between hills.
float HillCrest(float2 position)
{
    float above = _CloudRelief.SampleLevel(sampler_LinearClamp, position / (2 * _CloudGrid.x) + .5, 0).y;
    return clamp(above * _HillTone.x, -1, 1);
}

// Slope over three terrain texels. A narrower step sees the facets of the
// bilinear height; on the far banks they drew stripes that slid in flight.
float2 HillSlope(float2 position)
{
    float e = _HillSettings.z;
    return float2(HillHeight(position + float2(e, 0)) - HillHeight(position - float2(e, 0)),
        HillHeight(position + float2(0, e)) - HillHeight(position - float2(0, e))) / (2 * e);
}

// Tilts a normal with the hill under it, as a sheared sheet tilts its gradient.
float3 HillTilt(float3 normal, float2 slope, float gain)
{
    return normalize(float3(normal.xy - gain * slope * normal.z, normal.z));
}

// Light on the hillside alone, apart from the puffs on it: above 0 on a
// slope that faces the sun, below 0 on one that faces away.
float HillLight(float2 slope, float gain, float3 sun)
{
    return dot(HillTilt(float3(0, 0, 1), slope, gain), sun) - sun.z;
}

// What the hills add to the light threshold (x) and to the lit tone (y). The
// slopes away from the sun and the hollows only darken: a brighter tone on the
// sunny side saturates the palette and the puffs on it go flat. Under a high
// sun a hill reads by the shade at its foot.
float2 HillShade(float crest, float hillLight)
{
    float away = max(0, -hillLight), low = max(0, -crest);
    return float2(_HillTone.w * crest - _HillShade.x * away - _HillShade.z * low,
        _HillTone.z * crest - _HillShade.y * away - _HillShade.w * low);
}

float FarRootCoverage(float2 position)
{
    return _CloudSurface.SampleLevel(sampler_LinearClamp, position / (2 * _CloudGrid.x) + .5, 0).w;
}

static const float FarRootStart = .13;

float FarRootHandoff(float distance)
{
    return smoothstep(_FieldSettings.z * FarRootStart, _FieldSettings.z * .168, distance);
}

float SeaDistanceFade(float distance)
{
    return smoothstep(_FieldSettings.z * .29, _FieldSettings.z * .69, distance);
}

// The distant sea is a height field inside this slab. Holes in the coverage
// drop below the floor, so a ray passes on to the banks behind them.
static const float FarSeaFloor = -8.4;
#define FarSeaTop (_LayoutSettings.y)

bool IsSea(uint shape) { return shape >= 16 && shape < 32; }
bool IsTower(uint shape) { return shape < 16; }

float DayCeilingAmount()
{
    // The fitted sunset and moonlight keys keep their original lighting.
    return smoothstep(.30, .62, _SunDirection.y);
}

float CeilingShadow(float3 p)
{
    float base = _LayoutSettings.z;
    float3 sun = _SunDirection.xzy;
    float shadow = 0;
    [branch] if (p.z < base && sun.z > 0)
    {
        float2 uv = (p.xy + sun.xy * ((base - p.z) / max(.05, sun.z))) / (2 * _CloudGrid.x) + .5;
        shadow = _CeilingCoverage.SampleLevel(sampler_LinearClamp, uv, 0) * smoothstep(0, 1.5, base - p.z);
    }
    return shadow;
}

float FarSeaMip(float distance)
{
    // Lateral half-resolution footprint. The longitudinal footprint of a
    // grazing ray is resolved by occlusion in the march, not by the filter,
    // so the domes keep rounded silhouettes instead of smearing into strata.
    return clamp(log2(max(1, distance * _RaySpread * 1.5 * _FarSeaReliefScale.y)), 0, 5);
}

// Top, bottom, body coverage and dome relief. Far clouds have a finite
// thickness, including where a ray sees a shelf from below.
float4 FarSeaBank(float2 position, float mip)
{
    float4 surface = _CloudSurface.SampleLevel(sampler_LinearClamp, position / (2 * _CloudGrid.x) + .5, 0);
    float shelf = _LayoutSettings.x * surface.x;
    float4 bank = float4(shelf - .8, shelf - .8, 0, 0);
    [branch] if (surface.y > .025)
    {
        float4 relief = _FarSeaRelief.SampleLevel(sampler_FarSeaRelief, position * _FarSeaReliefScale.x, mip);
        float coverage = surface.z;
        float support = surface.w;
        float lobes = relief.x - .44;
        float banks = relief.w - .5;
        float rim = smoothstep(.12, .84, surface.y + .24 * lobes + .18 * banks);
        float body = max(smoothstep(.22, .70, coverage + .16 * banks + .26 * lobes), support) * rim;
        float fullness = sqrt(saturate(body * 1.45));
        float center = shelf - .85 + (1 - fullness) * (.95 * lobes + .75 * banks);
        float crest = .07 + 5.2 * relief.x + 1.20 * banks + .62 * body + support * (1.1 + 2.4 * relief.x);
        bank = float4(center + max(.40, crest) * fullness, center - (1.6 + 3.1 * body + relief.x) * fullness,
            body, relief.x);
    }
    return bank;
}

float FarSeaHeight(float2 position, float mip, out float body, out float dome)
{
    float4 bank = FarSeaBank(position, mip);
    body = bank.z;
    dome = bank.w;
    return lerp(FarSeaFloor - .5, bank.x, smoothstep(.01, .17, body));
}

float FarSeaHeight(float2 position, float mip)
{
    float body, dome;
    return FarSeaHeight(position, mip, body, dome);
}

float CeilingCover(float3 p)
{
    float ceiling = CeilingShadow(p);
    return lerp(ceiling, smoothstep(.08, .72, ceiling), DayCeilingAmount());
}

// The same three faces as the volume: sunlit tops, open shade and deep gaps.
float FarSeaShade(float3 p, float dome, float mip, float distance)
{
    float3 sun = _SunDirection.xzy;
    float e = max(2.5, distance * _RaySpread * 3);
    float hx = FarSeaHeight(p.xy + float2(e, 0), mip);
    float hy = FarSeaHeight(p.xy + float2(0, e), mip);
    // On hills the banks take the dome normal and shadows from the height
    // without the hills, and the hills as the same smooth tilt as the near sea.
    bool hills = _HillSettings.w > 0;
    float hill = 0;
    [branch] if (hills)
    {
        hill = HillHeight(p.xy);
        hx -= HillHeight(p.xy + float2(e, 0)) - hill;
        hy -= HillHeight(p.xy + float2(0, e)) - hill;
    }
    float3 normal = normalize(float3(p.z - hx, p.z - hy, e));
    float hillLight = 0;
    [branch] if (hills)
    {
        float2 slope = HillSlope(p.xy);
        normal = HillTilt(normal, slope, _HillSettings.y);
        hillLight = HillLight(slope, _HillSettings.y, sun);
    }
    float facing = saturate((dot(normal, sun) + _StyleEdge.x) / (1 + _StyleEdge.x));
    float3 toSun = normalize(float3(sun.xy, max(sun.z, .06)));
    float occlusion = 0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float s = 4.5 * (1 + i * i * 1.6);
        float3 q = p + toSun * s;
        float height = FarSeaHeight(q.xy, mip);
        [branch] if (hills) height -= HillHeight(q.xy) - hill;
        occlusion += saturate((height - q.z) * .45);
    }
    float shadow = smoothstep(.10, .85, 1 - .42 * occlusion);
    float top = smoothstep(.12, .78, dome);
    float cover = CeilingCover(p);
    float soft = _StyleEdge.w * 3.4;
    float crest = hills ? HillCrest(p.xy) : 0;
    float2 hillShade = HillShade(crest, hillLight);
    float face = smoothstep(_StyleEdge.y - soft, _StyleEdge.y + soft,
        facing * lerp(1, .45 + .55 * top, _StyleHide.x) + hillShade.x);
    float lit = face * lerp(1, shadow, _StyleHide.z) * (1 - .9 * cover);
    float litTone = lerp(_StyleLit.x, _StyleLit.y, smoothstep(.45, 1, facing)) + hillShade.y;
    float open = saturate((normal.z * .5 + .5) * lerp(.55, 1, top) + _HillTone.y * crest);
    open = lerp(open, smoothstep(.38, .56, open), _StyleLit.z) * (1 - .35 * cover);
    return lerp(lerp(_StyleShade.x, _StyleShade.y, open), litTone, lit);
}

float FarSeaKey(float2 position, float distance, float mipBias)
{
    float mip = min(5, FarSeaMip(distance) + mipBias);
    float body, dome;
    float height = FarSeaHeight(position, mip, body, dome);
    return FarSeaShade(float3(position, height), dome, mip, distance);
}

float TowerRootHeight(CloudInstance tower, float3 local, uint shape)
{
    float inverseHeight = tower.inverseScaleAndDistance.z;
    float baseHeight = tower.centerAndShape.z + .04 / inverseHeight;
    float topHeight = tower.centerAndShape.z + _ShapeBounds[shape * 2 + 1].z / inverseHeight;
    // The column becomes visible where it leaves the sea datum. The sea
    // crosses it at about a fifth of that visible height.
    float visibleBase = max(baseHeight, tower.rotation.z + 2.55);
    float visibleHeight = max(2, topHeight - visibleBase);
    // Undo the horizontal scale after rotating into the tower frame. One
    // texture tile has 64 domes, so these are 2.5- and 5.8-unit root puffs.
    float2 rootPosition = local.xy / abs(tower.inverseScaleAndDistance.xy);
    float2 uv = rootPosition * (1.0 / 160) + tower.centerAndShape.xy * .017;
    float small = _FarSeaRelief.SampleLevel(sampler_FarSeaRelief, uv, 0).x;
    float large = _FarSeaRelief.SampleLevel(sampler_FarSeaRelief, uv * .43 + .37, 0).x;
    float lobes = max(small * .8, large) - .42;
    return visibleBase + visibleHeight * .19 + (1.2 + .09 * visibleHeight) * 1.9 * lobes;
}

// A sea patch on a hill leans with it: rotation.zw holds the slope of the
// ground under it (zero on the flat shelves), and z is sheared along it.
float2 SeaSlope(CloudInstance cloud)
{
    return IsSea((uint)cloud.centerAndShape.w) ? cloud.rotation.zw : 0;
}

// Ceilings mark rotation.w; sea patches use it for their slope.
bool IsRoof(CloudInstance cloud)
{
    return cloud.centerAndShape.w >= 32 && cloud.rotation.w > .5;
}

float3 ToLocalDirection(CloudInstance cloud, float3 d)
{
    float2 rotation = cloud.rotation.xy;
    d.z -= dot(SeaSlope(cloud), d.xy);
    return float3(dot(d.xy, rotation), dot(d.xy, float2(-rotation.y, rotation.x)), d.z)
        * cloud.inverseScaleAndDistance.xyz;
}

float3 AtlasUv(float4 dims, float3 uv, uint slice)
{
    return (uv * (dims.xyz - 1) + float3(.5, .5, slice * dims.z + .5)) / dims.xyw;
}

float AtlasDistance(Texture3D<float> atlas, float4 dims, float3 uv, uint slice)
{
    return atlas.SampleLevel(sampler_LinearClamp, AtlasUv(dims, uv, slice), 0);
}

float AtlasDistance(Texture3D<float4> atlas, float4 dims, float3 uv, uint slice)
{
    return atlas.SampleLevel(sampler_LinearClamp, AtlasUv(dims, uv, slice), 0).x;
}

// Local distance, puff distance, mass distance and the random value of a puff.
static const float PuffBand = .8;
static const float MassBand = 1.6;

float4 ReadLocalForm(uint shape, float3 local)
{
    bool sea = IsSea(shape), isle = shape >= 32;
    float4 lo = isle ? _IsleMinimum : sea ? _SeaMinimum : _TowerMinimum;
    float3 uv = (local - lo.xyz) * (isle ? _IsleInverseSize.xyz : sea ? _SeaInverseSize.xyz : _TowerInverseSize.xyz);
    if (any(uv < 0) || any(uv > 1)) return float4(lo.w, PuffBand, MassBand, .5);
    float4 form;
    if (isle) form = _IsleFar.SampleLevel(sampler_LinearClamp, AtlasUv(_IsleFarDims, uv, shape - 32), 0);
    else if (sea) form = _SeaFar.SampleLevel(sampler_LinearClamp, AtlasUv(_SeaFarDims, uv, shape - 16), 0);
    else form = _TowerFar.SampleLevel(sampler_LinearClamp, AtlasUv(_TowerFarDims, uv, shape), 0);
    form.xyz = (form.xyz * 2 - 1) * float3(lo.w, PuffBand, MassBand);
    return form;
}

float ReadLocalDistance(uint shape, float3 local, float lod)
{
    bool sea = IsSea(shape), isle = shape >= 32;
    float4 lo = isle ? _IsleMinimum : sea ? _SeaMinimum : _TowerMinimum;
    float3 uv = (local - lo.xyz) * (isle ? _IsleInverseSize.xyz : sea ? _SeaInverseSize.xyz : _TowerInverseSize.xyz);
    // All faces of each baked slice have positive clearance. A ray outside
    // the box is empty, and cannot sample a neighboring packed slice.
    if (any(uv < 0) || any(uv > 1)) return lo.w;
    float result;
    if (isle)
    {
        shape -= 32;
        if (lod >= 1) result = AtlasDistance(_IsleFar, _IsleFarDims, uv, shape);
        else
        {
            result = AtlasDistance(_IsleNear, _IsleNearDims, uv, shape);
            if (lod > 0) result = lerp(result, AtlasDistance(_IsleFar, _IsleFarDims, uv, shape), lod);
        }
    }
    else if (sea)
    {
        shape -= 16;
        if (lod >= 1) result = AtlasDistance(_SeaFar, _SeaFarDims, uv, shape);
        else
        {
            result = AtlasDistance(_SeaNear, _SeaNearDims, uv, shape);
            if (lod > 0) result = lerp(result, AtlasDistance(_SeaFar, _SeaFarDims, uv, shape), lod);
        }
    }
    else
    {
        if (lod >= 1) result = AtlasDistance(_TowerFar, _TowerFarDims, uv, shape);
        else
        {
            result = AtlasDistance(_TowerNear, _TowerNearDims, uv, shape);
            if (lod > 0) result = lerp(result, AtlasDistance(_TowerFar, _TowerFarDims, uv, shape), lod);
        }
    }
    return lo.w * (result * 2 - 1);
}

float3 SafeDirection(float3 d)
{
    return (d < 0 ? -1 : 1) * max(abs(d), 1e-6);
}

float2 RayBox(float3 ro, float3 inv, float3 lo, float3 hi)
{
    float3 a = (lo - ro) * inv;
    float3 b = (hi - ro) * inv;
    float3 n = min(a, b), f = max(a, b);
    return float2(max(n.x, max(n.y, n.z)), min(f.x, min(f.y, f.z)));
}

float2 CandidateInterval(uint id, float3 ro, float3 rd, float2 limits, float seaEnd)
{
    CloudInstance cloud = _Instances[id];
    uint shape = (uint)cloud.centerAndShape.w;
    float3 origin = ToLocalDirection(cloud, ro - cloud.centerAndShape.xyz);
    float3 inv = rcp(SafeDirection(ToLocalDirection(cloud, rd)));
    float2 hit = RayBox(origin, inv, _ShapeBounds[shape * 2].xyz, _ShapeBounds[shape * 2 + 1].xyz);
    if (IsSea(shape)) hit.y = min(hit.y, seaEnd);
    return float2(max(hit.x, limits.x), min(hit.y, limits.y));
}

float2 AltitudeInterval(float2 bounds, float origin, float inv)
{
    if (bounds.x >= bounds.y) return float2(1e8, -1e8);
    float2 times = (bounds - origin) * inv;
    return float2(min(times.x, times.y), max(times.x, times.y));
}

float CloudHash(float2 p)
{
    float3 q = frac(p.xyx * float3(.1031, .1030, .0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float ViewLod(CloudInstance instance, float3 ro)
{
    float3 offset = instance.centerAndShape.xyz - ro;
    return smoothstep(72 * 72, 114 * 114, dot(offset, offset));
}

float SampleStep(float t)
{
    return _MarchSettings.z + min(t * .0013, 1.15);
}

void EnterCell(float3 ro, float3 rd, float t, int2 direction, float2 delta, out int2 cell, out float2 exits)
{
    float2 p = (ro.xy + rd.xy * t + _CloudGrid.x) * _CloudGrid.y;
    cell = (int2)floor(p);
    exits = t + ((direction > 0 ? 1 - frac(p) : frac(p)) * delta);
}

float FormHash(float3 p)
{
    p = frac(p * .1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

float FormNoise(float3 p)
{
    float3 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    float4 low = float4(FormHash(i), FormHash(i + float3(1, 0, 0)), FormHash(i + float3(0, 1, 0)), FormHash(i + float3(1, 1, 0)));
    float4 high = float4(FormHash(i + float3(0, 0, 1)), FormHash(i + float3(1, 0, 1)), FormHash(i + float3(0, 1, 1)),
        FormHash(i + 1));
    float4 plane = lerp(low, high, f.z);
    float2 edge = lerp(plane.xz, plane.yw, f.x);
    return lerp(edge.x, edge.y, f.y);
}

float BrushNoise(float3 p)
{
    return FormNoise(p) * .5 + FormNoise(p * 2.03 + 7) * .3 + FormNoise(p * 4.1 + 3) * .2;
}

float CloudRandom(CloudInstance cloud)
{
    return frac(dot(cloud.centerAndShape.xy, float2(.1237, .3719)));
}

float3 ToFieldGradient(CloudInstance cloud, float3 gradient)
{
    gradient *= cloud.inverseScaleAndDistance.xyz;
    float2 r = cloud.rotation.xy;
    float3 field = float3(gradient.x * r.x - gradient.y * r.y, gradient.x * r.y + gradient.y * r.x, gradient.z);
    field.xy -= SeaSlope(cloud) * field.z;
    return field;
}

// Distance along a shadow ray. The wide mass channel carries the ray over
// open air, the narrow one gives the contact.
float ShadowDistance(uint shape, float3 local)
{
    float4 form = ReadLocalForm(shape, local);
    return form.x > .36 ? max(form.x, form.z - .30) : form.x;
}

#define CLOUD_SHADOW_BUDGET 46

float TraceSunOccluder(CloudInstance cloud, float3 p, float3 sun, float2 range, float stride, inout int budget, float visible)
{
    uint shape = (uint)cloud.centerAndShape.w;
    float scale = cloud.inverseScaleAndDistance.w;
    float3 origin = ToLocalDirection(cloud, p - cloud.centerAndShape.xyz);
    float3 direction = ToLocalDirection(cloud, sun);
    float2 hit = RayBox(origin, rcp(SafeDirection(direction)), _ShapeBounds[shape * 2].xyz, _ShapeBounds[shape * 2 + 1].xyz);
    float t = max(hit.x, range.x), end = min(hit.y, range.y);
    [loop] while (t < end && budget > 0 && visible > .02)
    {
        budget--;
        float d = ShadowDistance(shape, origin + direction * t) * scale;
        visible = min(visible, saturate(.5 + d / (.14 * scale + .04 * t)));
        // Strides grow smoothly with distance and effort. A count that drops in
        // whole steps would draw rings of equal distance across the shade.
        float grow = stride * (1 + .06 * (CLOUD_SHADOW_BUDGET - budget));
        t += clamp(d * .85, (.09 * scale + .02 * t) * grow, 1.1 * scale * grow);
    }
    return visible;
}

// Sun visibility through the cloud itself and the clouds in front of the sun.
float SunVisibility(float3 p, float start, float distance, bool roof)
{
    float3 sun = normalize(float3(_SunDirection.xz, max(_SunDirection.y, .06)));
    float stride = 1 + 1.6 * smoothstep(160, 460, distance);
    int budget = CLOUD_SHADOW_BUDGET;
    float3 inv = rcp(SafeDirection(sun));
    float end = (_FieldAltitude.y - p.z) * inv.z;
    int2 direction = sun.xy < 0 ? -1 : 1;
    float2 delta = abs(inv.xy) * _CloudGrid.w;
    int2 cell;
    float2 exits;
    EnterCell(p, sun, 0, direction, delta, cell, exits);
    float visible = 1, t = start;
    int width = (int)_CloudGrid.z;
    [loop] for (int i = 0; i < 9 && t < end && budget > 0 && visible > .02; i++)
    {
        if (any(cell < 0) || any(cell >= width)) break;
        float cellEnd = min(min(exits.x, exits.y), end);
        int index = cell.y * width + cell.x;
        CloudCell bin = _CloudCells[index];
        if (p.z + sun.z * t < bin.top)
        {
            // Sea banks only shade their own surroundings.
            uint count = i < 3 ? bin.count & 255u : bin.count >> 8;
            [loop] for (uint j = 0; j < count && budget > 0 && visible > .02; j++)
                visible = TraceSunOccluder(_Instances[_CloudIndices[bin.offset + j]], p, sun, float2(t, cellEnd), stride, budget, visible);
        }
        [branch] if (p.z + sun.z * cellEnd > _SkySublayers.x && p.z + sun.z * t < (roof ? _SkySublayers.w : _SkySublayers.y))
        {
            CloudCell sky = _CloudCells[index + (int)_SkyGridOffsets.x];
            uint count = sky.count >> 8;
            [loop] for (uint j = 0; j < count && budget > 0 && visible > .02; j++)
            {
                CloudInstance raft = _Instances[_CloudIndices[sky.offset + j]];
                // The ceilings shade the sea through their coverage map and
                // each other directly.
                if (raft.rotation.w < .5 || (roof && i < 2))
                    visible = TraceSunOccluder(raft, p, sun, float2(t, cellEnd), stride, budget, visible);
            }
        }
        t = max(t, cellEnd);
        if (exits.x <= exits.y) { cell.x += direction.x; exits.x += delta.x; }
        else { cell.y += direction.y; exits.y += delta.y; }
    }
    return visible;
}

struct CloudForm
{
    float3 raw, puff, mass; // field-space normals
    float4 value;
    float3 local;
};

CloudForm ReadForm(CloudInstance cloud, float3 p, float near)
{
    const float e = .13;
    const float2 k = float2(1, -1);
    uint shape = (uint)cloud.centerAndShape.w;
    CloudForm form;
    form.local = ToLocalDirection(cloud, p - cloud.centerAndShape.xyz);
    float4 a = ReadLocalForm(shape, form.local + k.xyy * e), b = ReadLocalForm(shape, form.local + k.yyx * e);
    float4 c = ReadLocalForm(shape, form.local + k.yxy * e), d = ReadLocalForm(shape, form.local + k.xxx * e);
    form.value = ReadLocalForm(shape, form.local);
    form.raw = normalize(ToFieldGradient(cloud, k.xyy * a.x + k.yyx * b.x + k.yxy * c.x + k.xxx * d.x) + 1e-5);
    [branch] if (near > .01)
    {
        // Close to the camera the fine atlas carries the creases.
        const float n = .06;
        float4 fine = float4(ReadLocalDistance(shape, form.local + k.xyy * n, 0), ReadLocalDistance(shape, form.local + k.yyx * n, 0),
            ReadLocalDistance(shape, form.local + k.yxy * n, 0), ReadLocalDistance(shape, form.local + k.xxx * n, 0));
        float3 normal = normalize(ToFieldGradient(cloud, k.xyy * fine.x + k.yyx * fine.y + k.yxy * fine.z + k.xxx * fine.w) + 1e-5);
        form.raw = normalize(lerp(form.raw, normal, near) + 1e-5);
        form.value.x = lerp(form.value.x, dot(fine, .25), near);
    }
    form.puff = normalize(ToFieldGradient(cloud, k.xyy * a.y + k.yyx * b.y + k.yxy * c.y + k.xxx * d.y) + 1e-5);
    form.mass = normalize(ToFieldGradient(cloud, k.xyy * a.z + k.yyx * b.z + k.yxy * c.z + k.xxx * d.z) + 1e-5);
    return form;
}

// Palette position of a visible point: sunlit face, open shade or deep shade,
// split by a torn border along the puffs (Docs/CloudArtStyle, 4).
float PaintCloud(uint id, uint neighborId, float neighborBlend, float3 p, float3 rd, float t)
{
    CloudInstance cloud = _Instances[id];
    float near = 1 - smoothstep(6, 18, t / cloud.inverseScaleAndDistance.w);
    CloudForm form = ReadForm(cloud, p, near);
    float scale = cloud.inverseScaleAndDistance.w;
    [branch] if (neighborBlend > .04)
    {
        // Overlapping patches are one surface; their forms merge as well.
        CloudForm other = ReadForm(_Instances[neighborId], p, 0);
        float w = neighborBlend * .5;
        form.raw = normalize(lerp(form.raw, other.raw, w) + 1e-5);
        form.puff = normalize(lerp(form.puff, other.puff, w) + 1e-5);
        form.mass = normalize(lerp(form.mass, other.mass, w) + 1e-5);
        form.value = lerp(form.value, other.value, w);
    }
    // The line where two patches meet is a fold like any other.
    float fold = saturate(neighborBlend * 1.1);
    float3 sun = _SunDirection.xzy;
    // Small puffs merge into masses before the large ones do. The sea keeps
    // its puffs out to the distances of the style sheets (Docs/CloudArtStyle, 5);
    // at 3 / scale a sheet went flat from t ~ 22.
    float reach = IsSea((uint)cloud.centerAndShape.w) ? 1.75 : 3;
    float far = smoothstep(_StyleDistance.x, _StyleDistance.y, t * reach / scale);
    float3 normal = normalize(form.raw * (_StyleNormals.x + .20 * near) + form.puff * (_StyleNormals.y * lerp(1, .40, far)) +
        form.mass * (_StyleNormals.z * lerp(1, 2.4, far)) + float3(0, 0, _StyleNormals.w));
    // The sheets on a hill already lean with it; the extra tilt shows the
    // hill from the air, a sunlit slope and a shaded one. The slope away from
    // the sun and the hollows go into shade sooner (HillShade).
    float crest = 0, hillLight = 0;
    [branch] if (_HillSettings.w > 0 && IsSea((uint)cloud.centerAndShape.w))
    {
        float2 slope = HillSlope(p.xy);
        normal = HillTilt(normal, slope, _HillSettings.x);
        crest = HillCrest(p.xy);
        hillLight = HillLight(slope, _HillSettings.y, sun);
    }
    float2 hillShade = HillShade(crest, hillLight);
    float facing = saturate((dot(normal, sun) + _StyleEdge.x) / (1 + _StyleEdge.x));
    float tuft = smoothstep(-.10, .16, form.value.y - form.value.x) * (1 - .45 * fold);
    float hollow = smoothstep(-.30, .42, form.value.z - form.value.x) * (1 - .30 * fold);

    float random = CloudRandom(cloud);
    // A stroke smaller than a march pixel only adds grain: the brush thins out by
    // its size on screen (local units per pixel), the fine one first.
    float footprint = t * _RaySpread / scale;
    float coarse = (BrushNoise(form.local * _StyleBrush.x + random * 11) - .5) * (1 - smoothstep(.06, .25, footprint));
    float fine = (BrushNoise(form.local * (_StyleBrush.x * 3.1) + 4) - .5) * (1 - smoothstep(.015, .05, footprint));
    float jitter = ((form.value.w - .5) * _StyleEdge.z + fine * _StyleBrush.z) * lerp(1, .25, far) +
        coarse * (_StyleBrush.y * lerp(1, .6, far));
    float soft = _StyleEdge.w * lerp(1, 2.6, far);
    float shadowSoft = _StyleHide.w * lerp(1, 1.8, far);
    float open = smoothstep(.10, .85, hollow * .55 + .45 * saturate(form.mass.z * .5 + .5));
    float edge = facing * lerp(1, open, _StyleHide.x) * lerp(1, tuft, _StyleHide.y * (1 - .7 * far)) + jitter +
        hillShade.x;
    float face = smoothstep(_StyleEdge.y - soft, _StyleEdge.y + soft, edge);

    float cover = CeilingCover(p);
    float lit = face * (1 - .9 * cover);
    [branch] if (lit > .01)
    {
        // Start on the surface wherever the march sample lies in the rim.
        float3 origin = p + form.puff * (max(0, .05 - form.value.x) * scale);
        float shadow = SunVisibility(origin, .42 * scale, t, IsRoof(cloud));
        shadow = smoothstep(.5 - shadowSoft, .5 + shadowSoft, shadow + jitter * _StyleBrush.w);
        lit *= lerp(1, shadow, _StyleHide.z);
    }
    float litTone = lerp(_StyleLit.x, _StyleLit.y, smoothstep(.45, 1, facing * lerp(.74, 1, open) * lerp(.90, 1, tuft) + (tuft - .5) * .22 + fine * .12)) +
        hillShade.y;
    float ambient = saturate((lerp(normal.z, form.puff.z, .45) * .5 + .5) * lerp(.60, 1, hollow) +
        jitter * .60 + (form.value.w - .5) * .20 + coarse * .22 * (1 - .6 * far) + (tuft - .5) * (.08 + .16 * near));
    // A gap on the sunny side is filled by the light of its own walls.
    ambient = saturate(ambient + .20 * saturate(dot(form.mass, sun)) + _HillTone.y * crest);
    ambient = lerp(ambient, smoothstep(.36, .74, ambient), _StyleLit.z);
    // The sunlit sea under a ceiling or a raft returns some light. Sea patches
    // on the hills stand up to the height of the hills (_LayoutSettings.w) higher.
    float skyFloor = 10 + (IsSea((uint)cloud.centerAndShape.w) ? _LayoutSettings.w : 0);
    float bounce = saturate(-form.mass.z) * (IsRoof(cloud) || cloud.centerAndShape.z > skyFloor ? .66 : .15) *
        (1 + (coarse * 1.5 + fine * .9) * (1 - .6 * far));
    ambient = max(ambient * (1 - .35 * cover), bounce * (1 - .4 * cover));
    float towards = saturate(dot(rd, sun));
    float shadeTone = lerp(_StyleShade.x, _StyleShade.y, ambient) + _StyleShade.z * ambient * towards;
    float rim = pow(saturate(1 - abs(dot(form.puff, rd))), 3);
    return saturate(lerp(shadeTone, litTone, lit) + _StyleShade.w * pow(towards, 4) * rim * (1 - lit));
}

// Width of the loose outline in local units: crisp on the lit side, torn on
// the shade side and underneath.
float OutlineWidth(CloudInstance cloud, uint shape, float3 local, float t)
{
    float3 lo = _ShapeBounds[shape * 2].xyz, hi = _ShapeBounds[shape * 2 + 1].xyz;
    float3 rel = (local - (lo + hi) * .5) / (hi - lo) * 2;
    float3 sun = normalize(ToLocalDirection(cloud, _SunDirection.xzy));
    float side = saturate(smoothstep(.15, -.55, dot(rel, sun)) * .8 + smoothstep(-.35, -.95, rel.z) * .6);
    float noise = FormNoise(local * 2.6 + CloudRandom(cloud) * 9) * FormNoise(local * 7 + 2);
    return lerp(_StyleOutline.x, _StyleOutline.y, side) * (.25 + 3 * noise) * (1 - smoothstep(150, 300, t));
}

#define CLOUD_PAINT_LAYERS 3

float4 MarchCloudRange(float3 ro, float3 rd, float sceneT, float jitter, float2 range, float raySpread,
    int budget, out uint sampleCount, out float removedTowerWeight)
{
    int fullBudget = budget;
    sampleCount = 0;
    removedTowerWeight = 0;
    float3 inv = 1 / SafeDirection(rd);
    float edge = _CloudGrid.x;
    float2 interval = RayBox(ro, inv, float3(-edge, -edge, _FieldAltitude.x), float3(edge, edge, _FieldAltitude.y));
    float endT = min(min(interval.y, sceneT), range.y);
    float t = max(interval.x, range.x) + .0005;
    if (endT <= t) return float4(0, 0, _FieldSettings.z, sceneT);

    float transmittance = 1, first = _FieldSettings.z;
    float nativeWeight = 0;
    float farWeight = 0, seaKeySupport = 0, weightedFarDistance = 0, removedWeight = 0;
    float rootSeaWeight = 0, rootSubmersion = 0;
    // A ray is painted once per visible surface, at its mean depth.
    float layerWeight[CLOUD_PAINT_LAYERS], layerDistance[CLOUD_PAINT_LAYERS], layerBlend[CLOUD_PAINT_LAYERS];
    uint layerId[CLOUD_PAINT_LAYERS], layerNeighbor[CLOUD_PAINT_LAYERS];
    [unroll] for (int clear = 0; clear < CLOUD_PAINT_LAYERS; clear++)
    {
        layerWeight[clear] = layerDistance[clear] = layerBlend[clear] = 0;
        layerId[clear] = layerNeighbor[clear] = 0;
    }
    int layer = 0;
    float layerPeak = 0, layerEnd = 0;

    int gridWidth = (int)_CloudGrid.z;
    int2 direction = rd.xy < 0 ? -1 : 1;
    float2 delta = abs(inv.xy) * _CloudGrid.w;
    int2 cell;
    float2 exits;
    EnterCell(ro, rd, t, direction, delta, cell, exits);
    int2 previousRegion = -1;
    bool previousTowerOnly = false;
    float seaEnd = _FieldSettings.z * .69;
    float rootTop = .04 + .14 / _TowerInverseSize.z;
    float2 seaSlab = (_FieldAltitude.zw - ro.z) * inv.z;
    float seaEntry = min(seaSlab.x, seaSlab.y);
    float seaExit = min(seaEnd, max(seaSlab.x, seaSlab.y));
    bool hasSea = _FieldAltitude.z < _FieldAltitude.w;
    float2 raftRange = AltitudeInterval(_SkySublayers.xy, ro.z, inv.z);
    float2 roofRange = AltitudeInterval(_SkySublayers.zw, ro.z, inv.z);
    bool crossesSky = max(t, raftRange.x) < min(endT, raftRange.y) ||
        max(t, roofRange.x) < min(endT, roofRange.y);

    [loop] for (int cellStep = 0; cellStep < 196 && t < endT && budget > 0; cellStep++)
    {
        if (any(cell < 0) || any(cell >= gridWidth)) break;
        int2 region = cell >> CLOUD_REGION_SHIFT;
        bool towerOnly = !hasSea || t >= seaExit;
        if (any(region != previousRegion) || towerOnly != previousTowerOnly)
        {
            previousRegion = region;
            previousTowerOnly = towerOnly;
            int regionIndex = region.y * _CloudRegionWidth + region.x;
            float4 heights = _CloudRegions[regionIndex];
            float2 bounds = towerOnly ? heights.zw : heights.xy;
            const int side = 1 << CLOUD_REGION_SHIFT;
            float2 low = (region * side) * _CloudGrid.w - edge;
            float2 high = min((region + 1) * side, gridWidth) * _CloudGrid.w - edge;
            float2 exitT = ((direction > 0 ? high : low) - ro.xy) * inv.xy;
            float regionEnd = min(exitT.x, exitT.y);
            float2 ground = AltitudeInterval(bounds, ro.z, inv.z);
            float lo = max(t, ground.x) < min(regionEnd, ground.y) ? ground.x : 1e8;
            [branch] if (crossesSky && (max(t, raftRange.x) < min(regionEnd, raftRange.y) ||
                max(t, roofRange.x) < min(regionEnd, roofRange.y)))
            {
                float2 sky = AltitudeInterval(_CloudRegions[regionIndex + (int)_SkyGridOffsets.y].xy, ro.z, inv.z);
                if (max(t, sky.x) < min(regionEnd, sky.y)) lo = min(lo, sky.x);
            }
            // Skip regions outside the ray's altitude, then sweep the finer
            // patch cells only from the first possible entry into their slab.
            if (lo >= regionEnd)
            {
                t = regionEnd + .001;
                EnterCell(ro, rd, t, direction, delta, cell, exits);
                continue;
            }
            if (lo > t + .001)
            {
                t = lo + .0005;
                EnterCell(ro, rd, t, direction, delta, cell, exits);
                if (t >= endT || any(cell < 0) || any(cell >= gridWidth)) break;
            }
        }
        float cellEnd = min(min(exits.x, exits.y), endT);
        int cellIndex = cell.y * gridWidth + cell.x;
        CloudCell bin = _CloudCells[cellIndex];
        float2 ground = AltitudeInterval(float2(bin.bottom, bin.top), ro.z, inv.z);
        bool reachesSea = hasSea && max(t, ground.x) < seaExit && min(cellEnd, ground.y) > seaEntry;
        uint groundCount = max(t, ground.x) < min(cellEnd, ground.y) ?
            (reachesSea ? bin.count & 255u : bin.count >> 8) : 0;
        uint skyOffset = 0;
        uint candidates = groundCount;
        float cursor = max(t, ground.x);
        float cellLimit = min(cellEnd, ground.y);
        [branch] if (crossesSky && (max(t, raftRange.x) < min(cellEnd, raftRange.y) ||
            max(t, roofRange.x) < min(cellEnd, roofRange.y)))
        {
            CloudCell skyBin = _CloudCells[cellIndex + (int)_SkyGridOffsets.x];
            float2 sky = AltitudeInterval(float2(skyBin.bottom, skyBin.top), ro.z, inv.z);
            if (max(t, sky.x) < min(cellEnd, sky.y))
            {
                skyOffset = skyBin.offset;
                candidates += skyBin.count >> 8;
                cursor = max(t, min(groundCount > 0 ? ground.x : 1e8, sky.x));
                cellLimit = min(cellEnd, max(groundCount > 0 ? ground.y : -1e8, sky.y));
            }
        }

        if (candidates > 0 && cursor < cellLimit)
        {
            float2 intervals[CLOUD_CELL_CAPACITY];
            uint ids[CLOUD_CELL_CAPACITY];
            uint count = 0;
            float2 limits = float2(cursor, cellLimit);
            [loop] for (uint i = 0; i < groundCount; i++)
            {
                uint id = _CloudIndices[bin.offset + i];
                float2 hit = CandidateInterval(id, ro, rd, limits, seaEnd);
                if (hit.y <= hit.x) continue;
                intervals[count] = hit;
                ids[count++] = id;
            }
            [loop] for (uint skyIndex = 0; skyIndex < candidates - groundCount; skyIndex++)
            {
                uint id = _CloudIndices[skyOffset + skyIndex];
                float2 hit = CandidateInterval(id, ro, rd, limits, seaEnd);
                if (hit.y <= hit.x) continue;
                intervals[count] = hit;
                ids[count++] = id;
            }

            // March the occupied cell on one lattice. Only stop at a candidate's
            // entry, so shorter boxes do not restart integration on their exit.
            [loop] while (cursor < cellLimit && count > 0 && budget > 0 && transmittance > .04)
            {
                float nextEntry = cellLimit, activeEnd = cursor;
                uint active = 0;
                [loop] for (uint i = 0; i < count; i++)
                {
                    float2 hit = intervals[i];
                    if (cursor < hit.x) nextEntry = min(nextEntry, hit.x);
                    else if (cursor < hit.y)
                    {
                        active |= 1u << i;
                        activeEnd = max(activeEnd, hit.y);
                    }
                }
                if (active == 0)
                {
                    cursor = nextEntry;
                    continue;
                }

                budget--;
                sampleCount++;
                float limit = min(nextEntry, activeEnd) - cursor;
                // A ray that has grazed many edges finishes in longer strides
                // instead of ending in front of the cloud behind them.
                float ds = min(SampleStep(cursor) * (budget * 8 > fullBudget * 3 ? 1 : budget * 6 > fullBudget ? 2 : 4), limit);
                float at = cursor + ds * jitter;
                float3 samplePosition = ro + rd * at;
                float softness = max(_MarchSettings.y, min(.31, at * raySpread * .75));
                float seaSoftness = max(softness, min(.60, .14 + at * raySpread * 1.10));
                float sea = 100, nextSea = 100, tower = 100, isle = 100;
                float seaScale = 100, nextSeaScale = 100;
                uint nearSeaId = 0, nextSeaId = 0, towerId = 0, chosenId = 0;
                CloudInstance chosen;
                uint shape = 0;
                float3 local = 0;
                float nearest = 100;

                [loop] while (active != 0)
                {
                    uint i = firstbitlow(active);
                    active &= active - 1;
                    if (at >= intervals[i].y) continue;
                    uint id = ids[i];
                    CloudInstance candidate = _Instances[id];
                    uint candidateShape = (uint)candidate.centerAndShape.w;
                    float3 q = ToLocalDirection(candidate, samplePosition - candidate.centerAndShape.xyz);
                    float candidateD = ReadLocalDistance(candidateShape, q, ViewLod(candidate, ro));
                    // Past the narrow band the mass channel gives longer strides.
                    [branch] if (candidateD > .36)
                        candidateD = max(candidateD, (ReadLocalForm(candidateShape, q).z - .42) * .9);
                    candidateD *= candidate.inverseScaleAndDistance.w;
                    if (IsSea(candidateShape))
                    {
                        if (candidateD < sea)
                        {
                            nextSea = sea;
                            nextSeaId = nearSeaId;
                            nextSeaScale = seaScale;
                            sea = candidateD;
                            nearSeaId = id;
                            seaScale = candidate.inverseScaleAndDistance.w;
                        }
                        else if (candidateD < nextSea)
                        {
                            nextSea = candidateD;
                            nextSeaId = id;
                            nextSeaScale = candidate.inverseScaleAndDistance.w;
                        }
                    }
                    else if (IsTower(candidateShape) && candidateD < tower)
                    {
                        tower = candidateD;
                        towerId = id;
                    }
                    else if (candidateShape >= 32) isle = min(isle, candidateD);
                    if (candidateD >= nearest) continue;
                    nearest = candidateD;
                    chosenId = id;
                    chosen = candidate;
                    shape = candidateShape;
                    local = q;
                }

                float seaBlend = 0;
                // The atlas stores a finite positive band. A small world-scale
                // patch can saturate before the nominal softness reaches zero.
                // Keep that padding transparent, including in a smooth union.
                seaSoftness = min(seaSoftness, 1.72 * _SeaMinimum.w * seaScale);
                float mergeWidth = min(seaSoftness * 1.6, .62 * min(seaScale, nextSeaScale));
                if (nextSea < min(mergeWidth, .95 * _SeaMinimum.w * nextSeaScale) &&
                    sea < min(seaSoftness * .5 + mergeWidth * .25, .95 * _SeaMinimum.w * seaScale))
                {
                    seaBlend = saturate(1 - (nextSea - sea) / mergeWidth);
                    sea -= seaBlend * seaBlend * mergeWidth * .25;
                }

                float d = min(sea, min(tower, isle));
                float rootBlend = 0;
                if (shape < 32 && sea < min(.38, .95 * _SeaMinimum.w * seaScale) &&
                    tower < .38 && d < seaSoftness * .5 + .095)
                {
                    // The buried condensation plane shares one density field
                    // with the sea puffs along the visible shoulder of the root.
                    rootBlend = saturate(1 - abs(sea - tower) / .38);
                    d -= rootBlend * rootBlend * .095;
                }
                if (IsSea(shape)) softness = seaSoftness;
                float shell = 0, reach = softness * .5;
                [branch] if (shape < 16 || shape >= 32)
                {
                    float scale = chosen.inverseScaleAndDistance.w;
                    float widest = 1.6 * _StyleOutline.y * scale;
                    if (d < widest && at < 300)
                    {
                        shell = min(OutlineWidth(chosen, shape, local, at), .34) * scale;
                        reach = max(reach, shell);
                    }
                    else if (at < 300) reach = max(reach, widest);
                }
                if (d > reach)
                {
                    cursor = min(nextEntry, cursor + max(ds, d - reach));
                    continue;
                }
                // The thin outer strokes are crossed in longer strides.
                ds = min(max(ds, d * .5), limit);

                float rho = (1 - smoothstep(-softness * .5, softness * .5, d)) * _MarchSettings.x;
                if (shell > softness * .5)
                    rho += 3 * (1 - smoothstep(0, shell, d)) / chosen.inverseScaleAndDistance.w;
                if (shape >= 32 && shape < 35 && chosen.rotation.w < .5)
                {
                    // The flat base of a floating cloud thins out in strokes.
                    float foot = _StyleOutline.z;
                    float torn = FormNoise(local * 2.6 + 3) * .65 + FormNoise(local * 7) * .35 - .5;
                    rho *= lerp(.02, 1, smoothstep(-.1 * foot, foot, local.z + torn * foot * 1.9));
                }
                float farRootHandoff = 0;
                if (IsTower(shape) && local.z < _ShapeBounds[shape * 2 + 1].z * .55)
                {
                    farRootHandoff = FarRootHandoff(at);
                    if (local.z < rootTop)
                    {
                        float height = _ShapeBounds[shape * 2 + 1].z - .04;
                        float towerBody = smoothstep(.026, .12, (local.z - .04) / max(.01, height));
                        float seaRho = (1 - smoothstep(-seaSoftness * .5, seaSoftness * .5, sea)) * _MarchSettings.x;
                        rho = lerp(seaRho, rho, lerp(towerBody, 1, farRootHandoff));
                    }
                }
                float tr = exp(-rho * ds);
                float weight = transmittance * (1 - tr);
                if (weight > .001)
                {
                    // At long range the billow height, rather than the atlas
                    // condensation plane, sets the visible tower junction.
                    float distantRoot = 0, submersion = 0;
                    [branch] if (farRootHandoff > 0)
                    {
                        float rootHeight = TowerRootHeight(chosen, local, shape);
                        float edgeWidth = max(.14, at * raySpread * .9);
                        distantRoot = farRootHandoff * (1 - smoothstep(rootHeight - edgeWidth, rootHeight + edgeWidth,
                            samplePosition.z));
                        submersion = saturate((rootHeight - samplePosition.z) / (2.2 + edgeWidth * 4));
                    }
                    float seaFade = IsSea(shape) ? SeaDistanceFade(at) : 0;
                    float rootRemoved = weight * distantRoot;
                    removedTowerWeight += rootRemoved;
                    // Submerged tower density scatters as the sea around it,
                    // so the sea surface crosses the column on the puff line.
                    float rootSea = rootRemoved * .97;
                    rootSeaWeight += rootSea;
                    rootSubmersion += rootSea * submersion;
                    float nativeVisible = weight * (1 - seaFade) - rootRemoved;
                    float visibleWeight = nativeVisible + rootSea;
                    removedWeight += weight - visibleWeight;
                    if (visibleWeight > .001) first = min(first, at);

                    // Shadow keys merge before the optical handover. Isolated
                    // puffs between the front banks and the haze cannot retain
                    // a deep near-field shadow as their coverage thins out.
                    float seaKeyMix = IsSea(shape) ? smoothstep(_FieldSettings.z * .145, _FieldSettings.z * .42, at) : 0;
                    float analyticWeight = nativeVisible * seaKeyMix + rootSea;
                    float seaWeight = (IsSea(shape) ? nativeVisible : 0) + rootSea;
                    seaKeySupport += seaWeight;
                    farWeight += analyticWeight;
                    weightedFarDistance += seaWeight * at;
                    float lightWeight = visibleWeight - analyticWeight;
                    [branch] if (lightWeight > .0001)
                    {
                        if (layerWeight[layer] > 0 && at - layerEnd > max(1.1, at * .025) && layer < CLOUD_PAINT_LAYERS - 1)
                        {
                            layer++;
                            layerPeak = 0;
                        }
                        layerEnd = at;
                        layerWeight[layer] += lightWeight;
                        layerDistance[layer] += lightWeight * at;
                        if (lightWeight > layerPeak)
                        {
                            layerPeak = lightWeight;
                            layerId[layer] = chosenId;
                            bool root = rootBlend > .06;
                            layerNeighbor[layer] = root ? (IsSea(shape) ? towerId : nearSeaId) : nextSeaId;
                            layerBlend[layer] = root ? rootBlend : IsSea(shape) ? seaBlend * (1 - smoothstep(110, 160, at)) : 0;
                        }
                        nativeWeight += lightWeight;
                    }
                }
                transmittance *= tr;
                cursor += ds;
            }
        }

        if (transmittance <= .04) break;
        t = cellEnd;
        bool crossX = exits.x <= exits.y;
        if (crossX) { cell.x += direction.x; exits.x += delta.x; }
        else { cell.y += direction.y; exits.y += delta.y; }
    }

    float opacity = saturate(1 - transmittance - removedWeight);
    float key = 0, painted = 0;
    [loop] for (int l = 0; l <= layer; l++)
    {
        if (layerWeight[l] < max(.0001, .06 * nativeWeight)) continue;
        float at = layerDistance[l] / layerWeight[l];
        key += layerWeight[l] * PaintCloud(layerId[l], layerNeighbor[l], layerBlend[l], ro + rd * at, rd, at);
        painted += layerWeight[l];
    }
    key /= max(.0001, painted);
    [branch] if (seaKeySupport > .0001)
    {
        float distance = weightedFarDistance / seaKeySupport;
        // Thin puff rays merge faster across the speckle band. Dense
        // foreground banks retain the native lighting through this range.
        float thin = (1 - smoothstep(.12, .64, opacity)) *
            smoothstep(_FieldSettings.z * .13, _FieldSettings.z * .26, distance);
        float keyWeight = max(farWeight, seaKeySupport * thin);
        [branch] if (keyWeight > .0001)
        {
            // A submerged column is seen side-on. Its key comes from a wider
            // footprint, lit just under the puff line and shaded below it, so
            // a column of pixels does not repeat one surface sample.
            float rootShare = saturate(rootSeaWeight / seaKeySupport);
            float farKey = FarSeaKey(ro.xy + rd.xy * distance, distance, 2.5 * rootShare);
            float depthBelow = rootSubmersion / max(.0001, rootSeaWeight);
            farKey = saturate(farKey + rootShare * (.04 - .12 * depthBelow));
            key = lerp(key, farKey, saturate(keyWeight / max(.0001, nativeWeight + farWeight)));
        }
    }
    return float4(key, opacity, first, sceneT);
}

float4 MarchCloudField(float3 ro, float3 rd, float sceneT, float jitter, out uint sampleCount,
    out float removedTowerWeight)
{
    return MarchCloudRange(ro, rd, sceneT, jitter, float2(0, _FieldSettings.z), _RaySpread, 128,
        sampleCount, removedTowerWeight);
}

#endif
