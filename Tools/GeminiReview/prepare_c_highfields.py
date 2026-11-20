"""Bake controlled high-resolution and nested bitmap illumination fields offline."""

from pathlib import Path
import json
import numpy as np
from scipy import ndimage, spatial
from prepare_c_bitmap_fields import read_stamp
from prepare_c_latched_planes import normalize, sample

ROOT = Path('D:/AI/Codex/CloudC_Refinement_2026-11-11')
PRIOR = Path('D:/AI/Codex/CloudMethodTournament_2026-11-07/08_Data')
BASE = Path('D:/AI/Codex/CloudC_DeferredPaint_2026-11-07/07_Data')


def frames():
    """Reproduce R4 anchors exactly and define a separate smaller-stroke hierarchy."""
    data = np.load(PRIOR / 'mesh_attributes.npz')
    ids = np.arange(len(data['centers']))[::3]
    rng = np.random.default_rng(7217)
    width = rng.uniform(.28, .52, len(ids))
    length = width * rng.uniform(1.1, 1.65, len(ids))
    rng.choice([-1., 1.], len(ids))
    priority = rng.permutation(len(ids))
    large = dict(centers=data['centers'][ids], u=data['u'][ids], v=data['v'][ids],
                 n=data['directions'][ids], width=width, length=length, priority=priority)
    large['tilt_u'] = rng.uniform(-.30, .30, (len(ids), 1))
    large['tilt_v'] = rng.uniform(-.30, .30, (len(ids), 1))
    small_ids = np.setdiff1d(np.arange(len(data['centers'])), ids)
    rng = np.random.default_rng(1111)
    width = rng.uniform(.105, .22, len(small_ids))
    small = dict(centers=data['centers'][small_ids], u=data['u'][small_ids],
                 v=data['v'][small_ids], n=data['directions'][small_ids], width=width,
                 length=width * rng.uniform(1.35, 2.1, len(small_ids)),
                 priority=rng.permutation(len(small_ids)))
    small['tilt_u'] = rng.uniform(-.38, .38, (len(small_ids), 1))
    small['tilt_v'] = rng.uniform(-.38, .38, (len(small_ids), 1))
    return large, small


def paint(query, normal, visibility, frame, stamp, k, support, strength):
    """Overpaint coherent tangent footprints in fixed object-space priority order."""
    _, ids = frame['tree'].query(query, k=k, workers=4)
    ids = np.take_along_axis(ids, np.argsort(frame['priority'][ids], axis=-1), axis=-1)
    delta = query[:, None, :] - frame['centers'][ids]
    du = np.sum(delta * frame['u'][ids], axis=-1) / frame['length'][ids]
    dv = np.sum(delta * frame['v'][ids], axis=-1) / frame['width'][ids]
    dn = np.sum(delta * frame['n'][ids], axis=-1) / support
    coords = np.stack([(.5 + dv * .5) * (stamp.shape[0] - 1),
                       (.5 + du * .5) * (stamp.shape[1] - 1)])
    masks = ndimage.map_coordinates(stamp, coords, order=1, mode='constant', cval=0)
    masks = np.minimum(masks ** 2 * np.exp(-dn * dn * 2) * strength, strength)
    for stroke in range(k):
        alpha = masks[:, stroke, None]
        target = ids[:, stroke]
        normal = normal * (1 - alpha) + frame['target_n'][target] * alpha
        visibility = visibility * (1 - alpha) + frame['target_v'][target] * alpha
    return normalize(normal), visibility


def generate():
    """Change lighting resolution and stroke scale without modifying visible density."""
    meta = json.loads((PRIOR / 'field_contract.json').read_text())
    lo = np.array(meta['minimum'])
    hi = np.array(meta['maximum'])
    shape = tuple(int(value) * 2 for value in meta['shape'])
    step = (hi - lo) / shape
    broad_n = np.load(PRIOR / 'brush_field_R2.npz')['field'][..., :3].astype(np.float32)
    broad_v = np.load(PRIOR / 'sun_visibility_R2.npz')['visibility'].astype(np.float32)
    old = np.load(BASE / 'latched_fields.npz')
    large, small = frames()
    for frame, source_n, source_v in [(large, broad_n, broad_v),
                                     (small, old['dry_normal'], old['dry_visibility'])]:
        frame['tree'] = spatial.cKDTree(frame['centers'])
        normal = sample(source_n.astype(np.float32), frame['centers'], lo, hi)
        frame['target_n'] = normalize(normal + frame['u'] * frame['tilt_u'] + frame['v'] * frame['tilt_v'])
        frame['target_v'] = sample(source_v.astype(np.float32), frame['centers'], lo, hi)
    density_meta = json.loads((PRIOR / 'density2_R2.json').read_text())
    density = np.load(PRIOR / 'density2_R2.npz')['density']
    support_mask = ndimage.binary_dilation(density > .0001, iterations=2).astype(np.float32)
    stamp = read_stamp(ROOT / '07_Data/Brush_DryGouache.png')
    arrays = {}
    for name in ['high_n', 'high_v', 'nested_n', 'nested_v']:
        arrays[name] = np.lib.format.open_memmap(ROOT / '07_Data' / (name + '.npy'),
                                               mode='w+', dtype=np.float16, shape=shape + (3,))
    active = 0
    axes = [lo[i] + (np.arange(shape[i]) + .5) * step[i] for i in range(3)]
    for start in range(0, shape[2], 2):
        end = min(start + 2, shape[2])
        x, y, z = np.meshgrid(axes[0], axes[1], axes[2][start:end], indexing='ij')
        query = np.stack([x, y, z], axis=-1).reshape(-1, 3)
        coord = ((query - np.array(density_meta['minimum'])) / density_meta['voxel'] - .5).T
        mask = ndimage.map_coordinates(support_mask, coord, order=0, mode='constant', cval=0) > .5
        selected = query[mask]
        if len(selected):
            base_n = sample(broad_n, selected, lo, hi)
            base_v = sample(broad_v, selected, lo, hi)
            high_n, high_v = paint(selected, base_n, base_v, large, stamp, 24, .40, .94)
            nested_n, nested_v = paint(selected, high_n.copy(), high_v.copy(), small, stamp, 12, .20, .72)
            for key, values in [('high_n', high_n), ('high_v', high_v),
                                ('nested_n', nested_n), ('nested_v', nested_v)]:
                slab = np.zeros((len(query), 3), dtype=np.float16)
                slab[mask] = values
                arrays[key][:, :, start:end] = slab.reshape(shape[0], shape[1], end - start, 3)
            active += len(selected)
        if start % 40 == 0:
            print('HIGH_FIELDS_SLAB', start, shape[2], 'active', active, flush=True)
    for array in arrays.values():
        array.flush()
    contract = dict(minimum=lo.tolist(), maximum=hi.tolist(), shape=[int(value) for value in shape], voxel=step.tolist(),
                    large_strokes=867, small_strokes=len(small['centers']), active_samples=active,
                    same_density=True, stamp='Brush_DryGouache.png',
                    controls='High=R4 continuous field sampled at half voxel spacing; Nested=High plus smaller PNG normal plateaus',
                    high_support_m=.40, small_support_m=.20, small_strength=.72,
                    small_width_m=[.105, .22], small_tilt=.38,
                    limits='Shading band-limit only; optical integration can still soften edges. No density geometry change.')
    (ROOT / '04_Validation/high_field_contract.json').write_text(json.dumps(contract, indent=2))
    print('HIGH_AND_NESTED_FIELDS_READY', flush=True)


def recover_contract():
    """Finish metadata after an interrupted JSON serialization, without repeating the numerical bake."""
    import re
    import struct
    for name in ['high_n', 'high_v', 'nested_n', 'nested_v']:
        path = ROOT / '07_Data' / (name + '.npy')
        with path.open('r+b') as stream:
            magic = stream.read(8)
            assert magic[:6] == b'\x93NUMPY' and magic[6:] == b'\x01\x00'
            length = struct.unpack('<H', stream.read(2))[0]
            header = stream.read(length).decode('latin1')
            corrected = re.sub(r'np.int64\((\d+)\)', r'\1', header).strip()
            assert len(corrected) < length
            stream.seek(10)
            stream.write((corrected + ' ' * (length - len(corrected) - 1) + '\n').encode('latin1'))
    meta = json.loads((PRIOR / 'field_contract.json').read_text())
    shape = np.array(meta['shape']) * 2
    arrays = {name: np.load(ROOT / '07_Data' / (name + '.npy'), mmap_mode='r')
              for name in ['high_n', 'high_v', 'nested_n', 'nested_v']}
    statistics = {}
    for name, values in arrays.items():
        statistics[name] = dict(shape=list(values.shape), finite=bool(np.isfinite(values).all()),
                                minimum=float(values.min()), maximum=float(values.max()))
    contract = dict(minimum=meta['minimum'], maximum=meta['maximum'], shape=shape.tolist(),
                    voxel=((np.array(meta['maximum']) - meta['minimum']) / shape).tolist(),
                    large_strokes=867, small_strokes=1733, same_density=True,
                    stamp='Brush_DryGouache.png', high_support_m=.40, small_support_m=.20,
                    small_strength=.72, small_width_m=[.105, .22], small_tilt=.38,
                    statistics=statistics,
                    controls='High changes sampling spacing only; Nested adds smaller PNG normal plateaus',
                    recovery='Numerical bake completed and arrays flushed; original metadata serialization rejected numpy int64. Only metadata was regenerated.')
    (ROOT / '04_Validation/high_field_contract.json').write_text(json.dumps(contract, indent=2))
    print('HIGH_FIELD_METADATA_AND_FINITE_VALUES_VERIFIED', flush=True)


if __name__ == '__main__':
    generate()
