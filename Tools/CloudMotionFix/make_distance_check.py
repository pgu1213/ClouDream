"""Create an independent raw-density GPU check of claimed safe traversal distances."""
from pathlib import Path
import re


def main():
    """Keep production distance decisions but independently sample fine/proxy without either acceleration cull."""
    source=Path('Tools/CloudProcedural/Unity/CloudProcedural.compute').read_text(encoding='utf-8-sig')
    start=source.index('float4 Medium(')
    end=source.index('// Query physical cloud occupancy',start)
    exact=source[start:end].replace('float4 Medium(', 'float4 MediumExact(')
    exact=exact.replace('if (outsideBounds > 0)','if (false)').replace('if (sourceEmpty > 0)','if (false)')
    extra=r'''
RWStructuredBuffer<float4> _VerifyOutput;
int _VerifyNodes;

// Generate reproducible sample directions independently of render jitter or camera movement.
float CheckRandom(uint value)
{
    value ^= value >> 16;
    value *= 2246822519u;
    value ^= value >> 13;
    value *= 3266489917u;
    return (value & 0xffffff) / 16777215.0;
}

// Verify empty intervals against uncullled source texture samples, clipping travel to the same spatial bin as runtime.
[numthreads(64,1,1)]
void VerifyDistance(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= 8192)
    {
        return;
    }
    uint index = id.x % max(_VerifyNodes, 1);
    RayBounds bounds = _RayBounds[index];
    float3 random = float3(CheckRandom(id.x * 3 + 17), CheckRandom(id.x * 3 + 38), CheckRandom(id.x * 3 + 59));
    float3 point = lerp(bounds.minimum.xyz, bounds.maximum.xyz, random);
    if (any(point <= _WorldMinimum) || any(point >= _WorldMaximum))
    {
        _VerifyOutput[id.x] = float4(-1,0,0,0);
        return;
    }
    float minimumScale, safe;
    Medium(point, false, minimumScale, safe);
    float ignored;
    float4 before = MediumExact(point, false, minimumScale, ignored);
    float3 direction = normalize(float3(CheckRandom(id.x + 913), CheckRandom(id.x + 1931), CheckRandom(id.x + 2731)) - .5);
    int3 cell = (int3)floor((point - _BinMinimum) / _BinSize);
    float3 boundary = _BinMinimum + float3(cell) * _BinSize;
    [unroll]
    for (int axis = 0; axis < 3; axis++)
    {
        if (direction[axis] >= 0)
        {
            boundary[axis] += _BinSize[axis];
        }
    }
    float3 exits = (boundary - point) * InverseRay(direction);
    float delta = .9 * min(safe, max(0, min(min(exits.x, exits.y), exits.z)));
    float4 after = MediumExact(point + direction * delta, false, minimumScale, ignored);
    _VerifyOutput[id.x] = float4(safe, max(before.x,before.y), max(after.x,after.y), delta);
}
'''
    target=Path('Tools/CloudMotionFix/DistanceCheck.compute')
    extra=re.sub(r'\bpoint\b','worldQuery',extra)
    target.write_text('#pragma kernel VerifyDistance\n'+source+'\n'+exact+extra,encoding='utf-8')
    print(target)


if __name__=='__main__':
    main()
