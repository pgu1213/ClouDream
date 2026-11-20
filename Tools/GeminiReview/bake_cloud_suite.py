"""Geometry-driven numerical density, brush and arbitrary-direction solar baker."""

from pathlib import Path
import sys
import json
import hashlib
import time
import numpy as np
import moderngl
from scipy import ndimage, spatial
from cloud_suite_config import ROOT, STYLE as BASE_STYLE, SUNS, style_for
from cloud_suite_math import read_stamp, paint
STYLE = dict(BASE_STYLE)


def style_hash():
    """Hash the one active global policy rather than a cloud-specific configuration."""
    return hashlib.sha256(json.dumps(STYLE, sort_keys=True).encode()).hexdigest()


def normalize(values):
    """Normalize finite local directions without assuming an ellipsoid center."""
    return values / np.maximum(np.linalg.norm(values, axis=-1, keepdims=True), 1e-7)


def sample(array, query, lo, hi):
    """Interpolate any scalar/vector canonical field at explicit voxel centers."""
    coordinates = ((query - lo) / (hi - lo) * np.array(array.shape[:3]) - .5).T
    if array.ndim == 3:
        return ndimage.map_coordinates(array, coordinates, order=1, mode='nearest')
    return np.stack([ndimage.map_coordinates(array[..., channel], coordinates, order=1, mode='nearest')
                     for channel in range(array.shape[3])], axis=-1)


def texture(ctx, values, unit):
    """Upload x/y/z NumPy scalar grids in OpenGL's x-fast texture storage order."""
    result = ctx.texture3d(tuple(int(v) for v in values.shape), 1,
                           np.ascontiguousarray(values.transpose(2, 1, 0)).tobytes(), dtype='f2', alignment=1)
    result.filter = (moderngl.LINEAR, moderngl.LINEAR)
    result.repeat_x = False
    result.repeat_y = False
    result.repeat_z = False
    result.use(unit)
    return result


def density_and_solar(folder, sdf, meta, shape):
    """Recompute density and sunlight visibility from this shape, including a held-out fourth light."""
    ctx = moderngl.create_standalone_context(require=430)
    sdf_texture = texture(ctx, sdf, 0)
    output = ctx.texture3d(tuple(sdf.shape), 2, dtype='f2')
    output.bind_to_image(0, read=False, write=True)
    shader_path = Path(__file__).with_name('cloud_suite_density.comp')
    shader = ctx.compute_shader(shader_path.read_text())
    shader['sdfTex'].value = 0
    shader['minimumPoint'].value = tuple(meta['minimum'])
    shader['maximumPoint'].value = tuple(meta['maximum'])
    shader['voxel'].value = STYLE['density_voxel']
    shader['adaptiveGeometry'].value = int(STYLE.get('adaptive_geometry', False))
    shader['billowAmount'].value = STYLE.get('medium_billow_amplitude', 0.)
    shader['billowThicknessLimit'].value = STYLE.get('medium_billow_thickness_limit', 0.)
    shader['maximumDisplacement'].value = STYLE.get('maximum_optical_displacement', .18)
    for name, key in [('coreDensity', 'core_density'), ('boundaryFade', 'boundary_fade'),
                      ('cottonCell', 'cotton_cell'), ('cottonDisplacement', 'cotton_displacement'),
                      ('coarseDisplacement', 'coarse_displacement'), ('fineDisplacementAmount', 'fine_displacement')]:
        shader[name].value = STYLE[key]
    shader.run(*tuple((int(n) + 3) // 4 for n in sdf.shape))
    ctx.memory_barrier()
    ctx.finish()
    result = np.frombuffer(output.read(), dtype=np.float16).reshape(sdf.shape[2], sdf.shape[1], sdf.shape[0], 2).transpose(2, 1, 0, 3)
    for channel, name in [(0, 'fine_density'), (1, 'proxy_density')]:
        np.save(folder / (name + '.npy'), result[..., channel])
    density_texture = texture(ctx, result[..., 1], 1)
    solar_output = ctx.texture3d(shape, 1, dtype='f2')
    solar_output.bind_to_image(0, read=False, write=True)
    shader_path = Path(__file__).with_name('cloud_suite_solar.comp')
    solar = ctx.compute_shader(shader_path.read_text())
    solar['densityTex'].value = 1
    solar['sdfTex'].value = 0
    solar['minimumPoint'].value = tuple(meta['minimum'])
    solar['maximumPoint'].value = tuple(meta['maximum'])
    solar['rayStep'].value = STYLE['solar_step']
    solar['artExtinction'].value = STYLE['solar_extinction']
    visibility = []
    for index, direction in enumerate(SUNS):
        solar['toSun'].value = tuple(normalize(np.array(direction)))
        solar.run(*tuple((n + 3) // 4 for n in shape))
        ctx.memory_barrier()
        ctx.finish()
        values = np.frombuffer(solar_output.read(), dtype=np.float16).reshape(shape[2], shape[1], shape[0]).transpose(2, 1, 0).copy()
        visibility.append(values)
        print(folder.name, 'fresh sunlight', index, flush=True)
    ctx.release()
    return np.stack(visibility, axis=-1)


def anchors(mesh, base_n, lo, hi, local_n=None, wide_n=None, thickness=None):
    """Sample strokes by actual surface area and local tangent frames, without shape IDs or fixed world centers."""
    points = mesh['points']
    triangles = points[mesh['triangles']]
    face_n = np.cross(triangles[:, 1] - triangles[:, 0], triangles[:, 2] - triangles[:, 0])
    area = np.linalg.norm(face_n, axis=-1) * .5
    feature_tree = spatial.cKDTree(points)
    feature_scale = np.ones(len(points))
    if thickness is not None:
        feature_scale = np.clip(thickness / STYLE['thickness_reference'], *STYLE['feature_scale_limits'])
    face_scale = feature_scale[mesh['triangles']].mean(axis=1)
    weighted_center = np.average(triangles.mean(axis=1), axis=0, weights=area)
    centered = triangles.mean(axis=1) - weighted_center
    covariance = (centered * area[:, None]).T @ centered / area.sum()
    eigenvalues, eigenvectors = np.linalg.eigh(covariance)
    major_axis = eigenvectors[:, -1]
    anisotropy = float(np.clip((eigenvalues[-1] / max(eigenvalues[-2], 1e-6) - 1) / 3, 0, 1))
    rng = np.random.default_rng(STYLE['seed'])
    frames = []
    for layer in ['large', 'small']:
        sampling_area = area
        if thickness is not None:
            minimum_scale = STYLE['minimum_brush_width_voxels'] * STYLE['field_voxel'] / np.mean(STYLE[layer + '_width'])
            sampling_area = area / np.maximum(face_scale, minimum_scale) ** 2
        count = max(64, int(np.ceil(sampling_area.sum() * STYLE[layer + '_strokes_per_area'])))
        ids = rng.choice(len(triangles), count, p=sampling_area / sampling_area.sum())
        a = np.sqrt(rng.random(count))
        b = rng.random(count)
        tri = triangles[ids]
        centers = tri[:, 0] * (1 - a[:, None]) + tri[:, 1] * (a * (1 - b))[:, None] + tri[:, 2] * (a * b)[:, None]
        local = normalize(face_n[ids])
        direction = normalize(sample(base_n, centers, lo, hi))
        _, nearest = feature_tree.query(centers, k=1, workers=4)
        scales = feature_scale[nearest]
        if thickness is not None:
            narrow = sample(local_n, centers, lo, hi)
            broad = sample(wide_n, centers, lo, hi)
            mix = STYLE['broad_normal_mix'] * scales[:, None]
            direction = normalize(narrow * (1 - mix) + broad * mix)
        invalid = np.linalg.norm(direction, axis=-1) < .5
        direction[invalid] = local[invalid]
        up = np.broadcast_to([0., 0., 1.], direction.shape)
        tangent = up - direction * np.sum(up * direction, axis=-1, keepdims=True)
        degenerate = np.linalg.norm(tangent, axis=-1) < .1
        tangent[degenerate] = np.cross(direction[degenerate], [0, 1, 0])
        tangent = normalize(tangent)
        if thickness is not None:
            along = major_axis - direction * np.sum(direction * major_axis, axis=-1, keepdims=True)
            bad = np.linalg.norm(along, axis=-1) < .1
            along[bad] = tangent[bad]
            along = normalize(along)
            sign = np.sign(np.sum(along * tangent, axis=-1, keepdims=True))
            sign[sign == 0] = 1
            tangent = normalize(tangent * (1 - anisotropy) + along * sign * anisotropy)
        side = np.cross(direction, tangent)
        angles = rng.uniform(-1, 1, count)
        u = tangent * np.cos(angles[:, None]) + side * np.sin(angles[:, None])
        v = np.cross(direction, u)
        width = rng.uniform(*STYLE[layer + '_width'], count)
        if thickness is not None:
            width = np.maximum(width * scales, STYLE['minimum_brush_width_voxels'] * STYLE['field_voxel'])
        frame = dict(centers=centers, n=direction, u=u, v=v, width=width,
                     length=width * rng.uniform(*STYLE[layer + '_aspect'], count), priority=rng.permutation(count),
                     tilt_u=rng.uniform(-STYLE[layer + '_tilt'], STYLE[layer + '_tilt'], (count, 1)),
                     tilt_v=rng.uniform(-STYLE[layer + '_tilt'], STYLE[layer + '_tilt'], (count, 1)))
        frame['tree'] = spatial.cKDTree(centers)
        frames.append(frame)
    return frames, feature_tree, feature_scale


def bake(identifier, revision='R1'):
    """Apply the exact same style function to one normalized input mesh; no per-shape artistic overrides exist."""
    start_time = time.monotonic()
    global STYLE
    STYLE = dict(style_for(revision))
    source_folder = ROOT / '07_Data' / identifier
    folder = source_folder
    if revision != 'R1':
        folder = ROOT / '07_Data' / revision / identifier
        folder.mkdir(parents=True, exist_ok=True)
    meta = json.loads((source_folder / 'grid.json').read_text())
    lo = np.array(meta['minimum'])
    hi = np.array(meta['maximum'])
    shape = tuple(int(v) for v in np.ceil((hi - lo) / STYLE['field_voxel']))
    sdf = np.load(source_folder / 'sdf.npy')
    raw_v = density_and_solar(folder, sdf, meta, shape)
    sdf = sdf.astype(np.float32)
    # Resample the SDF first, then use geometry-dependent Gaussian scale-space gradients.
    axes = [lo[i] + (np.arange(shape[i]) + .5) * (hi[i] - lo[i]) / shape[i] for i in range(3)]
    sdf_field = np.empty(shape, dtype=np.float32)
    for z in range(0, shape[2], 8):
        end = min(z + 8, shape[2])
        x, y, zz = np.meshgrid(axes[0], axes[1], axes[2][z:end], indexing='ij')
        q = np.stack([x, y, zz], axis=-1)
        sdf_field[:, :, z:end] = sample(sdf, q.reshape(-1, 3), lo, hi).reshape(q.shape[:-1])
    del sdf
    spacing = (hi - lo) / shape
    normals = []
    for radius in [STYLE['local_normal_radius'], STYLE['broad_normal_radius']]:
        filtered = ndimage.gaussian_filter(sdf_field, radius / spacing, mode='nearest')
        normals.append(normalize(np.stack(np.gradient(filtered, *spacing), axis=-1)))
    base_n = normalize(normals[0] * (1 - STYLE['broad_normal_mix']) + normals[1] * STYLE['broad_normal_mix'])
    del filtered
    mesh = np.load(source_folder / 'guide.npz')
    thickness = None
    if STYLE.get('adaptive_geometry'):
        thickness = np.load(source_folder / 'thickness.npy')
    frames, feature_tree, feature_scale = anchors(mesh, base_n, lo, hi, normals[0], normals[1], thickness)
    large, small = frames
    stamp = read_stamp(ROOT / '07_Data/Brush_DryGouache.png')
    large['target_n'] = normalize(large['n'] + large['u'] * large['tilt_u'] + large['v'] * large['tilt_v'])
    large['target_v'] = sample(raw_v.astype(np.float32), large['centers'], lo, hi)
    parent_n, parent_v = paint(small['centers'], sample(base_n, small['centers'], lo, hi),
                              sample(raw_v.astype(np.float32), small['centers'], lo, hi),
                              large, stamp, 24, STYLE['large_support'], STYLE['large_strength'])
    quiet_guard = 1.
    if thickness is not None:
        variation = np.linalg.norm(sample(normals[0], small['centers'], lo, hi) - sample(normals[1], small['centers'], lo, hi), axis=-1)
        quiet_guard = (STYLE['shadow_small_stroke_floor'] + (1 - STYLE['shadow_small_stroke_floor']) * np.clip(variation / .35, 0, 1))[:, None]
    small['target_n'] = normalize(parent_n + (small['u'] * small['tilt_u'] + small['v'] * small['tilt_v']) * quiet_guard)
    small['target_v'] = parent_v
    paint_n = np.lib.format.open_memmap(folder / 'paint_normal.npy', mode='w+', dtype=np.float16, shape=shape + (3,))
    paint_v = np.lib.format.open_memmap(folder / 'paint_visibility.npy', mode='w+', dtype=np.float16, shape=shape + (len(SUNS),))
    active = 0
    for z in range(0, shape[2], 3):
        end = min(z + 3, shape[2])
        x, y, zz = np.meshgrid(axes[0], axes[1], axes[2][z:end], indexing='ij')
        q = np.stack([x, y, zz], axis=-1).reshape(-1, 3)
        support = .22
        if thickness is not None:
            support = .32
        mask = sdf_field[:, :, z:end].ravel() < support
        selected = q[mask]
        n = base_n[:, :, z:end].reshape(-1, 3)[mask]
        if thickness is not None:
            _, nearest = feature_tree.query(selected, k=1, workers=4)
            mix = STYLE['broad_normal_mix'] * feature_scale[nearest, None]
            n = normalize(normals[0][:, :, z:end].reshape(-1, 3)[mask] * (1 - mix)
                          + normals[1][:, :, z:end].reshape(-1, 3)[mask] * mix)
            slab_base = base_n[:, :, z:end].copy().reshape(-1, 3)
            slab_base[mask] = n
            base_n[:, :, z:end] = slab_base.reshape(shape[0], shape[1], end - z, 3)
        vis = raw_v[:, :, z:end].reshape(-1, len(SUNS))[mask].astype(np.float32)
        invalid = np.linalg.norm(n, axis=-1) < .5
        if invalid.any():
            _, closest = large['tree'].query(selected[invalid], k=1, workers=4)
            n[invalid] = large['n'][closest]
        n, vis = paint(selected, n, vis, large, stamp, 24, STYLE['large_support'], STYLE['large_strength'])
        n, vis = paint(selected, n, vis, small, stamp, 12, STYLE['small_support'], STYLE['small_strength'])
        for target, values, channels in [(paint_n, n, 3), (paint_v, vis, len(SUNS))]:
            slab = np.zeros((len(q), channels), dtype=np.float16)
            slab[mask] = values
            target[:, :, z:end] = slab.reshape(shape[0], shape[1], end - z, channels)
        active += len(selected)
        if z % 45 == 0:
            print(identifier, 'paint slab', z, shape[2], flush=True)
    paint_n.flush()
    paint_v.flush()
    np.save(folder / 'base_normal.npy', base_n.astype(np.float16))
    np.save(folder / 'base_visibility.npy', raw_v)
    contract = dict(minimum=lo.tolist(), maximum=hi.tolist(), shape=list(shape),
                    spacing=spacing.tolist(), large_count=len(large['centers']), small_count=len(small['centers']),
                    active_samples=active, style_sha256=style_hash(), overrides={},
                    seconds=time.monotonic() - start_time, sun_directions=SUNS,
                    normal_method='Local/broad SDF Gaussian gradients; no fixed ellipsoid center',
                    revision=revision, style=STYLE, scalar_pigment=0,
                    source_sha256=hashlib.sha256((source_folder / 'guide.npz').read_bytes()).hexdigest())
    (folder / 'fields.json').write_text(json.dumps(contract, indent=2))
    print('SUITE_BAKE_COMPLETE', identifier, contract['seconds'], flush=True)


if __name__ == '__main__':
    revision = 'R1'
    keys = sys.argv[1:]
    if keys and keys[0] == '--adaptive':
        revision = 'R2'
        keys = keys[1:]
    if keys and keys[0].startswith('--sun='):
        supplied = np.array([float(value) for value in keys[0].split('=', 1)[1].split(',')])
        if supplied.shape != (3,) or not np.isfinite(supplied).all() or np.linalg.norm(supplied) < 1e-6:
            raise ValueError('A finite nonzero x,y,z sunlight vector is required')
        SUNS[3] = tuple(normalize(supplied))
        keys = keys[1:]
    for key in keys:
        bake(key, revision)
